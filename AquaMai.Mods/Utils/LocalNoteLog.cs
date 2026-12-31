using System;
using System.Globalization;
using System.IO;
using System.Text;
using AquaMai.Config.Attributes;
using AquaMai.Mods.UX.PracticeMode;
using HarmonyLib;
using Manager;
using Monitor;
using Monitor.Game;
using Process;

namespace AquaMai.Mods.Utils;

// Prototype: retain the native per-note result stream for offline analysis.
// The gameplay path only updates a preallocated primitive buffer. Serialization happens once at ResultProcess.OnStart.
[ConfigSection(
    name: "本地逐音符记录",
    zh: "保存每局原生逐音符判定事件，供离线分析使用。",
    en: "Save native per-note judgement events for offline analysis.",
    defaultOn: false)]
public static class LocalNoteLog
{
    private const int MaxNotes = 8192;
    private static readonly Buffer[] Buffers = { new(), new() };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static bool active;
    private static float roundSpeed = 1f;

    private struct NoteEvent
    {
        public int Index;
        public int Kind;
        public int ScoreType;
        public int Timing;
        public float DiffMs;
        public float RawDiffMs;
        public bool HasDiff;
        public bool HasKind;
    }

    private sealed class Buffer
    {
        internal readonly NoteEvent[] Events = new NoteEvent[MaxNotes];
        internal readonly bool[] Seen = new bool[MaxNotes];
        internal int Count;
        internal int Dropped;

        internal void Reset()
        {
            Array.Clear(Seen, 0, Seen.Length);
            Array.Clear(Events, 0, Events.Length);
            Count = 0;
            Dropped = 0;
        }

        internal bool TryGet(int index, out NoteEvent ev)
        {
            if ((uint)index >= MaxNotes)
            {
                Dropped++;
                ev = default;
                return false;
            }
            if (!Seen[index])
            {
                Seen[index] = true;
                if (index >= Count) Count = index + 1;
                Events[index].Index = index;
            }
            ev = Events[index];
            return true;
        }

        internal ref NoteEvent At(int index) => ref Events[index];

