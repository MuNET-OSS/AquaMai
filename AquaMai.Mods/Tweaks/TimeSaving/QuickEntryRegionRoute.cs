using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MAI2.Util;
using Manager;
using Process;

namespace AquaMai.Mods.Tweaks.TimeSaving;

// Only tagged entry shortcuts have a different destination. Normal map selection, later tracks,
// character selection, result screens and song-start shortcuts must not be routed by a global flag.
internal static class QuickEntryRegionRoute
{
    private static readonly ConditionalWeakTable<ProcessBase, object> tagged = new();
    private static readonly object marker = new();
    private static bool installed;

    internal static void Install(HarmonyLib.Harmony h)
    {
        if (installed) return;
        var prefix = new HarmonyMethod(typeof(QuickEntryRegionRoute), nameof(BeforeFade));
        h.Patch(AccessTools.DeclaredMethod(typeof(FadeProcess), "OnStart"), prefix: prefix);
        var blackout = AccessTools.TypeByName("BlackoutFadeProcess");
        var start = blackout == null ? null : AccessTools.DeclaredMethod(blackout, "OnStart");
        if (start != null) h.Patch(start, prefix: prefix);
        installed = true;
    }

    // No region to choose for an all-guest session. Leave new-user and special-mode entry to the game.
    internal static bool NeedsNativeEntry()
    {
        if (GameManager.IsCourseMode || GameManager.IsFreedomMode || GameManager.IsGotoPhotoShoot) return true;
        for (int side = 0; side < 2; ++side)
        {
            var user = Singleton<UserDataManager>.Instance.GetUserData(side);
            if (user.IsEntry && !user.IsGuest() && user.IsNewUser()) return true;
        }
        return false;
    }
    private static bool HasMapPlayer()
    {
        for (int side = 0; side < 2; ++side)
        {
            var user = Singleton<UserDataManager>.Instance.GetUserData(side);
            if (user.IsEntry && !user.IsGuest()) return true;
        }
        return false;
    }

    internal static ProcessBase EntryDestination(ProcessDataContainer container, bool keepRegion)
    {
        if (!keepRegion || !installed || !HasMapPlayer()) return new MusicSelectProcess(container);
        var region = new RegionalSelectProcess(container);
        Mark(region);
        return region;
    }
    internal static void Mark(RegionalSelectProcess region)
    {
        if (installed && !tagged.TryGetValue(region, out _)) tagged.Add(region, marker);
    }

    // On 1.70 RegionalSelectProcess.Decide writes SelectMapID. Finish closes windows, rebuilds
    // both map lists, and queues a FadeProcess into CharacterSelectProces. Keep all of that
    // native work and change only the queued destination before the fade starts.
    private static void BeforeFade(ProcessBase ___fromProcess, ref ProcessBase ___toProcess, ProcessDataContainer ___container)
    {
        if (___fromProcess == null || ___toProcess == null || !tagged.TryGetValue(___fromProcess, out _)) return;
        var next = ___toProcess.GetType().FullName;
        if (___fromProcess is RegionalSelectProcess && (next == "Process.CharacterSelectProces" || next == "Process.CharacterSelectProcess"))
        {
            ___toProcess = new MusicSelectProcess(___container);
            tagged.Remove(___fromProcess);
        }
        else if ((___fromProcess is RegionalSelectProcess && next == "Process.EventMovie.EventMovieProcess") ||
                 (___fromProcess.GetType().FullName == "Process.EventMovie.EventMovieProcess" && ___toProcess is RegionalSelectProcess))
        {
            // The native event movie returns to a new region process. Preserve that trip.
            tagged.Remove(___fromProcess);
            if (!tagged.TryGetValue(___toProcess, out _)) tagged.Add(___toProcess, marker);
        }
    }
}
