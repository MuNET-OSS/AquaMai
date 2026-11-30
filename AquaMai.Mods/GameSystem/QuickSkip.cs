using AquaMai.Core.Attributes;
using AquaMai.Config.Attributes;
using HarmonyLib;
using MAI2.Util;
using Manager;
using Process;
using System.Diagnostics;

namespace AquaMai.Mods.GameSystem;

[ConfigSection(
    name: "快速跳关",
    en: "Reduce the delay of track skip.",
    zh: "缩短跳过曲目所需的长按和等待时间")]
public class QuickSkip
{
    [ConfigEntry(
        name: "更快触发",
        en: "Make track skip faster.",
        zh: "将长按时间修改为 0.5 秒，并跳过结束后的等待时间")]
    private static readonly bool quickerSkip = true;

    [ConfigEntry(
        name: "跳过结算画面",
        en: "Skip the result screen after a track skip.",
        zh: "跳关后直接跳过结算画面")]
    private static readonly bool noResult = false;

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Monitor.TrackSkip), "Execute")]
    [EnableIf(nameof(quickerSkip))]
    public static void TrackSkipExecutePostfix(Monitor.TrackSkip __instance, double ____pushTimer, int ____monitorIndex, ref bool ____execTrackSkip, ref int ____pushPhase)
    {
        if (____execTrackSkip || ____pushTimer < 500) return;
        Singleton<GamePlayManager>.Instance.SetTrackSkipFlag(____monitorIndex);
        ____execTrackSkip = true;
        // 避免 GameProcess 因 _pushPhase == 0 弹出倒计时窗口并在双人单侧跳关时永久残留
        ____pushPhase = -1;
        // 原方法仅在长按满 3.5 秒触发时才会调用 PlayAnim，这里需补调以正常播放跳关动画与音效
        Traverse.Create(__instance).Method("PlayAnim").GetValue();
    }

    // 完美挑战和强制失败的段位认定在血量归零时，游戏内部也会设置 IsTrackSkip 触发关闸，不应视为玩家主动跳关
    private static bool IsLifeZeroFailure(GameScoreList gameScore)
    {
        return gameScore.Life == 0 && (gameScore.IsChallenge || (gameScore.IsCourse && gameScore.IsCourseForceFail));
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameProcess), "IsTrackSkipWaitEnd")]
    [EnableIf(nameof(quickerSkip))]
    public static void IsTrackSkipWaitEndPostfix(Stopwatch ____trackSkipWait, ref bool __result)
    {
        // 原方法仅在 IsTrackSkip() 为 true 后才会启动 _trackSkipWait，复用其运行状态即可避免每帧重复判断
        if (__result || !____trackSkipWait.IsRunning) return;

        for (var i = 0; i < 2; i++)
        {
            var userData = Singleton<UserDataManager>.Instance.GetUserData(i);
            if (userData == null || !userData.IsEntry) continue;
            var gameScore = Singleton<GamePlayManager>.Instance.GetGameScore(i);
            if (gameScore != null && IsLifeZeroFailure(gameScore)) return;
        }

        __result = true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ResultProcess), "LogicUpdate")]
    [EnableIf(nameof(noResult))]
    public static bool ResultProcessLogicUpdatePrefix(ResultProcess __instance, ResultProcess.ResultSequence ____sequence, UserData[] ____userData)
    {
        if (____sequence != ResultProcess.ResultSequence.Init) return true;

        var hasEntry = false;
        // 所有已入场玩家均为主动跳关时才跳过结算画面
        for (var i = 0; i < ____userData.Length; i++)
        {
            var userData = ____userData[i];
            if (userData == null || !userData.IsEntry) continue;
            hasEntry = true;
            var gameScore = Singleton<GamePlayManager>.Instance.GetGameScore(i);
            if (gameScore == null || !gameScore.IsTrackSkip || IsLifeZeroFailure(gameScore)) return true;
        }

        if (!hasEntry) return true;

        Traverse.Create(__instance).Method("ToNextCheck").GetValue();
        return false;
    }
}