        internal int SeenCount()
        {
            var count = 0;
            for (var i = 0; i < Count; i++) if (Seen[i]) count++;
            return count;
        }
    }

    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(GameProcess), "OnStart")]
    private static void OnGameStart()
    {
        roundSpeed = PracticeMode.speed;
        active = true;
        foreach (var buffer in Buffers) buffer.Reset();
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ResultProcess), "OnStart")]
    private static void OnResultStart()
    {
        if (!active) return;
        var now = DateTimeOffset.Now;
        for (var side = 0; side < Buffers.Length; side++)
        {
            if (UserDataManager.Instance?.GetUserData(side)?.IsEntry != true) continue;
            try { Append(now, side, Buffers[side]); }
            catch (Exception ex) { MelonLoader.MelonLogger.Warning($"[LocalNoteLog] {ex.GetType().Name}: {ex.Message}"); }
        }
        active = false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(ResultProcess), "OnRelease")]
    private static void OnResultRelease()
    {
        active = false;
        foreach (var buffer in Buffers) buffer.Reset();
    }

    [HarmonyPatch]
    private static class NoteJudgePatch
    {
        public static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            return new[]
            {
                AccessTools.Method(typeof(NoteBase), "Judge"),
                AccessTools.Method(typeof(HoldNote), "JudgeHoldHead"),
                AccessTools.Method(typeof(BreakHoldNote), "JudgeHoldHead"),
                AccessTools.Method(typeof(TouchNoteB), "Judge"),
                AccessTools.Method(typeof(TouchHoldC), "JudgeHoldHead"),
            };
        }

        public static void Postfix(NoteBase __instance, bool __result,
            float ___JudgeTimingDiffMsec, float ___AppearMsec,
            NoteJudge.EJudgeType ___JudgeType, int ___NoteIndex)
        {
            if (!active || !__result) return;
            var monitor = __instance.MonitorId;
            if ((uint)monitor >= Buffers.Length || UserDataManager.Instance?.GetUserData(monitor)?.IsEntry != true) return;
            var raw = (NotesManager.GetCurrentMsec() - ___AppearMsec) - NoteJudge.JudgeAdjustMs;
            if (!Buffers[monitor].TryGet(___NoteIndex, out _)) return;
            ref var ev = ref Buffers[monitor].At(___NoteIndex);
            ev.Kind = (int)___JudgeType;
            ev.DiffMs = ___JudgeTimingDiffMsec;
            ev.RawDiffMs = raw;
            ev.HasKind = true;
            ev.HasDiff = true;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(SlideRoot), "Judge")]
    private static void SlideJudgePatch(SlideRoot __instance, bool __result,
        float ___JudgeTimingDiffMsec, float ___TailMsec,
        float ___lastWaitTimeForJudge, NoteJudge.EJudgeType ___JudgeType,
        int ___NoteIndex)
    {
        if (!active || !__result) return;
        var monitor = __instance.MonitorId;
        if ((uint)monitor >= Buffers.Length || UserDataManager.Instance?.GetUserData(monitor)?.IsEntry != true) return;
        var raw = (NotesManager.GetCurrentMsec() - ___TailMsec + ___lastWaitTimeForJudge) - NoteJudge.JudgeAdjustMs;
        if (!Buffers[monitor].TryGet(___NoteIndex, out _)) return;
        ref var ev = ref Buffers[monitor].At(___NoteIndex);
        ev.Kind = (int)___JudgeType;
        ev.DiffMs = ___JudgeTimingDiffMsec - NoteJudge.JudgeAdjustMs;
        ev.RawDiffMs = raw;
        ev.HasKind = true;
        ev.HasDiff = true;
    }

    // GameScoreList.SetResult is the native per-note score stream, including Miss/TooLate.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameScoreList), "SetResult")]
    private static void ScoreResultPatch(int index,
        NoteScore.EScoreType scoreType, NoteJudge.ETiming timing, int ____monitorIndex)
    {
        if (!active || (uint)____monitorIndex >= Buffers.Length) return;
        if (UserDataManager.Instance?.GetUserData(____monitorIndex)?.IsEntry != true) return;
        if (!Buffers[____monitorIndex].TryGet(index, out _)) return;
        ref var ev = ref Buffers[____monitorIndex].At(index);
        ev.ScoreType = (int)scoreType;
        ev.Timing = (int)timing;
    }

    private static void Append(DateTimeOffset now, int side, Buffer buffer)
    {
        var root = Path.GetDirectoryName(UnityEngine.Application.dataPath);
        if (string.IsNullOrEmpty(root)) return;
        var dir = Path.Combine(root, "LocalNoteLog");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, now.ToString("yyyy-MM", Inv) + ".jsonl");
        var sb = new StringBuilder(Math.Min(1024 * 1024, 128 + buffer.Count * 96));
        sb.Append("{\"userPlayDate\":\"").Append(now.UtcDateTime.ToString("O", Inv))
            .Append("\",\"musicId\":").Append(GameManager.SelectMusicID[side])
            .Append(",\"difficulty\":").Append(GameManager.SelectDifficultyID[side])
            .Append(",\"trackNo\":").Append(GameManager.MusicTrackNumber)
            .Append(",\"side\":").Append(side)
            .Append(",\"songSpeed\":").Append(roundSpeed.ToString("0.##", Inv))
            .Append(",\"eventCount\":").Append(buffer.SeenCount())
            .Append(",\"dropped\":").Append(buffer.Dropped)
            .Append(",\"events\":[");
        var first = true;
        for (var i = 0; i < buffer.Count; i++)
        {
            if (!buffer.Seen[i]) continue;
            if (!first) sb.Append(',');
            first = false;
            var ev = buffer.Events[i];
            sb.Append("{\"index\":").Append(ev.Index)
                .Append(",\"kindCode\":").Append(ev.HasKind ? ev.Kind.ToString(Inv) : "null")
                .Append(",\"kind\":\"").Append(ev.HasKind ? ((NoteJudge.EJudgeType)ev.Kind).ToString() : "").Append('"')
                .Append(",\"scoreTypeCode\":").Append(ev.ScoreType)
                .Append(",\"scoreType\":\"").Append(((NoteScore.EScoreType)ev.ScoreType).ToString()).Append('"')
                .Append(",\"timingCode\":").Append(ev.Timing)
                .Append(",\"timing\":\"").Append(((NoteJudge.ETiming)ev.Timing).ToString()).Append('"');
            if (ev.HasDiff)
            {
                sb.Append(",\"diffMs\":").Append(ev.DiffMs.ToString("0.###", Inv))
                    .Append(",\"rawDiffMs\":").Append(ev.RawDiffMs.ToString("0.###", Inv));
            }
            else sb.Append(",\"diffMs\":null,\"rawDiffMs\":null");
            sb.Append("}");
        }
        sb.Append("]}\n");
        File.AppendAllText(path, sb.ToString(), new UTF8Encoding(false));
    }
}
