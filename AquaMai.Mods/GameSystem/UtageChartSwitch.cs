using System.IO;
using System.Reflection;
using AquaMai.Config.Attributes;
using AquaMai.Core.Attributes;
using AquaMai.Core.Resources;
using DB;
using Game;
using HarmonyLib;
using IO;
using MAI2.Util;
using MAI2System;
using Manager;
using Manager.MaiStudio;
using MelonLoader;
using Mecha;
using Monitor.MusicSelect.ChainList;
using Process;
using Process.SubSequence;
using UnityEngine;

namespace AquaMai.Mods.GameSystem;

[ConfigSection(
    name: "宴会场谱面切换",
    en: """
        Allow double-player Utage charts to be played by one player.
        In the pre-start screen, Button 8 selects the 1P chart and Button 1 selects the 2P chart.
        The selected side is shown with the native popup and button LED.
        """,
    zh: """
        允许单人游玩双人宴会场谱面
        在开始前的准备界面，按 8 号键选择 1P 谱面，按 1 号键选择 2P 谱面
        使用游戏原生弹窗和按键灯显示当前选择
        """)]
[EnableGameVersion(24000)]
public static class UtageChartSwitch
{
    [ConfigEntry(
        name: "允许单人进入双人宴谱",
        en: "Allow double-player Utage charts to be selected and played without a second player.",
        zh: "允许在没有 2P 的情况下选择和游玩双人宴会场谱面")]
    public static readonly bool allowSinglePlayerDoubleUtage = true;

    private const float LedRefreshInterval = 0.25f;
    private const float LedErrorLogInterval = 5f;
    private static readonly int[] sideByPlayer = [0, 1];
    private static readonly bool[] readyByPlayer = [false, false];
    private static readonly float[] lastLedRefresh = [-1f, -1f];
    private static readonly Color32 onePlayerLed = new(255, 199, 54, 255);
    private static readonly Color32 twoPlayerLed = new(75, 220, 255, 255);
    private static readonly Color32 ledOff = new(0, 0, 0, 255);

    private static int currentMusicId = int.MinValue;
    private static float lastLedErrorLog = -1f;

    private static bool IsDoublePlayerChart(MusicData music)
    {
        return music != null && music.utagePlayStyle == UtagePlayStyle.DoublePlayerScore;
    }

    private static bool IsSingleUser()
    {
        UserDataManager manager = Singleton<UserDataManager>.Instance;
        return manager != null && manager.IsSingleUser();
    }

    private static bool IsDoubleUser()
    {
        UserDataManager manager = Singleton<UserDataManager>.Instance;
        return manager != null && manager.IsDoubleUser();
    }

    private static void PrepareMusic(int musicId)
    {
        if (currentMusicId == musicId)
        {
            return;
        }

        currentMusicId = musicId;
        sideByPlayer[0] = 0;
        sideByPlayer[1] = 1;
        readyByPlayer[0] = false;
        readyByPlayer[1] = false;
        lastLedRefresh[0] = -1f;
        lastLedRefresh[1] = -1f;
        ClearLights(0);
        ClearLights(1);
    }

    private static bool EnterReady(int playerIndex)
    {
        int index = NormalizePlayer(playerIndex);
        if (index < 0 || readyByPlayer[index])
        {
            return false;
        }

        readyByPlayer[index] = true;
        lastLedRefresh[index] = -1f;
        RefreshReadyLights(index, true);
        return true;
    }

    private static void LeaveReady(int playerIndex)
    {
        int index = NormalizePlayer(playerIndex);
        if (index < 0 || !readyByPlayer[index])
        {
            return;
        }

        readyByPlayer[index] = false;
        lastLedRefresh[index] = -1f;
        ClearLights(index);
    }

    private static void ClearReady()
    {
        readyByPlayer[0] = false;
        readyByPlayer[1] = false;
        lastLedRefresh[0] = -1f;
        lastLedRefresh[1] = -1f;
        ClearLights(0);
        ClearLights(1);
    }

