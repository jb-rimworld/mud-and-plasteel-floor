// mpf.gallery: Workshop gallery pictures and a clip frame sequence (v3 round, 07.12.2026). Test-only (JB_TESTS), explicit.
//   JB_UI_SHOTS=1 MPF_GAL=kill,clip,base,menu,settings JBFramework/tools/jbmod MudAndPlasteelFloor test mpf.gallery <label>
// Scenes: kill = mud killbox with raiders slowed (frames kill_NNN.png, a clip), base = plasteel floors in a small base,
// menu = architect Floors tab with the plasteel dropdown, settings = the mod's settings window.
// The pictures are taken on a 1920x1080 virtual screen with the game's UI pushed up by UiShift pixels (Harmony postfix on UI.ApplyUIScale),
// so that the bottom bar sits above the caption strip of frame_shot.py. Nothing here ships (the release build has no JB_TESTS).
#if JB_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using JBFramework.Testing;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace MudAndPlasteelFloor.Tests
{
    static class GalPatch
    {
        public static int UiShift;
        public static bool Rate;
        static Harmony harmony;
        static bool uiDone, rateDone;
        static Harmony H() => harmony ?? (harmony = new Harmony("jb.mpf.gallery"));
        public static void On(int shift)
        {
            UiShift = shift;
            if (uiDone) return;
            uiDone = true;
            H().Patch(AccessTools.Method(typeof(UI), "ApplyUIScale"), postfix: new HarmonyMethod(typeof(GalPatch), nameof(Post)));
            var rr = AccessTools.Method(typeof(ResourceReadout), "ResourceReadoutOnGUI");
            if (rr != null) H().Patch(rr, prefix: new HarmonyMethod(typeof(GalPatch), nameof(PreRes)));
        }
        // a paused game freezes the pawn tweener (tick rate 0): while the clip is recorded the multiplier reads 5, which snaps draw positions to the real ones
        public static void RateOn()
        {
            Rate = true;
            if (rateDone) return;
            var g = AccessTools.PropertyGetter(typeof(TickManager), "TickRateMultiplier");
            if (g != null) { H().Patch(g, postfix: new HarmonyMethod(typeof(GalPatch), nameof(PostRate))); rateDone = true; }
        }
        public static void Off() { UiShift = 0; Rate = false; uiDone = false; rateDone = false; harmony?.UnpatchAll("jb.mpf.gallery"); harmony = null; }
        static bool PreRes() => UiShift == 0;
        static void PostRate(ref float __result) { if (Rate && __result < 5f) __result = 5f; }
        static void Post() { if (UiShift > 0) UI.screenHeight -= UiShift; }
    }

    sealed class MPFGalleryShots : KitTestSuite
    {
        public override string Name => "mpf.gallery";
        public override bool ExplicitOnly => true;
        public override bool DrivenByFrames => true;
        public override int MaxFrames => 60000;

        string dir;
        readonly List<(IntVec3 c, TerrainDef t)> undo = new List<(IntVec3, TerrainDef)>();

        static bool Want(string what)
        {
            string v = Environment.GetEnvironmentVariable("MPF_GAL");
            return string.IsNullOrEmpty(v) || v.Split(',').Contains(what);
        }

        public override IEnumerable<int> Run(TestContext t)
        {
            dir = H.ShotDir;
            t.Check(dir != null, "JB_UI_SHOTS is set (" + dir + ")");
            if (dir == null) yield break;
            Directory.CreateDirectory(dir);
            int mark = t.Mark();
            var tm = Find.TickManager; tm.CurTimeSpeed = TimeSpeed.Paused;
            Prefs.DevMode = false;
            var saved = new H.Saved(MPFMod.Settings);
            MPFMod.Settings.researchRequired = false; MPFMod.Settings.mudSpeedPercent = 40f; MPFMod.Settings.mudAffectsEveryone = false;
            MPFDefMutator.ApplyAll();
            Daylight(t.Map);
            IDisposable scr = t.ScreenHeight(1080);
            foreach (var y in t.Frames(4)) yield return y;
            t.Note("virtual screen " + UI.screenWidth + "x" + UI.screenHeight + " (UI scale " + Prefs.UIScale + ")");
            try
            {
                if (Want("kill")) foreach (var y in Kill(t)) yield return y;
                if (Want("base")) foreach (var y in Base(t)) yield return y;
                if (Want("menu")) foreach (var y in Menu(t)) yield return y;
                if (Want("settings")) foreach (var y in Settings(t)) yield return y;
            }
            finally
            {
                GalPatch.Off();
                Hide(false);
                foreach (var w in Find.WindowStack.Windows.ToList()) if (!(w is ImmediateWindow)) w.Close(false);
                foreach (var (c, tr) in Enumerable.Reverse(undo)) if (tr != null) t.Map.terrainGrid.SetTerrain(c, tr);
                undo.Clear();
                saved.Restore(MPFMod.Settings);
                scr.Dispose();
                tm.CurTimeSpeed = TimeSpeed.Ultrafast;
            }
            t.CheckNoRedErrors(mark, "no red errors while the gallery was photographed");
        }

        // ------------------------------------------------------------------------------------------------------------ scenes
        IEnumerable<int> Kill(TestContext t)
        {
            var map = t.Map; var tm = Find.TickManager;
            const int W = 48, Hh = 30;
            var field = FindField(t, W, Hh);
            ClearField(map, field);
            int x0 = field.minX, z0 = field.minZ, zc = z0 + Hh / 2;
            var mud = DefDatabase<TerrainDef>.GetNamed("MPF_Mud");
            var sand = DefDatabase<TerrainDef>.GetNamedSilentFail("Sand") ?? TerrainDefOf.Soil;
            foreach (var c in field.ExpandedBy(-2)) Paint(map, c, sand);      // pale ground, so that the dark mud reads
            int laneA = x0 + 14, laneB = x0 + 31;     // lane x range (18 cells, 7 wide)
            // lane of mud (5 wide, a little longer than the walls), walls both sides, sandbags at the end
            for (int x = laneA - 2; x <= laneB + 1; x++)
                for (int dz = -3; dz <= 3; dz++) Paint(map, new IntVec3(x, 0, zc + dz), mud);
            for (int x = laneA; x <= laneB; x++) { Build(map, "Wall", new IntVec3(x, 0, zc + 4), Rot4.North, "BlocksGranite"); Build(map, "Wall", new IntVec3(x, 0, zc - 4), Rot4.North, "BlocksGranite"); }
            for (int dz = -5; dz <= 5; dz++) Build(map, "Sandbags", new IntVec3(laneB + 2, 0, zc + dz), Rot4.North, null);

            // defenders (3 colonists of the game + generated ones), armed with rifles, standing behind the sandbags
            var defenders = new List<Pawn>();
            foreach (var p in map.mapPawns.FreeColonistsSpawned.ToList()) if (defenders.Count < 3) defenders.Add(p);
            while (defenders.Count < 6) { var p = MakeColonist(map, new IntVec3(laneB + 4, 0, zc)); if (p != null) defenders.Add(p); else break; }
            var rifle = DefDatabase<ThingDef>.GetNamedSilentFail("Gun_AssaultRifle") ?? DefDatabase<ThingDef>.GetNamedSilentFail("Gun_BoltActionRifle");
            for (int i = 0; i < defenders.Count; i++)
            {
                var p = defenders[i];
                if (p.Spawned) p.DeSpawn();
                GenSpawn.Spawn(p, new IntVec3(laneB + 3 + (i % 2), 0, zc - 2 + i), map);
                p.Notify_Teleported();
                if (rifle != null) { p.equipment.DestroyAllEquipment(); p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(rifle)); }
                p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait, 99999), JobCondition.InterruptForced);
            }
            // raiders at the mouth of the lane
            var raiders = new List<Pawn>();
            for (int i = 0; i < 7; i++)
            {
                var p = H.Spawn(map, true, new IntVec3(laneA - 2 + (i % 2), 0, zc - 3 + i));
                if (p != null) raiders.Add(p);
            }
            t.Check(raiders.Count >= 5, raiders.Count + " raiders spawned");
            foreach (var p in map.mapPawns.AllPawnsSpawned.ToList()) if (!defenders.Contains(p) && !raiders.Contains(p) && field.ExpandedBy(12).Contains(p.Position)) p.DeSpawn();
            Hide(true); Quiet(); GalPatch.RateOn();
            float cx = x0 + 25f, cz = zc;
            Find.CameraDriver.SetRootPosAndSize(new Vector3(cx, 0, cz), 6.4f);
            foreach (var y in t.Frames(10)) yield return y;
            // the clip: 2 ticks per frame (real time at 30 fps), three frames of rendering per picture
            string kdir = Path.Combine(dir, "kill"); Directory.CreateDirectory(kdir);
            int frames = int.TryParse(Environment.GetEnvironmentVariable("MPF_FRAMES"), out int nf) ? nf : 480;
            var dest = new Dictionary<Pawn, IntVec3>();
            for (int i = 0; i < raiders.Count; i++) dest[raiders[i]] = new IntVec3(laneB, 0, zc - 3 + i);
            for (int f = 0; f < frames; f++)
            {
                foreach (var p in raiders)
                {
                    if (p.Dead || !p.Spawned || p.Downed) continue;
                    if (p.CurJob == null || p.CurJob.def != JobDefOf.Goto)
                    {
                        var job = JobMaker.MakeJob(JobDefOf.Goto, dest[p]); job.locomotionUrgency = LocomotionUrgency.Jog;
                        p.jobs.StartJob(job, JobCondition.InterruptForced);
                    }
                }
                if (f == 60) foreach (var p in defenders) if (p.Spawned) p.drafter.Drafted = true;
                tm.DoSingleTick(); tm.DoSingleTick();
                if (f % 60 == 0) t.Note("f" + f + ": " + string.Join(" ", raiders.Select(p => p.Position.x + "," + p.Position.z + "/" + (p.CurJob?.def.defName ?? "-") + "@" + p.DrawPos.x.ToString("F1") + (p.Drawer.renderer != null ? "" : "!") + (p.Downed ? "D" : "") + (p.Dead ? "X" : "") + (p.InMentalState ? "M" : ""))) + " tick " + Find.TickManager.TicksGame);
                foreach (var p in defenders) if (p.Spawned && !p.Dead && p.drafter != null && f > 60 && !p.drafter.Drafted) p.drafter.Drafted = true;
                yield return 2;
                ScreenCapture.CaptureScreenshot(Path.Combine(kdir, "kill_" + f.ToString("000") + ".png"));
                yield return 1;
            }
            t.Note("clip: " + frames + " frames in " + kdir + "; raiders alive " + raiders.Count(p => !p.Dead && !p.Downed) + "/" + raiders.Count);
            GalPatch.Rate = false;
            foreach (var p in raiders) H.Dispose(p);
            foreach (var p in defenders.Skip(3)) H.Dispose(p);
            Hide(false);
        }

        IEnumerable<int> Base(TestContext t)
        {
            var map = t.Map; var tm = Find.TickManager;
            const int RW = 10, RH = 7, Cols = 3, Rows = 2;
            int W = Cols * (RW + 1) + 1, Hh = Rows * (RH + 1) + 1;
            var field = FindField(t, W + 8, Hh + 8);
            ClearField(map, field);
            int bx = field.minX + 4, bz = field.minZ + 4;          // south-west corner of the base
            string[] stones = { "Sandstone", "Marble", "Limestone", "Granite", "Slate", "Vacstone" };
            // rooms: (col,row) -> floor, furniture kind
            var plan = new (int c, int r, string stone, string kind)[]
            {
                (0, 1, "Sandstone", "bed"), (1, 1, "Marble", "dine"), (2, 1, "Limestone", "hospital"),
                (0, 0, "Granite", "rec"), (1, 0, "Vacstone", "kitchen"), (2, 0, "Slate", "work"),
            };
            // walls
            for (int x = 0; x < W; x++) for (int z = 0; z < Hh; z++)
                {
                    bool wall = x % (RW + 1) == 0 || z % (RH + 1) == 0;
                    if (wall) Build(map, "Wall", new IntVec3(bx + x, 0, bz + z), Rot4.North, "BlocksGranite");
                }
            foreach (var (c, r, stone, kind) in plan)
            {
                var def = DefDatabase<TerrainDef>.GetNamedSilentFail("MPF_PlasteelFloor" + stone) ?? DefDatabase<TerrainDef>.GetNamed("MPF_PlasteelFloorGranite");
                int ix = bx + 1 + c * (RW + 1), iz = bz + 1 + r * (RH + 1);
                for (int x = 0; x < RW; x++) for (int z = 0; z < RH; z++) Paint(map, new IntVec3(ix + x, 0, iz + z), def);
                Furnish(map, kind, ix, iz, RW, RH);
            }
            // doors
            int dzRow(int r) => bz + 1 + r * (RH + 1) + RH / 2;
            for (int r = 0; r < Rows; r++) for (int c = 1; c < Cols; c++) Build(map, "Door", new IntVec3(bx + c * (RW + 1), 0, dzRow(r)), Rot4.East, "BlocksGranite");
            for (int c = 0; c < Cols; c++) Build(map, "Door", new IntVec3(bx + 1 + c * (RW + 1) + RW / 2, 0, bz + (RH + 1)), Rot4.North, "BlocksGranite");
            Build(map, "Door", new IntVec3(bx + 1 + 1 * (RW + 1) + RW / 2, 0, bz), Rot4.North, "BlocksGranite");
            // people
            var people = map.mapPawns.FreeColonistsSpawned.ToList();
            while (people.Count < 6) { var p = MakeColonist(map, new IntVec3(bx - 2, 0, bz - 2)); if (p != null) people.Add(p); else break; }
            var spots = new[] { (1, 1, 3, 3), (1, 1, 6, 2), (2, 1, 5, 3), (0, 0, 5, 3), (1, 0, 7, 3), (2, 0, 4, 3), (0, 1, 7, 4), (2, 0, 8, 1) };
            for (int i = 0; i < people.Count && i < spots.Length; i++)
            {
                var (c, r, dx, dz) = spots[i];
                var p = people[i]; if (p.Spawned) p.DeSpawn();
                GenSpawn.Spawn(p, new IntVec3(bx + 1 + c * (RW + 1) + dx, 0, bz + 1 + r * (RH + 1) + dz), map); p.Notify_Teleported();
                p.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait, 99999), JobCondition.InterruptForced);
            }
            foreach (var p in map.mapPawns.AllPawnsSpawned.ToList()) if (p.Faction != Faction.OfPlayer && field.ExpandedBy(12).Contains(p.Position)) p.DeSpawn();
            Hide(true); Quiet();
            float cx = bx + W / 2f, cz = bz + Hh / 2f - 1.2f;
            Find.CameraDriver.SetRootPosAndSize(new Vector3(cx, 0, cz), 11.2f);
            foreach (var y in t.Frames(12)) yield return y;
            for (int i = 0; i < 40; i++) { tm.DoSingleTick(); yield return 1; }
            foreach (var y in Snap(t, "base")) yield return y;
            // a second, closer picture of the two rooms in the middle
            Find.CameraDriver.SetRootPosAndSize(new Vector3(bx + W / 2f, 0, bz + (RH + 1) + 0.5f), 7.4f);
            foreach (var y in t.Frames(10)) yield return y;
            foreach (var y in Snap(t, "base_close")) yield return y;
            Hide(false);
        }

        IEnumerable<int> Menu(TestContext t)
        {
            var map = t.Map;
            GalPatch.On(110);
            foreach (var y in t.Frames(6)) yield return y;
            Hide(false); Quiet();
            var world = new Vector3(map.Center.x, 0, map.Center.z);
            Find.CameraDriver.SetRootPosAndSize(Find.CameraDriver.MapPosition.ToVector3(), 12f);
            // architect, Floors tab
            Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Architect, false);
            var win = MainButtonDefOf.Architect.TabWindow as MainTabWindow_Architect;
            t.Check(win != null, "architect window open");
            foreach (var y in t.Frames(4)) yield return y;
            if (win != null)
            {
                var panels = (List<ArchitectCategoryTab>)AccessTools.Field(typeof(MainTabWindow_Architect), "desPanelsCached").GetValue(win);
                var floors = panels.FirstOrDefault(p => p.def == DesignationCategoryDefOf.Floors);
                t.Check(floors != null, "Floors tab found");
                win.selectedDesPanel = floors;
            }
            foreach (var y in t.Frames(6)) yield return y;
            // the plasteel dropdown
            var dd = DesignationCategoryDefOf.Floors.ResolvedAllowedDesignators.OfType<Designator_Dropdown>().FirstOrDefault(d => d.Elements.Any(e => e is Designator_Place dp && dp.PlacingDef.defName.StartsWith("MPF_Plasteel", StringComparison.Ordinal)));
            t.Check(dd != null, "plasteel dropdown designator found");
            foreach (var y in Snap(t, "menu_a")) yield return y;
            if (dd != null)
            {
                dd.ProcessInput(new Event());
                // the menu vanishes as soon as the (virtual) mouse is far from it: pin it in the same frame, then put it above the dropdown's button
                var fm = Find.WindowStack.Windows.LastOrDefault(w => w.GetType().Name.StartsWith("FloatMenu", StringComparison.Ordinal));
                t.Check(fm != null, "the dropdown's menu window is open (" + fm?.GetType().Name + ")");
                if (fm != null)
                {
                    if (fm is FloatMenu fmm) fmm.vanishIfMouseDistant = false;
                    var r = fm.windowRect;
                    fm.windowRect = new Rect(1334f, 846f - r.height, r.width, r.height);
                    t.Note("menu window " + fm.windowRect);
                }
                foreach (var y in t.Frames(4)) yield return y;
                foreach (var y in Snap(t, "menu_b")) yield return y;
            }
            foreach (var w in Find.WindowStack.Windows.Where(w => w.GetType().Name.StartsWith("FloatMenu", StringComparison.Ordinal)).ToList()) w.Close(false);
            Find.DesignatorManager.Deselect();
            Find.MainTabsRoot.EscapeCurrentTab(false);
            GalPatch.Off();
        }

        IEnumerable<int> Settings(TestContext t)
        {
            GalPatch.On(110);
            foreach (var y in t.Frames(4)) yield return y;
            Hide(false); Quiet();
            var dlg = H.NoPause(new Dialog_ModSettings(H.ModHandle));
            Find.WindowStack.Add(dlg);
            foreach (var y in t.Frames(8)) yield return y;
            t.Note("settings window " + dlg.windowRect);
            foreach (var y in Snap(t, "settings")) yield return y;
            dlg.Close(false);
            GalPatch.Off();
        }

        // ------------------------------------------------------------------------------------------------------------ helpers
        IEnumerable<int> Snap(TestContext t, string name)
        {
            string file = Path.Combine(dir, name + ".png");
            try { if (File.Exists(file)) File.Delete(file); } catch { }
            try { Messages.Clear(); } catch { }
            yield return 2;
            ScreenCapture.CaptureScreenshot(file);
            for (int k = 0; k < 120 && !File.Exists(file); k++) yield return 1;
            t.Check(File.Exists(file), name + ".png written");
            yield return 2;
        }

        CellRect FindField(TestContext t, int w, int h)
        {
            var map = t.Map;
            var a = TestCells.Anchor(map);
            var field = new CellRect(a.x - w / 2, a.z - h / 2, w, h).ClipInsideMap(map);
            t.Note("field " + field + " around " + a);
            return field;
        }

        void ClearField(Map map, CellRect field)
        {
            foreach (var c in field)
            {
                foreach (var th in c.GetThingList(map).ToList()) if (!(th is Pawn) && !th.Destroyed && th.def.destroyable) th.Destroy(DestroyMode.Vanish);
                map.roofGrid.SetRoof(c, null);
                map.snowGrid.SetDepth(c, 0f);
                if (map.fogGrid.IsFogged(c)) map.fogGrid.Unfog(c);
                var ter = map.terrainGrid.TerrainAt(c);
                if (ter.IsWater || ter.passability != Traversability.Standable || ter.pathCost > 8 || ter.defName.Contains("Rough") || ter.defName.Contains("Mud") || ter.defName.Contains("Marsh"))
                    Paint(map, c, TerrainDefOf.Soil);
            }
            foreach (var p in map.mapPawns.AllPawnsSpawned.ToList()) if (field.Contains(p.Position) && p.Faction != Faction.OfPlayer) p.DeSpawn();
        }

        void Paint(Map map, IntVec3 c, TerrainDef def)
        {
            if (!c.InBounds(map)) return;
            undo.Add((c, map.terrainGrid.TerrainAt(c)));
            map.terrainGrid.SetTerrain(c, def);
        }

        static Thing Build(Map map, string defName, IntVec3 c, Rot4 rot, string stoneStuff)
        {
            var d = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (d == null || !c.InBounds(map)) return null;
            ThingDef stuff = null;
            if (d.MadeFromStuff)
            {
                if (stoneStuff != null && d.stuffCategories != null && d.stuffCategories.Contains(StuffCategoryDefOf.Stony)) stuff = DefDatabase<ThingDef>.GetNamedSilentFail("Blocks" + stoneStuff.Replace("Blocks", ""));
                stuff = stuff ?? GenStuff.DefaultStuffFor(d);
            }
            foreach (var old in c.GetThingList(map).ToList()) if (!(old is Pawn) && old.def.destroyable && !old.Destroyed && old.def.category != ThingCategory.Filth) old.Destroy(DestroyMode.Vanish);
            var th = ThingMaker.MakeThing(d, stuff);
            if (d.CanHaveFaction) th.SetFaction(Faction.OfPlayer);
            return GenSpawn.Spawn(th, c, map, rot);
        }

        void Furnish(Map map, string kind, int ix, int iz, int w, int h)
        {
            IntVec3 P(int dx, int dz) => new IntVec3(ix + dx, 0, iz + dz);
            switch (kind)
            {
                case "bed":
                    for (int i = 0; i < 3; i++) { Build(map, "Bed", P(1 + i * 3, h - 2), Rot4.North, null); Build(map, "EndTable", P(2 + i * 3, h - 1), Rot4.North, null); }
                    Build(map, "Dresser", P(w - 1, 2), Rot4.West, null);
                    break;
                case "dine":
                    foreach (int tx in new[] { 2, 6 }) { Build(map, "Table2x2c", P(tx, 3), Rot4.North, null); foreach (var (dx, dz) in new[] { (-1, 0), (2, 0), (0, 2), (1, -1) }) Build(map, "DiningChair", P(tx + dx, 3 + dz), Rot4.North, null); }
                    break;
                case "hospital":
                    for (int i = 0; i < 3; i++) Build(map, "HospitalBed", P(1 + i * 3, h - 2), Rot4.North, null);
                    Build(map, "Table1x2c", P(2, 1), Rot4.North, null);
                    break;
                case "rec":
                    for (int i = 0; i < 4; i++) Build(map, "Armchair", P(1 + i * 2, h - 1), Rot4.South, null);
                    Build(map, "Table2x2c", P(5, 3), Rot4.North, null); Build(map, "Stool", P(3, 3), Rot4.North, null); Build(map, "Stool", P(7, 3), Rot4.North, null);
                    break;
                case "kitchen":
                    Build(map, "ElectricStove", P(1, h - 1), Rot4.South, null); Build(map, "ElectricStove", P(3, h - 1), Rot4.South, null);
                    Build(map, "Table2x2c", P(5, 3), Rot4.North, null); Build(map, "Table2x2c", P(2, 2), Rot4.North, null);
                    break;
                case "work":
                    Build(map, "TableStonecutter", P(2, h - 2), Rot4.North, null); Build(map, "TableMachining", P(6, h - 2), Rot4.North, null);
                    Build(map, "Table2x2c", P(4, 2), Rot4.North, null);
                    break;
            }
        }

        static Pawn MakeColonist(Map map, IntVec3 cell)
        {
            var p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer, -1, forceGenerateNewPawn: true, mustBeCapableOfViolence: true));
            GenSpawn.Spawn(p, cell, map);
            return p;
        }

        static void Daylight(Map map)
        {
            int hour = GenLocalDate.HourOfDay(map);
            if (hour < 10 || hour > 13) Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + ((35 - hour) % 24) * 2500);
            try { var wm = map.weatherManager; wm.curWeather = WeatherDefOf.Clear; wm.lastWeather = WeatherDefOf.Clear; wm.curWeatherAge = 10000; }
            catch (Exception e) { Log.Message("[JBTEST] weather: " + e.Message); }
        }

        static void Quiet()
        {
            try { foreach (var l in Find.LetterStack.LettersListForReading.ToList()) Find.LetterStack.RemoveLetter(l); } catch { }
            try { Messages.Clear(); } catch { }
            foreach (var w in Find.WindowStack.Windows.ToList()) if (!(w is ImmediateWindow)) w.Close(false);
        }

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
