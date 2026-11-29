// mpf.floorshots: the floors of this mod painted next to the vanilla floors they have to sit beside, in a real test game, photographed
// (the textures are grayscale and take their hue from <color>, like vanilla stone tiles). Patches of 5 x 5 cells, from the top:
//   row 1  TileSandstone | Plasteel Sandstone | TileGranite | Plasteel Granite | TileLimestone | Plasteel Limestone
//   row 2  TileSlate     | Plasteel Slate     | TileMarble  | Plasteel Marble  | TileVacstone  | Plasteel Vacstone   (Odyssey; else concrete)
//   row 3  Concrete      | MetalTile          | Mud (ours)  | SterileTile      | Soil          | Mud (vanilla)
//   row 4  Carpet        | WoodPlankFloor     | Mud (ours)  | Plasteel Granite | PavedTile     | Plasteel Marble
// Pictures: mpf_floors_close (about 60 px per cell, rows 1-2), mpf_floors_all (the whole field), mpf_floors_mud (the mud edges).
// Checks what the pictures cannot: every floor has its grayscale texture loaded at the expected size, its colour, its menu icon,
// and the cells really carry the terrain. Only with JB_UI_SHOTS:
//   JB_UI_SHOTS=1 JBFramework/tools/jbmod MudAndPlasteelFloor test mpf.floorshots <label>
#if JB_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using JBFramework.Testing;
using RimWorld;
using UnityEngine;
using Verse;

namespace MudAndPlasteelFloor.Tests
{
    sealed class MPFFloorShotSuite : KitTestSuite
    {
        public override string Name => "mpf.floorshots";
        public override bool ExplicitOnly => true;
        public override bool DrivenByFrames => true;
        public override int MaxFrames => 6000;

        const int P = 5;   // patch size in cells

        /// <summary>texture name -> (size in px, colour as written in Terrain_MPF.xml)</summary>
        static readonly Dictionary<string, (int px, Color col)> Expected = new Dictionary<string, (int, Color)>
        {
            { "MPF_Mud", (1024, C(94, 74, 60)) },
            { "MPF_PlasteelFloorSandstone", (1024, C(126, 104, 94)) },
            { "MPF_PlasteelFloorGranite", (1024, C(105, 95, 97)) },
            { "MPF_PlasteelFloorLimestone", (1024, C(158, 153, 135)) },
            { "MPF_PlasteelFloorSlate", (1024, C(100, 101, 104)) },
            { "MPF_PlasteelFloorMarble", (1024, C(132, 135, 132)) },
            { "MPF_PlasteelFloorVacstone", (1024, C(115, 106, 98)) },
        };