    private static int GetSide(int playerIndex)
    {
        int index = NormalizePlayer(playerIndex);
        return index < 0 ? 0 : sideByPlayer[index];
    }

    private static void SetSide(int playerIndex, int side)
    {
        int index = NormalizePlayer(playerIndex);
        if (index < 0)
        {
            return;
        }

        sideByPlayer[index] = side == 1 ? 1 : 0;
        lastLedRefresh[index] = -1f;
        RefreshReadyLights(index, true);
    }

    private static void RefreshReadyLights(int playerIndex, bool force = false)
    {
        int index = NormalizePlayer(playerIndex);
        if (index < 0 || !readyByPlayer[index])
        {
            return;
        }

        float now = Time.unscaledTime;
        if (!force && now - lastLedRefresh[index] < LedRefreshInterval)
        {
            return;
        }

        lastLedRefresh[index] = now;
        bool onePlayerChart = sideByPlayer[index] == 0;
        SetLedColor(index, 7, onePlayerChart ? onePlayerLed : ledOff);
        SetLedColor(index, 0, onePlayerChart ? ledOff : twoPlayerLed);
    }

    private static int NormalizePlayer(int playerIndex)
    {
        return playerIndex == 0 || playerIndex == 1 ? playerIndex : -1;
    }

    private static void ClearLights(int playerIndex)
    {
        SetLedColor(playerIndex, 7, ledOff);
        SetLedColor(playerIndex, 0, ledOff);
    }

    private static void SetLedColor(int playerIndex, byte buttonIndex, Color32 color)
    {
        try
        {
            if (!MechaManager.IsInitialized)
            {
                return;
            }

            Bd15070_4IF[] ledInterfaces = MechaManager.LedIf;
            if (ledInterfaces == null ||
                playerIndex < 0 ||
                playerIndex >= ledInterfaces.Length ||
                ledInterfaces[playerIndex] == null)
            {
                return;
            }

            ledInterfaces[playerIndex].SetColorButton(buttonIndex, color);
        }
        catch (System.Exception ex)
        {
            float now = Time.unscaledTime;
            if (lastLedErrorLog < 0f || now - lastLedErrorLog >= LedErrorLogInterval)
            {
                lastLedErrorLog = now;
                MelonLogger.Warning($"[UtageChartSwitch] Failed to update the button LED: {ex}");
            }
        }
    }

    private static void ShowHint(IMusicSelectProcessProcessing process, int playerIndex, string message)
    {
        try
        {
            FieldInfo containerField = AccessTools.Field(typeof(ProcessBase), "container");
            ProcessDataContainer container = containerField?.GetValue(process) as ProcessDataContainer;
            ProcessManager processManager = container?.processManager;
            if (processManager == null || NormalizePlayer(playerIndex) < 0)
            {
                return;
            }

            processManager.EnqueueMessage(
                playerIndex,
                WindowMessageID.CollectionAttentionEmptyFavorite,
                WindowPositionID.Middle,
                new WindowParam
                {
                    changeSize = true,
                    sizeID = WindowSizeID.Middle,
                    replaceText = true,
                    text = message
                });
        }
        catch (System.Exception ex)
        {
            MelonLogger.Warning($"[UtageChartSwitch] Failed to show the native hint: {ex}");
        }
    }

