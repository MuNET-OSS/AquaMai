using System;
using System.Collections.Generic;
using HarmonyLib;
using IO;
using MAI2.Util;
using MAI2System;
using Manager;
using MelonLoader;

namespace AquaMai.Core.Helpers;

public static class TouchDelayQueue
{
    private const ulong AMask = 0xFFUL; // A1 ~ A8
    private const ulong TouchMask = (1UL << 34) - 1;
    private const double FrameMs = 1000.0 / 60.0;

    private struct TouchEvent
    {
        public ulong Data; // A区状态
        public long ReleaseFrame;
    }

    private static readonly object _lock = new();
    private static readonly int[] _explicitDelayFrames = new int[2];
    private static readonly double[] _hardwareDelayMs = new double[2];
    private static readonly int[] _totalDelayFrames = new int[2];
    private static readonly Queue<ulong>[] _pendingRawA = [new(), new()];
    private static readonly Queue<TouchEvent>[] _queues = [new(), new()];
    private static readonly long[] _frameCounters = new long[2];
    private static readonly uint[] _lastFrameCounter = new uint[2];
    private static readonly bool[] _forceFrameInput = new bool[2];
    private static readonly bool[] _hasBackgroundPackets = new bool[2];
    private static readonly ulong[] _lastRawA = new ulong[2];
    private static readonly ulong[] _latestDueA = new ulong[2];
    private static readonly ulong[] _outputA = new ulong[2];
    private static readonly ulong[] _currentNonA = new ulong[2];
    private static bool _isPatched;

    public static void AddDelay(int playerNo, double delayMs)
    {
        if (playerNo is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(playerNo));
        if (delayMs <= 0 || double.IsNaN(delayMs) || double.IsInfinity(delayMs)) return;

        lock (_lock)
        {
            _hardwareDelayMs[playerNo] += delayMs;
            UpdateTotalDelayFrames(playerNo);
            if (_totalDelayFrames[playerNo] <= 0) return;
        }

        EnsurePatched();
    }

    public static void AddExplicitDelayFrames(int playerNo, int frames)
    {
        if (playerNo is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(playerNo));
        if (frames <= 0) return;

        lock (_lock)
        {
            _explicitDelayFrames[playerNo] += frames;
            UpdateTotalDelayFrames(playerNo);
            if (_totalDelayFrames[playerNo] <= 0) return;
        }

        EnsurePatched();
    }

    public static int GetExplicitDelayFrames(int playerNo)
    {
        if (playerNo is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(playerNo));
        lock (_lock)
        {
            return _explicitDelayFrames[playerNo];
        }
    }

    public static void SetExplicitDelayFrames(int playerNo, int frames)
    {
        if (playerNo is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(playerNo));
        if (frames < 0) frames = 0;

        bool needPatch;
        lock (_lock)
        {
            if (_explicitDelayFrames[playerNo] == frames) return;

            var wasActive = _totalDelayFrames[playerNo] > 0;
            _explicitDelayFrames[playerNo] = frames;
            UpdateTotalDelayFrames(playerNo);
            var isActive = _totalDelayFrames[playerNo] > 0;

            if (wasActive != isActive)
            {
                _queues[playerNo].Clear();
                _pendingRawA[playerNo].Clear();
                _frameCounters[playerNo] = 0;
                _latestDueA[playerNo] = 0;
                _outputA[playerNo] = 0;
                _currentNonA[playerNo] = 0;
                _forceFrameInput[playerNo] = true;
                // 激活延迟时强制把下一次状态快照也入队，避免按住 A 区时漏掉当前状态
                _lastRawA[playerNo] = ulong.MaxValue;
            }

            needPatch = isActive;
        }

        if (needPatch) EnsurePatched();
    }

    private static void UpdateTotalDelayFrames(int playerNo)
    {
        var hardwareFrames = _hardwareDelayMs[playerNo] > 0
            ? (int)Math.Ceiling(_hardwareDelayMs[playerNo] / FrameMs)
            : 0;
        _totalDelayFrames[playerNo] = _explicitDelayFrames[playerNo] + hardwareFrames;
    }

    private static void EnsurePatched()
    {
        lock (_lock)
        {
            if (_isPatched) return;
            _isPatched = true;
        }

        Startup.ApplyPatch(typeof(TouchDelayQueue));
        Startup.ApplyPatch(typeof(TouchDelayPacketPatch));
    }

