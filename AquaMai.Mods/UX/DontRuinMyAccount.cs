using System;
using System.Collections.Generic;
using System.Reflection;
using AquaMai.Config.Attributes;
using AquaMai.Core.Attributes;
using AquaMai.Core.Helpers;
using AquaMai.Core.Resources;
using DB;
using HarmonyLib;
using MAI2.Util;
using Manager;
using Manager.UserDatas;
using MelonLoader;
using Monitor;
using Process;
using UnityEngine;

namespace AquaMai.Mods.UX;

[ConfigSection(
    name: "AutoPlay 时不保存成绩",
    en: "Do not save scores when AutoPlay is used",
    defaultOn: true)]
[EnableGameVersion(25500)]
// 收编自 https://github.com/Starrah/DontRuinMyAccount/blob/master/Core.cs
public class DontRuinMyAccount
{
    [ConfigEntry(zh: "AutoPlay 激活后显示提示", en: "Show notice when AutoPlay is activated")]
    public static readonly bool showNotice = true;
    [ConfigEntry(zh: "使用练习模式/DebugFeature相关功能也不保存成绩", en: "Also not save scores when using PracticeMode/DebugFeature")]
    public static readonly bool forPracticeMode = true;

    private struct ScoreBackup
    {
        public bool Valid;
        public int MusicId;
        public int Difficulty;
        public UserScore OldScore;
    }

    private static bool Enabled = false; // 需要有一个flag来标记本模块是否被disable了，不然如果disable了本模块后，开练习模式时调用到triggerForPracticeMode还是触发了功能就不对了。
    private static uint currentTrackNumber => GameManager.MusicTrackNumber;
    public static bool ignoreScore;
    // 仅在 ResultProcess.OnStart 执行期间置为 true，避免误拦截登录时的 RestoreRating
    private static bool _suppressResultSave;
    private static readonly ScoreBackup[] _scoreBackups = new ScoreBackup[2];

    // 当练习模式相关功能启动时，应当调用本函数
    public static void triggerForPracticeMode()
    {
        if (forPracticeMode) trigger();
    }

    public static void trigger()
    {
        if (!(Enabled && !ignoreScore && GameManager.IsInGame)) return;
        // 对8号和10号门，永不启用防毁号（它们中用到了autoplay功能来模拟特殊谱面效果）
        if (GameManager.IsKaleidxScopeMode && (Shim.KaleidxScopeGateId is 8 or 10)) return;
        ignoreScore = true;
        MelonLogger.Msg("[DontRuinMyAccount] Triggered. Will ignore this score.");
    }

    private static void ResetState()
    {
        ignoreScore = false;
        _suppressResultSave = false;
        Array.Clear(_scoreBackups, 0, _scoreBackups.Length);
    }

    public static void OnBeforePatch()
    {
        Enabled = true;
    }

    [HarmonyPatch(typeof(GameProcess), "OnUpdate")]
    [HarmonyPostfix]
    public static void OnUpdate()
    {
        if (GameManager.IsInGame && GameManager.IsAutoPlay()) trigger();
    }