        static Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f, 1f);
        static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) < 0.003f && Mathf.Abs(a.g - b.g) < 0.003f && Mathf.Abs(a.b - b.b) < 0.003f;

        readonly List<(IntVec3 c, TerrainDef t)> undo = new List<(IntVec3, TerrainDef)>();

        public override IEnumerable<int> Run(TestContext t)
        {
            string dir = H.ShotDir;
            t.Check(dir != null, "JB_UI_SHOTS is set (" + dir + ")");
            int mark = t.Mark();
            var map = t.Map;

            // (1) what the pictures cannot show ---------------------------------------------------------------------------------------
            foreach (var kv in Expected)
            {
                var d = DefDatabase<TerrainDef>.GetNamedSilentFail(kv.Key);
                if (d == null) { t.Check(kv.Key.EndsWith("Vacstone") && !ModsConfig.OdysseyActive, kv.Key + " exists (Vacstone only with Odyssey)"); continue; }
                var tex = d.graphic?.MatSingle?.mainTexture;
                t.Check(tex != null && tex.width == kv.Value.px && tex.height == kv.Value.px, d.defName + ": texture " + d.texturePath + " loaded, " + (tex == null ? "none" : tex.width + "x" + tex.height) + " (want " + kv.Value.px + ")");
                t.Check(Same(d.DrawColor, kv.Value.col), d.defName + ": colour " + d.DrawColor + " is the def's tint");
                t.Check(d.uiIcon != null && d.uiIcon != BaseContent.BadTex && d.uiIcon.width == 128, d.defName + ": menu icon " + d.uiIconPath + " (" + d.uiIcon?.width + " px)");
                t.Check(d.uiIconColor == Color.white, d.defName + ": the menu icon is drawn as painted (uiIconColor white), not tinted twice");
            }
            if (dir == null) yield break;

            // (2) the field -------------------------------------------------------------------------------------------------------------
            T Get<T>(string n) where T : Def => DefDatabase<T>.GetNamedSilentFail(n);
            TerrainDef V(string n) => Get<TerrainDef>(n) ?? TerrainDefOf.Concrete;
            TerrainDef M(string n) => Get<TerrainDef>(n);
            var rows = new[]
            {
                new[] { V("TileSandstone"), M("MPF_PlasteelFloorSandstone"), V("TileGranite"), M("MPF_PlasteelFloorGranite"), V("TileLimestone"), M("MPF_PlasteelFloorLimestone") },
                new[] { V("TileSlate"), M("MPF_PlasteelFloorSlate"), V("TileMarble"), M("MPF_PlasteelFloorMarble"), V("TileVacstone"), M("MPF_PlasteelFloorVacstone") ?? V("Concrete") },
                new[] { V("Concrete"), V("MetalTile"), M("MPF_Mud"), V("SterileTile"), V("Soil"), V("Mud") },
                new[] { DefDatabase<TerrainDef>.AllDefs.FirstOrDefault(d => d.IsCarpet && d.defName.StartsWith("Carpet", StringComparison.Ordinal)) ?? V("Concrete"), V("WoodPlankFloor"), M("MPF_Mud"), M("MPF_PlasteelFloorGranite"), V("PavedTile"), M("MPF_PlasteelFloorMarble") },
            };
            int w = rows[0].Length * P, h = rows.Length * P;
            // a free patch near the colonists if there is one, else the patch around them is cleared (rock, plants, fog, roof)
            if (!TestCells.TryFindFreeRect(map, w + 2, h + 2, out var field, 3, 70f))
            {
                var a = TestCells.Anchor(map);
                field = new CellRect(a.x - (w + 2) / 2, a.z - (h + 2) / 2, w + 2, h + 2).ClipInsideMap(map);
                t.Note("no free field: clearing " + field + " around " + a);
            }
            t.Check(field.Width == w + 2 && field.Height == h + 2, "a " + (w + 2) + "x" + (h + 2) + " field (" + field + ")");
            var r = new CellRect(field.minX + 1, field.minZ + 1, w, h);
            var tm = Find.TickManager;
            tm.CurTimeSpeed = TimeSpeed.Paused;
            int painted = 0, wrong = 0;
            try
            {
                foreach (var c in field)
                {
                    foreach (var th in c.GetThingList(map).ToList()) if (!(th is Pawn) && !th.Destroyed && th.def.destroyable) th.Destroy(DestroyMode.Vanish);
                    map.roofGrid.SetRoof(c, null);
                    map.snowGrid.SetDepth(c, 0f);
                    if (map.fogGrid.IsFogged(c)) map.fogGrid.Unfog(c);
                }
                for (int i = 0; i < rows.Length; i++)
                    for (int j = 0; j < rows[i].Length; j++)
                    {
                        var def = rows[i][j];
                        for (int dx = 0; dx < P; dx++)
                            for (int dz = 0; dz < P; dz++)
                            {
                                var c = new IntVec3(r.minX + j * P + dx, 0, r.maxZ - i * P - dz);
                                undo.Add((c, map.terrainGrid.TerrainAt(c)));
                                map.terrainGrid.SetTerrain(c, def);
                                painted++;
                                if (map.terrainGrid.TerrainAt(c) != def) wrong++;
                            }
                    }
                t.Check(wrong == 0, painted + " cells painted, " + wrong + " show another terrain");
                t.Note("field " + r + ": " + string.Join(" / ", rows.Select(rw => string.Join(", ", rw.Select(d => d.defName)))));
                foreach (var p in map.mapPawns.AllPawnsSpawned.ToList()) if (field.ExpandedBy(6).Contains(p.Position) && p.Faction != Faction.OfPlayer) p.DeSpawn();
                var away = field.ExpandedBy(10).ClipInsideMap(map).EdgeCells.Where(x => x.Standable(map)).ToList();
                foreach (var p in map.mapPawns.FreeColonistsSpawned.ToList())
                    if (field.ExpandedBy(6).Contains(p.Position) && away.Count > 0) { p.Position = away[p.thingIDNumber % away.Count]; p.Notify_Teleported(); }
            }
            catch (Exception e) { t.Check(false, "painting the field: " + e); }

            Daylight(map);
            Hide(true);
            Quiet();
            try
            {
                // rows 1-2 at about 60 px per cell, then the whole field, then the two mud patches with their edges
                var shots = new (string name, Vector3 at, float size)[]
                {
                    ("mpf_floors_close", new Vector3(r.minX + w / 2f, 0, r.maxZ + 1 - P), P * 1.8f),
                    ("mpf_floors_all", new Vector3(r.minX + w / 2f, 0, r.minZ + h / 2f), Mathf.Max(h / 2f, w / 2f / (UI.screenWidth / (float)Mathf.Max(1, UI.screenHeight))) + 1f),
                    ("mpf_floors_mud", new Vector3(r.minX + 2.5f * P, 0, r.minZ + P), P * 1.3f),
                };
                foreach (var (name, at, size) in shots)
                {
                    Find.CameraDriver.SetRootPosAndSize(at, size);
                    foreach (var y in t.Frames(8)) yield return y;
                    t.Shot(name);
                    string file = System.IO.Path.Combine(dir, name + ".png");
                    for (int k = 0; k < 120 && !System.IO.File.Exists(file); k++) yield return 1;   // the capture is written a few frames later
                    t.Check(System.IO.File.Exists(file), name + ".png written (camera size " + size.ToString("0.0") + ")");
                }
            }
            finally
            {
                Hide(false);
                foreach (var (c, tr) in Enumerable.Reverse(undo)) if (tr != null) map.terrainGrid.SetTerrain(c, tr);
                undo.Clear();
                tm.CurTimeSpeed = TimeSpeed.Ultrafast;
            }
            t.CheckNoRedErrors(mark, "no red errors while the floors were photographed");
        }

        static void Daylight(Map map)
        {
            int hour = GenLocalDate.HourOfDay(map);
            if (hour < 10 || hour > 14) Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + ((36 - hour) % 24) * 2500);
            try { var wm = map.weatherManager; wm.curWeather = WeatherDefOf.Clear; wm.lastWeather = WeatherDefOf.Clear; wm.curWeatherAge = 10000; }
            catch (Exception e) { Log.Message("[JBTEST] weather: " + e.Message); }
        }

        static void Quiet()
        {
            try { foreach (var l in Find.LetterStack.LettersListForReading.ToList()) Find.LetterStack.RemoveLetter(l); } catch { }
            try { Messages.Clear(); } catch { }
            foreach (var w in Find.WindowStack.Windows.ToList()) if (!(w is ImmediateWindow)) w.Close(false);
        }

        /// <summary>The game's screenshot mode (F11): the world without the interface.</summary>
        static void Hide(bool on)
        {
            try
            {
                var root = Find.UIRoot;
                var f = AccessTools.Field(root.GetType(), "screenshotMode");
                var hnd = f?.GetValue(root);
                if (hnd != null) AccessTools.Field(hnd.GetType(), "active")?.SetValue(hnd, on);
            }
            catch (Exception e) { Log.Message("[JBTEST] screenshot mode: " + e.Message); }
        }
    }
}
#endif