    /// <summary>
    /// 由触摸输入的后台线程/轮询在状态变化时调用；只记录 A1~A8 的状态变化，按帧延迟。
    /// </summary>
    public static void OnRawTouchSnapshot(int playerNo, ulong rawState)
    {
        if (playerNo is < 0 or > 1) return;
        var rawA = rawState & AMask;

        lock (_lock)
        {
            if (!_hasBackgroundPackets[playerNo])
            {
                _hasBackgroundPackets[playerNo] = true;
                _pendingRawA[playerNo].Clear();
            }

            if (rawA == _lastRawA[playerNo]) return;
            _lastRawA[playerNo] = rawA;
            if (_totalDelayFrames[playerNo] <= 0) return;

            _pendingRawA[playerNo].Enqueue(rawA);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(InputManager), "SetNewTouchPanel")]
    public static bool SetNewTouchPanel(uint index, ref ulong inputData, ref uint counter, ref bool __result)
    {
        if (index >= _queues.Length) return true;
        // 鼠标模拟触屏时 SetNewTouchPanel 仅用于每帧清零 TpNow，延迟会导致松开后状态残留
        if (Singleton<SystemConfig>.Instance?.config?.IsDummyTouchPanel == true) return true;

        lock (_lock)
        {
            var intDelay = _totalDelayFrames[index];
            if (intDelay <= 0) return true;

            var currentFrame = ++_frameCounters[index];
            var queue = _queues[index];

            var hasNewFrameInput = _forceFrameInput[index] || counter != _lastFrameCounter[index];
            if (hasNewFrameInput)
            {
                _forceFrameInput[index] = false;
                _lastFrameCounter[index] = counter;
                // 非 A 区立即生效，只有 A1~A8 走延迟队列
                _currentNonA[index] = inputData & ~AMask & TouchMask;

                // 没有后台状态来源时（自定义 TouchStatusProvider 等），用帧采样兜底
                if (!_hasBackgroundPackets[index])
                {
                    var rawA = inputData & AMask;
                    if (rawA != _lastRawA[index])
                    {
                        _lastRawA[index] = rawA;
                        _pendingRawA[index].Enqueue(rawA);
                    }
                }
            }

            var releaseFrame = currentFrame + intDelay;

            while (_pendingRawA[index].Count > 0)
            {
                var rawA = _pendingRawA[index].Dequeue();
                queue.Enqueue(new TouchEvent
                {
                    Data = rawA,
                    ReleaseFrame = releaseFrame,
                });
            }

            ulong pulseA = 0;
            var prev = _latestDueA[index];
            var hasDue = false;
            while (queue.Count > 0 && queue.Peek().ReleaseFrame <= currentFrame)
            {
                var item = queue.Dequeue();
                // 检测到期的上升沿；短按即使同帧内按下又松开，也至少保留一帧
                pulseA |= item.Data & ~prev;
                prev = item.Data;
                hasDue = true;
            }

            _latestDueA[index] = prev;
            var newOutputA = prev | pulseA;
            var outputChanged = newOutputA != _outputA[index];
            _outputA[index] = newOutputA;

            if (hasNewFrameInput || hasDue || outputChanged)
            {
                InputManager.TpNow[index] = _currentNonA[index] | _outputA[index];
                InputManager.TpCounterNow[index] = unchecked(InputManager.TpCounterNow[index] + 1);
            }

            // 本帧新包已被队列接管时返回 true，让 NewTouchPanel.Execute 清空 _margedPanelData 防止粘连到下一帧
            __result = hasNewFrameInput;
            return false;
        }
    }
}

public static class TouchDelayPacketPatch
{
    // 串口触摸屏：后台线程解析到触摸包时记录 A 区状态变化（帧延迟在帧边界统一计算）
    [HarmonyPostfix]
    [HarmonyPatch(typeof(NewTouchPanel), "GetSwitchData")]
    private static void GetSwitchDataPostfix(uint ___monitorIndex, ulong ___lastPanelData)
    {
        TouchDelayQueue.OnRawTouchSnapshot((int)___monitorIndex, ___lastPanelData);
    }
}
