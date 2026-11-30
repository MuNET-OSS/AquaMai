using AquaMai.Core.Attributes;
using AquaMai.Config.Attributes;
using HarmonyLib;
using MAI2.Util;
using Manager;
using Process;
using System;

namespace AquaMai.Mods.GameSystem;

[ConfigSection(
    name: "快速跳过曲目",
    en: "Reduce the delay of track skip.",
    zh: "缩短曲目跳转的延迟")]
public class QuickSkip
{
    [ConfigEntry(
        name: "更快的跳过",
        en: "Make track skip faster.",
        zh: "加快曲目跳转速度")]
    private static readonly bool quickerSkip = true;

    [ConfigEntry(
        name: "跳过结算画面",
        en: "Skip the result screen after a track skip.",
        zh: "跳过曲目后直接跳过结算画面")]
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

    // Cache the method to avoid a reflection every frame
    private static readonly Func<GameProcess, bool> _isTrackSkip =
        AccessTools.MethodDelegate<Func<GameProcess, bool>>(AccessTools.Method(typeof(GameProcess), "IsTrackSkip"));

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameProcess), "IsTrackSkipWaitEnd")]
    [EnableIf(nameof(quickerSkip))]
    public static void IsTrackSkipWaitEndPostfix(GameProcess __instance, ref bool __result)
    {
        if (!__result) __result = _isTrackSkip(__instance);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ResultProcess), "LogicUpdate")]
    [EnableIf(nameof(noResult))]
    public static bool ResultProcessLogicUpdatePrefix(ResultProcess __instance, ResultProcess.ResultSequence ____sequence, UserData[] ____userData)
    {
        if (____sequence != ResultProcess.ResultSequence.Init) return true;

        // Every entered player must have skipped
        for (var i = 0; i < ____userData.Length; i++)
        {
            var userData = ____userData[i];
            if (userData == null || !userData.IsEntry) continue;
        var gameScore = Singleton<GamePlayManager>.Instance.GetGameScore(i);
        if (gameScore == null || !gameScore.IsTrackSkip) return true;
        }

        Traverse.Create(__instance).Method("ToNextCheck").GetValue();
        return false;
    }
}