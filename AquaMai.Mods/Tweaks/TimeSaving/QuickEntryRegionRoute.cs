using MAI2.Util;
using Manager;
using Process;

namespace AquaMai.Mods.Tweaks.TimeSaving;

// 用于快速跳过（EntryToMusicSelection / OneKeyEntryEnd）的保留区域选择逻辑
internal static class QuickEntryRegionRoute
{
    internal static bool IsSpecialMode()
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

    // Choose only the first screen. Region confirmation, travelling partners, event movies
    // and the final route to music selection all belong to the original game.
    internal static ProcessBase EntryDestination(ProcessDataContainer container, bool keepRegion) =>
        keepRegion && HasMapPlayer() ? (ProcessBase)new RegionalSelectProcess(container) : new MusicSelectProcess(container);
}
