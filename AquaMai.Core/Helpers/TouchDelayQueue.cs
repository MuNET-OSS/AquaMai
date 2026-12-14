using System;
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using MAI2.Util;
using MAI2System;
using Manager;
using MelonLoader;

namespace AquaMai.Core.Helpers;

public static class TouchDelayQueue
{
    private struct TouchData
    {
        public ulong Data;
        public uint Counter;
        public long Timestamp;
    }

    private static readonly object _lock = new();
    private static readonly double[] _delayMs = new double[2];
    private static readonly long[] _delayTicks = new long[2];
    private static readonly Queue<TouchData>[] _queues = [new(), new()];
    // 与 InputManager.TpCounterNow 初始值一致，用于过滤未更新的重复包及初始化空包
    private static readonly uint[] _lastEnqueuedCounter = new uint[2];
    private static bool _isPatched;

    public static void AddDelay(int playerNo, double delayMs)
    {
        if (playerNo is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(playerNo));
        if (delayMs <= 0 || double.IsNaN(delayMs) || double.IsInfinity(delayMs)) return;

        double totalDelayMs;
        lock (_lock)
        {
            _delayMs[playerNo] += delayMs;
            _delayTicks[playerNo] = (long)Math.Round(_delayMs[playerNo] * Stopwatch.Frequency / 1000.0);
            if (_delayTicks[playerNo] <= 0) return;
            totalDelayMs = _delayMs[playerNo];
        }

        EnsurePatched();
    }

    private static void EnsurePatched()
    {
        lock (_lock)
        {
            if (_isPatched) return;
            _isPatched = true;
        }

        Startup.ApplyPatch(typeof(TouchDelayQueue));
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
            var delayTicks = _delayTicks[index];
            if (delayTicks <= 0) return true;

            // 使用单调高精度计时，避免系统时钟跳变或分辨率不足导致队列卡死
            var now = Stopwatch.GetTimestamp();
            var queue = _queues[index];

            var enqueuedNew = false;
            if (counter != _lastEnqueuedCounter[index])
            {
                _lastEnqueuedCounter[index] = counter;
                queue.Enqueue(new TouchData
                {
                    Data = inputData,
                    Counter = counter,
                    Timestamp = now,
                });
                enqueuedNew = true;
            }

            ulong mergedData = 0;
            uint latestCounter = 0;
            var hasDue = false;
            while (queue.Count > 0 && now - queue.Peek().Timestamp >= delayTicks)
            {
                var item = queue.Dequeue();
                // 同一帧内到期的多包按位合并，与 NewTouchPanel 原生行为一致，避免掉帧丢失瞬触
                mergedData |= item.Data;
                latestCounter = item.Counter;
                hasDue = true;
            }

            if (hasDue)
            {
                inputData = mergedData;
                counter = latestCounter;
                return true;
            }

            // 本帧新包已被队列接管时返回 true，让 NewTouchPanel.Execute 清空 _margedPanelData 防止粘连到下一帧
            __result = enqueuedNew;
            return false;
        }
    }
}