    [EnableIf(typeof(UtageChartSwitch), nameof(allowSinglePlayerDoubleUtage))]
    [HarmonyPatch]
    private static class UnlockDoublePlayerUtage
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameManager), nameof(GameManager.CanUnlockUtageTotalJudgement))]
        private static void PostCanUnlockUtageTotalJudgement(
            ref ConstParameter.ResultOfUnlockUtageJudgement result1P,
            ref ConstParameter.ResultOfUnlockUtageJudgement result2P)
        {
            if (result1P == ConstParameter.ResultOfUnlockUtageJudgement.Lock)
            {
                result1P = ConstParameter.ResultOfUnlockUtageJudgement.UnlockBySelf;
            }

            if (result2P == ConstParameter.ResultOfUnlockUtageJudgement.Lock)
            {
                result2P = ConstParameter.ResultOfUnlockUtageJudgement.UnlockBySelf;
            }
        }
    }

    [EnableIf(typeof(UtageChartSwitch), nameof(allowSinglePlayerDoubleUtage))]
    [HarmonyPatch]
    private static class AllowSinglePlayerSelection
    {
        private static readonly AccessTools.FieldRef<MusicSelectSequence, IMusicSelectProcessProcessing> ProcessField =
            AccessTools.FieldRefAccess<MusicSelectSequence, IMusicSelectProcessProcessing>("ProcessProcessing");

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MusicSelectSequence), "IsNextEnable")]
        private static void PostIsNextEnable(MusicSelectSequence __instance, ref bool __result)
        {
            if (__result)
            {
                return;
            }

            try
            {
                IMusicSelectProcessProcessing process = ProcessField(__instance);
                if (process == null || !process.IsUtageMusicFolder(0) || !IsSingleUser())
                {
                    return;
                }

                MusicSelectProcess.MusicSelectData music = process.GetMusic(0);
                if (music != null && IsDoublePlayerChart(music.MusicData) && process.CanPlayMusic())
                {
                    __result = true;
                }
            }
            catch (System.Exception ex)
            {
                MelonLogger.Warning($"[UtageChartSwitch] Failed to enable single-player selection: {ex}");
            }
        }
    }

    [EnableIf(typeof(UtageChartSwitch), nameof(allowSinglePlayerDoubleUtage))]
    [HarmonyPatch]
    private static class PreserveSinglePlayerSelection
    {
        private sealed class Snapshot
        {
            public int Category;
            public int Music;
            public int Difficulty1P;
            public int Difficulty2P;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MusicSelectProcess), "TimerCountUp")]
        private static void PreTimerCountUp(MusicSelectProcess __instance, out Snapshot __state)
        {
            __state = null;
            try
            {
                if (!__instance.IsUtageMusicFolder(0) || !IsSingleUser())
                {
                    return;
                }

                MusicSelectProcess.MusicSelectData music = __instance.GetMusic(0);
                if (music == null || !IsDoublePlayerChart(music.MusicData))
                {
                    return;
                }

                __state = new Snapshot
                {
                    Category = __instance.CurrentCategorySelect,
                    Music = __instance.CurrentMusicSelect,
                    Difficulty1P = __instance.DifficultySelectIndex[0],
                    Difficulty2P = __instance.DifficultySelectIndex[1]
                };
            }
            catch (System.Exception ex)
            {
                MelonLogger.Warning($"[UtageChartSwitch] Failed to preserve single-player selection: {ex}");
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MusicSelectProcess), "TimerCountUp")]
        private static void PostTimerCountUp(MusicSelectProcess __instance, Snapshot __state)
        {
            if (__state == null)
            {
                return;
            }

            __instance.CurrentCategorySelect = __state.Category;
            __instance.CurrentMusicSelect = __state.Music;
            __instance.DifficultySelectIndex[0] = __state.Difficulty1P;
            __instance.DifficultySelectIndex[1] = __state.Difficulty2P;
        }
    }

    [HarmonyPatch]
    private static class ShowChartSwitchHintOnStart
    {
        private static readonly AccessTools.FieldRef<MenuSelectSequence, IMusicSelectProcessProcessing> ProcessField =
            AccessTools.FieldRefAccess<MenuSelectSequence, IMusicSelectProcessProcessing>("ProcessProcessing");

        private static readonly AccessTools.FieldRef<MenuSelectSequence, int> PlayerField =
            AccessTools.FieldRefAccess<MenuSelectSequence, int>("PlayerIndex");

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MenuSelectSequence), nameof(MenuSelectSequence.OnStartSequence))]
        private static void PostOnStartSequence(MenuSelectSequence __instance)
        {
            try
            {
                IMusicSelectProcessProcessing process = ProcessField(__instance);
                int playerIndex = PlayerField(__instance);
                if (!IsChartReady(process, playerIndex))
                {
                    LeaveReady(playerIndex);
                    return;
                }

                MusicSelectProcess.MusicSelectData music = process.GetMusic(0);
                PrepareMusic(music.MusicData.GetID());
                if (EnterReady(playerIndex))
                {
                    ShowHint(process, playerIndex, Locale.UtageChartSwitchHint);
                }
            }
            catch (System.Exception ex)
            {
                MelonLogger.Warning($"[UtageChartSwitch] Failed to initialize the chart switch hint: {ex}");
            }
        }

        internal static bool IsChartReady(IMusicSelectProcessProcessing process, int playerIndex)
        {
            if (process == null || NormalizePlayer(playerIndex) < 0)
            {
                return false;
            }

            if (!process.IsUtageMusicFolder(0) ||
                process.CurrentSelectMenu[playerIndex] != MusicSelectProcess.MenuType.GameStart)
            {
                return false;
            }

            MusicSelectProcess.MusicSelectData music = process.GetMusic(0);
            return music != null && IsDoublePlayerChart(music.MusicData);
        }
    }

    [HarmonyPatch]
    private static class ChartSwitchInput
    {
        private static readonly AccessTools.FieldRef<MenuSelectSequence, IMusicSelectProcessProcessing> ProcessField =
            AccessTools.FieldRefAccess<MenuSelectSequence, IMusicSelectProcessProcessing>("ProcessProcessing");

        private static readonly AccessTools.FieldRef<MenuSelectSequence, int> PlayerField =
            AccessTools.FieldRefAccess<MenuSelectSequence, int>("PlayerIndex");

        private static readonly AccessTools.FieldRef<MenuSelectSequence, bool> ConfirmField =
            AccessTools.FieldRefAccess<MenuSelectSequence, bool>("_startConfirm");

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MenuSelectSequence), nameof(MenuSelectSequence.Update))]
        private static bool PreUpdate(MenuSelectSequence __instance)
        {
            try
            {
                IMusicSelectProcessProcessing process = ProcessField(__instance);
                int playerIndex = PlayerField(__instance);
                if (!ShowChartSwitchHintOnStart.IsChartReady(process, playerIndex))
                {
                    LeaveReady(playerIndex);
                    return true;
                }

                MusicSelectProcess.MusicSelectData music = process.GetMusic(0);
                PrepareMusic(music.MusicData.GetID());
                if (EnterReady(playerIndex))
                {
                    ShowHint(process, playerIndex, Locale.UtageChartSwitchHint);
                }

                bool confirmed = ConfirmField(__instance);
                if (confirmed ||
                    process.IsPreparationCompletes[playerIndex] ||
                    process.PrepareFinish)
                {
                    LeaveReady(playerIndex);
                }

                bool canSwitch = !process.ConnectMusicAllDecide &&
                                 !confirmed &&
                                 !process.IsInputLocking(playerIndex) &&
                                 !process.IsPreparationCompletes[playerIndex] &&
                                 !process.PrepareFinish;
                if (!canSwitch)
                {
                    return true;
                }

                bool onePlayerChart = InputManager.GetInputDown(
                    playerIndex,
                    InputManager.ButtonSetting.Button08,
                    InputManager.TouchPanelArea.A8);
                bool twoPlayerChart = InputManager.GetInputDown(
                    playerIndex,
                    InputManager.ButtonSetting.Button01,
                    InputManager.TouchPanelArea.A1);
                if (onePlayerChart == twoPlayerChart)
                {
                    return true;
                }

                int side = onePlayerChart ? 0 : 1;
                SetSide(playerIndex, side);
                ShowHint(
                    process,
                    playerIndex,
                    side == 0 ? Locale.UtageChartSwitchedTo1P : Locale.UtageChartSwitchedTo2P);
                SoundManager.PlaySE(Mai2.Mai2Cue.Cue.SE_SYS_CURSOR, playerIndex);

                // Consume the switch input so the base Update does not process it again.
                return false;
            }
            catch (System.Exception ex)
            {
                MelonLogger.Warning($"[UtageChartSwitch] Failed to handle chart switch input: {ex}");
                return true;
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MenuSelectSequence), nameof(MenuSelectSequence.Update))]
        private static void PostUpdate(MenuSelectSequence __instance)
        {
            int playerIndex = PlayerField(__instance);
            RefreshReadyLights(playerIndex);
        }
    }

    [HarmonyPatch]
    private static class ClearChartSwitchOnDifficultySelect
    {
        private static readonly AccessTools.FieldRef<UtageDifficultySelectSequence, IMusicSelectProcessProcessing> ProcessField =
            AccessTools.FieldRefAccess<UtageDifficultySelectSequence, IMusicSelectProcessProcessing>("ProcessProcessing");

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UtageDifficultySelectSequence), nameof(UtageDifficultySelectSequence.OnStartSequence))]
        private static void PostOnStartSequence(UtageDifficultySelectSequence __instance)
        {
            IMusicSelectProcessProcessing process = ProcessField(__instance);
            ClearReady();
            if (process == null || !process.IsUtageMusicFolder(0))
            {
                return;
            }

            MusicSelectProcess.MusicSelectData music = process.GetMusic(0);
            if (music != null && IsDoublePlayerChart(music.MusicData))
            {
                PrepareMusic(music.MusicData.GetID());
            }
        }
    }

    [EnableIf(typeof(UtageChartSwitch), nameof(allowSinglePlayerDoubleUtage))]
    [HarmonyPatch]
    private static class UnlockSinglePlayerCards
    {
        private static readonly FieldInfo SelectProcessField =
            AccessTools.Field(typeof(MusicSelectDaisyChainList), "SelectProcess");

        private static readonly FieldInfo MonitorIndexField =
            AccessTools.Field(typeof(MusicSelectDaisyChainList), "MonitorIndex");

        private static readonly FieldInfo LockImageField =
            AccessTools.Field(typeof(MusicChainCardObejct), "_lockInfomationImage");

        private static readonly FieldInfo MiniCardField =
            AccessTools.Field(typeof(MusicChainCardObejct), "_miniCard");

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MusicSelectChainList), nameof(MusicSelectChainList.SetChainData))]
        private static void PostSetChainData(
            MusicSelectChainList __instance,
            MusicChainCardObejct card,
            int index,
            int difficulty)
        {
            try
            {
                IMusicSelectProcess process = SelectProcessField?.GetValue(__instance) as IMusicSelectProcess;
                int monitorIndex = MonitorIndexField != null
                    ? (int)MonitorIndexField.GetValue(__instance)
                    : -1;
                if (process == null || card == null || NormalizePlayer(monitorIndex) < 0 || !IsSingleUser())
                {
                    return;
                }

                MusicSelectProcess.CombineMusicSelectData combine = process.GetCombineMusic(index);
                if (combine == null ||
                    combine.musicSelectData == null ||
                    (int)process.ScoreType < 0 ||
                    (int)process.ScoreType >= combine.musicSelectData.Count)
                {
                    return;
                }

                MusicSelectProcess.MusicSelectData music = combine.musicSelectData[(int)process.ScoreType];
                if (!IsDoublePlayerChart(music.MusicData) || music.isEnable == null)
                {
                    return;
                }

                int resolvedDifficulty = ResolveDifficulty(process, monitorIndex, music, index, difficulty);
                if (resolvedDifficulty < 0 ||
                    resolvedDifficulty >= music.isEnable.Count ||
                    music.isEnable[resolvedDifficulty])
                {
                    return;
                }

                music.isEnable[resolvedDifficulty] = true;
                HideLock(card, 0);
            }
            catch (System.Exception ex)
            {
                MelonLogger.Warning($"[UtageChartSwitch] Failed to unlock a single-player Utage card: {ex}");
            }
        }

        private static int ResolveDifficulty(
            IMusicSelectProcess process,
            int monitorIndex,
            MusicSelectProcess.MusicSelectData music,
            int index,
            int difficulty)
        {
            int resolvedDifficulty = difficulty;
            if (resolvedDifficulty < 0)
            {
                if (process.IsExtraFolder(index))
                {
                    resolvedDifficulty = music.Difficulty;
                }
                else if (process.IsLevelTab(index))
                {
                    resolvedDifficulty = process.GetDifficultyByLevel(index);
                }
                else
                {
                    resolvedDifficulty = process.GetCurrentDifficulty(monitorIndex);
                }
            }

            if (resolvedDifficulty == 4 && !process.IsRemasterEnable(index))
            {
                resolvedDifficulty--;
            }

            return resolvedDifficulty;
        }

        private static void HideLock(MusicChainCardObejct card, int depth)
        {
            if (card == null || depth > 2)
            {
                return;
            }

            if (LockImageField?.GetValue(card) is Component lockImage)
            {
                lockImage.gameObject.SetActive(false);
            }

            if (MiniCardField?.GetValue(card) is MusicChainCardObejct miniCard)
            {
                HideLock(miniCard, depth + 1);
            }
        }
    }

    [HarmonyPatch]
    private static class ApplySelectedChartToScore
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameScoreList), "InitalizeUtage")]
        private static void PostInitalizeUtage(GameScoreList __instance, int monitorIndex)
        {
            try
            {
                if (NormalizePlayer(monitorIndex) < 0)
                {
                    return;
                }

                MusicData music = Singleton<DataManager>.Instance.GetMusic(GameManager.SelectMusicID[monitorIndex]);
                if (!IsDoublePlayerChart(music))
                {
                    return;
                }

                SessionInfo session = __instance.SessionInfo;
                session.dPScoreFilePathAdd = GetSide(monitorIndex) == 0 ? "_L.ma2" : "_R.ma2";
                session.isUtageCoop = IsDoubleUser();
                __instance.SessionInfo = session;
            }
            catch (System.Exception ex)
            {
                MelonLogger.Warning($"[UtageChartSwitch] Failed to apply the selected Utage chart: {ex}");
            }
        }
    }

    [HarmonyPatch]
    private static class ApplySelectedChartToNotes
    {
        private static readonly AccessTools.FieldRef<NotesManager, SessionInfo> SessionField =
            AccessTools.FieldRefAccess<NotesManager, SessionInfo>("_sessionInfo");

        private static readonly AccessTools.FieldRef<NotesManager, int> PlayerField =
            AccessTools.FieldRefAccess<NotesManager, int>("_playerID");

        [HarmonyPostfix]
        [HarmonyPatch(typeof(NotesManager), "getC2SPath")]
        private static void PostGetC2SPath(NotesManager __instance, ref string __result)
        {
            try
            {
                SessionInfo session = SessionField(__instance);
                if (string.IsNullOrEmpty(session.dPScoreFilePathAdd))
                {
                    return;
                }

                MusicData music = Singleton<DataManager>.Instance.GetMusic(session.musicId);
                if (!IsDoublePlayerChart(music))
                {
                    return;
                }

                string suffix = GetSide(PlayerField(__instance)) == 0 ? "_L.ma2" : "_R.ma2";
                __result = session.notesData.file.path.Replace(".ma2", suffix);
                if (!File.Exists(__result))
                {
                    MelonLogger.Warning($"[UtageChartSwitch] Utage chart file not found: {__result}");
                }
            }
            catch (System.Exception ex)
            {
                MelonLogger.Warning($"[UtageChartSwitch] Failed to resolve the selected Utage chart path: {ex}");
            }
        }
    }
}
