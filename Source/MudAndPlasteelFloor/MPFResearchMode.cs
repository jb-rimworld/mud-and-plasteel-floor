using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace MudAndPlasteelFloor
{
    // Research is off by default: the plasteel floors need no research project as long as they fit the colony's tech level.
    // The player can switch the vanilla project (Stonecutting) back on in the settings ("Require research").
    //
    // Same rule as JB Framework's KitResearch (this mod stays framework-free, so it carries a small copy of it):
    //  * Research NOT required (default): every floor of this mod whose prerequisites are all at or below the colony's tech level loses them.
    //    The tech level of a prerequisite is capped at Industrial (no player faction is ever Spacer). Floors above the colony's level
    //    (a tribe and a Medieval project) keep their real project, so the tribe still has to research its way up.
    //  * Research required: the original prerequisites are back (plain vanilla behaviour).
    //  * Colony level = the higher of the player faction's tech level (Neolithic tribe, otherwise Industrial) and the highest tech level of any
    //    finished research project; Industrial when no game runs. Refreshed when a game starts or loads and after every finished project.
    // The edit is stateless and reversible: only the def's prerequisite list changes, nothing is written to saves, no project is marked finished.
    public static class MPFResearchMode
    {
        // the original prerequisites, recorded before the first edit of each def
        static readonly Dictionary<TerrainDef, List<ResearchProjectDef>> originals = new Dictionary<TerrainDef, List<ResearchProjectDef>>();
        static TechLevel cachedLevel = TechLevel.Industrial;
        static Game cachedGame;
        static FieldInfo unlockedCache;
        static bool unlockedCacheLooked;

        /// <summary>The colony's tech level (see above). Industrial when no game is running.</summary>
        public static TechLevel ColonyLevel
        {
            get
            {
                Game g = null;
                try { g = Current.Game; } catch { }
                if (g == null) return TechLevel.Industrial;
                if (!ReferenceEquals(g, cachedGame)) Refresh();
                return cachedLevel;
            }
        }

        /// <summary>Highest tech level of the projects, Spacer and above counted as Industrial; Undefined when there are none.</summary>
        public static TechLevel DerivedLevel(IEnumerable<ResearchProjectDef> prerequisites)
        {
            var level = TechLevel.Undefined;
            if (prerequisites == null) return level;
            foreach (var p in prerequisites)
            {
                if (p == null) continue;
                var l = p.techLevel > TechLevel.Industrial ? TechLevel.Industrial : p.techLevel;
                if (l > level) level = l;
            }
            return level;
        }

        /// <summary>Test hook: the colony level then comes from the player faction alone.</summary>
        public static bool IgnoreFinishedProjects;

        public static void Refresh()
        {
            Game g = null;
            try { g = Current.Game; } catch { }
            var level = TechLevel.Industrial;
            if (g != null)
            {
                try
                {
                    level = Faction.OfPlayer?.def?.techLevel ?? TechLevel.Industrial;
                    if (!IgnoreFinishedProjects)
                        foreach (var p in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
                            if (p.techLevel > level && p.IsFinished) level = p.techLevel;
                }
                catch { level = TechLevel.Industrial; }
            }
            cachedGame = g;
            cachedLevel = level;
        }

        /// <summary>Applies the setting to every floor of this mod. Returns how many floors are open (no prerequisites).</summary>
        public static int ApplyAll()
        {
            var s = MPFMod.Settings;
            return Apply(s != null && s.researchRequired, OwnTerrains());
        }

        public static int Apply(bool researchRequired, IEnumerable<TerrainDef> own)
        {
            int open = 0;
            try
            {
                var level = ColonyLevel;
                foreach (var d in own)
                {
                    if (!originals.TryGetValue(d, out var orig))
                    {
                        if (d.researchPrerequisites.NullOrEmpty()) continue;
                        orig = originals[d] = new List<ResearchProjectDef>(d.researchPrerequisites);
                    }
                    bool free = !researchRequired && DerivedLevel(orig) <= level;
                    d.researchPrerequisites = free ? null : new List<ResearchProjectDef>(orig);
                    if (free) open++;
                }
                ClearUnlockedCache();
            }
            catch (Exception e) { Log.Warning("[MudAndPlasteelFloor] Research setting not applied: " + e.Message); }
            return open;
        }

        /// <summary>Test hook: floors that are not in a DefDatabase.</summary>
        public static readonly List<TerrainDef> TestTerrains = new List<TerrainDef>();

        static IEnumerable<TerrainDef> OwnTerrains()
        {
            var pack = MPFMod.Pack;
            if (pack != null)
                foreach (var d in DefDatabase<TerrainDef>.AllDefsListForReading) if (d.modContentPack == pack) yield return d;
            foreach (var d in TestTerrains.ToArray()) yield return d;
        }

        // Game start or load: the colony's level is known now.
        public static void GameReady() { Refresh(); ApplyAll(); }

        // A finished project can lift a tribe to a higher tech level.
        public static void ProjectFinished()
        {
            var before = cachedLevel; var gameBefore = cachedGame;
            Refresh();
            if (cachedLevel != before || !ReferenceEquals(gameBefore, cachedGame)) ApplyAll();
        }

        // Vanilla's research tab caches what each project unlocks; forget it so the tab follows the change (cosmetic).
        static void ClearUnlockedCache()
        {
            try
            {
                if (!unlockedCacheLooked) { unlockedCacheLooked = true; unlockedCache = typeof(ResearchProjectDef).GetField("cachedUnlockedDefs", BindingFlags.Instance | BindingFlags.NonPublic); }
                if (unlockedCache == null) return;
                foreach (var p in DefDatabase<ResearchProjectDef>.AllDefsListForReading) unlockedCache.SetValue(p, null);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Game), nameof(Game.FinalizeInit))]
    public static class Patch_ResearchGameReady
    {
        static void Postfix() { try { MPFResearchMode.GameReady(); } catch (Exception e) { Log.Warning("[MudAndPlasteelFloor] " + e.Message); } }
    }

    [HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
    public static class Patch_ResearchFinished
    {
        static void Postfix() { try { MPFResearchMode.ProjectFinished(); } catch (Exception e) { Log.Warning("[MudAndPlasteelFloor] " + e.Message); } }
    }
}