    [HarmonyPatch]
    private static class ResetStateOnNonResultTransitions
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            // 中途按 Test / 报错 / 退回投币或登录流程不会经过 ResultProcess.OnStart，必须主动清状态防止残留到下一局
            // 注意不能在 GameProcess.OnRelease 清状态，因为 FadeProcess 会先释放 GameProcess 再启动 ResultProcess
            var targets = new[]
            {
                AccessTools.Method(typeof(ProcessManager), nameof(ProcessManager.OnGotoTestMode)),
                AccessTools.Method(typeof(ProcessManager), nameof(ProcessManager.OnGotoErrorMode)),
                AccessTools.Method(typeof(AdvertiseProcess), nameof(AdvertiseProcess.OnStart)),
                AccessTools.Method(typeof(EntryProcess), nameof(EntryProcess.OnStart)),
            };
            foreach (var target in targets)
            {
                if (target != null) yield return target;
            }
        }

        [HarmonyPrefix]
        public static void Prefix()
        {
            ResetState();
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(UserData), "UpdateScore")]
    public static bool BeforeUpdateScore(int musicid, int difficulty, uint achive, uint romVersion)
    {
        if (_suppressResultSave)
        {
            MelonLogger.Msg("[DontRuinMyAccount] Prevented update DXRating: trackNo {0}, music {1}:{2}, achievement {3}", currentTrackNumber, musicid, difficulty, achive);
            return false;
        }
        return true;
    }

    [HarmonyPatch]
    private static class SuppressExtraResultWrites
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            // 结算时除了 ScoreDic/Rating 外，还会写入阶级、Ghost、Rival 成绩和玩家动态，一并在结算期内屏蔽
            var targets = new[]
            {
                AccessTools.Method(typeof(UserUdemae), "UpdateResult"),
                AccessTools.Method(typeof(UserData), "CreateGhost"),
                AccessTools.Method(typeof(UserData), "UpdateUserRivalMusic"),
                AccessTools.Method(typeof(UserActivity), "MusicAchivement"),
                AccessTools.Method(typeof(UserActivity), "DxRate"),
                AccessTools.Method(typeof(UserActivity), "ClassUp"),
                AccessTools.Method(typeof(UserActivity), "PlayMusic"),
            };
            foreach (var target in targets)
            {
                if (target != null) yield return target;
            }
        }

        [HarmonyPrefix]
        public static bool Prefix()
        {
            return !_suppressResultSave;
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ResultProcess), "OnStart")]
    [HarmonyPriority(HarmonyLib.Priority.High)]
    public static bool BeforeResultProcessStart()
    {
        if (!ignoreScore)
        {
            return true;
        }

        Array.Clear(_scoreBackups, 0, _scoreBackups.Length);
        _suppressResultSave = true;

        var musicid = GameManager.SelectMusicID[0];
        for (int i = 0; i < 2; i++)
        {
            var userData = Singleton<UserDataManager>.Instance.GetUserData(i);
            if (userData == null || !userData.IsEntry) continue;

            var difficulty = GameManager.SelectDifficultyID[i];
            if (userData.ScoreDic == null || difficulty < 0 || difficulty >= userData.ScoreDic.Length || userData.ScoreDic[difficulty] == null) continue;

            userData.ScoreDic[difficulty].TryGetValue(musicid, out var existing);
            // deepcopy，防止 ResultProcess.OnStart 原地修改已存在的 UserScore 对象
            var oldScore = existing != null
                ? JsonUtility.FromJson<UserScore>(JsonUtility.ToJson(existing))
                : null;
            _scoreBackups[i] = new ScoreBackup
            {
                Valid = true,
                MusicId = musicid,
                Difficulty = difficulty,
                OldScore = oldScore,
            };
            MelonLogger.Msg("[DontRuinMyAccount] Stored old score: player {0}, trackNo {1}, music {2}:{3}, achievement {4}", i, currentTrackNumber, musicid, difficulty, oldScore?.achivement);
        }
        return true;
    }

    private static void RestoreScoresAndReset()
    {
        // Postfix 和 Finalizer 都会调用本方法，用 _suppressResultSave 保证幂等
        if (!_suppressResultSave)
        {
            return;
        }
        _suppressResultSave = false;
        ignoreScore = false;

        var trackIndex = (int)currentTrackNumber - 1;
        for (int i = 0; i < 2; i++)
        {
            var backup = _scoreBackups[i];
            _scoreBackups[i] = default;

            var userData = Singleton<UserDataManager>.Instance.GetUserData(i);
            if (backup.Valid && userData?.ScoreDic != null && backup.Difficulty >= 0 && backup.Difficulty < userData.ScoreDic.Length)
            {
                var userScoreDict = userData.ScoreDic[backup.Difficulty];
                if (userScoreDict != null)
                {
                    if (backup.OldScore != null)
                    {
                        userScoreDict[backup.MusicId] = backup.OldScore;
                    }
                    else
                    {
                        userScoreDict.Remove(backup.MusicId);
                    }
                }
            }

            if (userData == null || !userData.IsEntry) continue;

            // current music playlog
            var score = trackIndex >= 0 ? Singleton<GamePlayManager>.Instance.GetGameScore(i, trackIndex) : null;
            if (score != null)
            {
                var t = Traverse.Create(score);
                // 设置各个成绩相关的字段，清零
                t.Property<Decimal>("Achivement").Value = 0m;
                t.Property<PlayComboflagID>("ComboType").Value = PlayComboflagID.None;
                t.Property<PlayComboflagID>("NowComboType").Value = PlayComboflagID.None;
                score.SyncType = PlaySyncflagID.None;
                score.IsClear = false;
                t.Property<uint>("DxScore").Value = 0u;
                t.Property<uint>("MaxCombo").Value = 0u;
                t.Property<uint>("MaxChain").Value = 0u; // 最大同步数
                // 把所有判定结果清零（直接把判定表清零，而不是转为miss）
                t.Property<uint>("Fast").Value = 0u;
                t.Property<uint>("Late").Value = 0u;
                var judgeList = t.Field<uint[,]>("_resultList").Value;
                if (judgeList != null)
                {
                    Array.Clear(judgeList, 0, judgeList.Length);
                }
            }

            if (backup.Valid)
            {
                MelonLogger.Msg("[DontRuinMyAccount] Reset scores: player {0}, trackNo {1}, music {2}:{3}, set current music playlog to 0.0000%, and userScoreDict[{2}:{3}] to {4}",
                    i, currentTrackNumber, backup.MusicId, backup.Difficulty, backup.OldScore?.achivement);
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(ResultProcess), "OnStart")]
    [HarmonyPriority(HarmonyLib.Priority.High)]
    public static void AfterResultProcessStart()
    {
        RestoreScoresAndReset();
    }

    [HarmonyFinalizer]
    [HarmonyPatch(typeof(ResultProcess), "OnStart")]
    public static Exception ResultProcessStartFinalizer(Exception __exception)
    {
        // 即使 ResultProcess.OnStart 抛出异常，也必须立刻恢复成绩并解除 _suppressResultSave，避免状态泄漏到后续刷卡登录
        RestoreScoresAndReset();
        return __exception;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameProcess), nameof(GameProcess.OnStart))]
    public static void OnGameStart(GameMonitor[] ____monitors)
    {
        ResetState(); // For compatibility with QuickRetry
        if (showNotice) ____monitors[0].gameObject.AddComponent<NoticeUI>();
    }

    private class NoticeUI : MonoBehaviour
    {
        public void OnGUI()
        {
            if (!ignoreScore) return;
            using var _ = GuiSizes.BeginRotatedGui();
            var y = GuiSizes.ScreenHeight * .075f;
            var width = GuiSizes.FontSize * 20f;
            var x = GuiSizes.PlayerCenter + GuiSizes.PlayerWidth / 2f - width;
            var rect = new Rect(x, y, width, GuiSizes.LabelHeight * 2.5f);

            var labelStyle = GUI.skin.GetStyle("label");
            labelStyle.fontSize = (int)(GuiSizes.FontSize * 1.2);
            labelStyle.alignment = TextAnchor.MiddleCenter;

            GUI.Box(rect, "");
            GUI.Label(rect, GameManager.IsAutoPlay() ? Locale.AutoplayOn : Locale.AutoplayWasUsed);
        }
    }
}