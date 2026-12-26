using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Threading;
using AMDaemon;
using AquaMai.Config.Attributes;
using AquaMai.Config.Types;
using AquaMai.Core.Attributes;
using AquaMai.Core.Helpers;
using AquaMai.Mods.Fix;
using Comio;
using HarmonyLib;
using Main;
using Mecha;
using MelonLoader;
using UnityEngine;

namespace AquaMai.Mods.GameSystem.NproIO;

[ConfigSection(
    name: "NPRO HID",
    defaultOn: true,
    en: "Input (buttons and touch) and output (LEDs) for NPRO controllers (If you are not using NPRO, enabling this won't do anything)",
    zh: "使用 NPRO 控制器的输入（按键和触屏）和输出（灯光）（没有 NPRO 的话开了也不会加载，也没有坏处）")]
[ConfigCollapseNamespace]
public class NproIO
{
    private const ulong TouchMask = (1UL << 34) - 1;
    private static readonly int[] ButtonBitMap = [5, 4, 3, 2, 9, 8, 7, 6];
    private static readonly IOKeyMap[] DefaultKeyMap =
    [
        IOKeyMap.Select1P,
        IOKeyMap.Service,
        IOKeyMap.Select2P,
        IOKeyMap.Test,
    ];

    [ConfigEntry(
        name: "启用 1P 触屏",
        en: "Enable 1P TouchScreen",
        zh: "启用 1P 触屏输入")]
    private static readonly bool touch1p = true;

    [ConfigEntry(
        name: "启用 1P 按键",
        en: "Enable 1P Buttons",
        zh: "启用 1P 按键输入")]
    private static readonly bool button1p = true;

    [ConfigEntry(
        name: "启用 1P 灯光",
        en: "Enable 1P LEDs",
        zh: "启用 1P 灯光输出")]
    private static readonly bool led1p = true;

    [ConfigEntry(
        name: "启用 2P 触屏",
        en: "Enable 2P TouchScreen",
        zh: "启用 2P 触屏输入")]
    private static readonly bool touch2p = true;

    [ConfigEntry(
        name: "启用 2P 按键",
        en: "Enable 2P Buttons",
        zh: "启用 2P 按键输入")]
    private static readonly bool button2p = true;

    [ConfigEntry(
        name: "启用 2P 灯光",
        en: "Enable 2P LEDs",
        zh: "启用 2P 灯光输出")]
    private static readonly bool led2p = true;

    [ConfigEntry("热插拔支持")]
    private static readonly bool hotPlugSupport = true;

    private static bool RealHotPlugSupport => hotPlugSupport && MaimollerFix.shit == null;

    private static bool ShouldInitForPlayer(int p) => p switch
    {
        0 => touch1p || button1p || led1p,
        1 => touch2p || button2p || led2p,
        _ => false,
    };

    private static bool IsTouchEnabledForPlayer(int p) => p switch
    {
        0 => touch1p,
        1 => touch2p,
        _ => false,
    };

    private static bool IsButtonEnabledForPlayer(int p) => p switch
    {
        0 => button1p,
        1 => button2p,
        _ => false,
    };

    private static bool IsLedEnabledForPlayer(int p) => p switch
    {
        0 => led1p,
        1 => led2p,
        _ => false,
    };

    private static bool IsAnyTouchEnabled => touch1p || touch2p;
    private static bool IsAnyButtonEnabled => button1p || button2p;
    private static bool IsAnyLedEnabled => led1p || led2p;

    private static readonly NproDevice[] nproDevice = [null, null];
    private static readonly InputLatch[] inputLatch = [new(), new()];
    private static readonly InputLatch[] touchLatch = [new(), new()];
    private static readonly IOKeyMap[][] keyMaps = [DefaultKeyMap, DefaultKeyMap];
    private static readonly int[] lastTopLedRgb = [-1, -1];
    private static readonly bool[] monitorThreadRunning = [false, false];
    private static readonly bool[] touchProviderPending = [false, false];
    private static readonly bool[] touchProviderRegistered = [false, false];

    private static void HandleInput(int p, ulong touch, byte buttons, byte extButtons)
    {
        if (IsTouchEnabledForPlayer(p))
        {
            touchLatch[p].Update(touch & TouchMask);
        }

        if (!IsButtonEnabledForPlayer(p)) return;

        ulong buttonState = 0;
        for (int i = 0; i < ButtonBitMap.Length; i++)
        {
            if ((buttons & (1 << i)) != 0)
            {
                buttonState |= 1UL << ButtonBitMap[i];
            }
        }

        buttonState |= (ulong)(extButtons & 0x0F) << 10;
        inputLatch[p].Update(buttonState);
    }

    private static bool TryConnect(int p)
    {
        try
        {
            var device = new NproDevice(p, (touch, buttons, ext) => HandleInput(p, touch, buttons, ext));
            if (!device.TryConnect())
            {
                device.Dispose();
                return false;
            }

            if (device.TryReadExtButtonMap(out var map))
            {
                Volatile.Write(ref keyMaps[p], map);
                MelonLogger.Msg($"[NproIO] {p + 1}P 侧键映射已读取: [{string.Join(", ", map)}]");
            }
            else
            {
                Volatile.Write(ref keyMaps[p], DefaultKeyMap);
                MelonLogger.Msg($"[NproIO] {p + 1}P 固件不支持读取侧键映射，回退到默认映射");
            }

            Volatile.Write(ref nproDevice[p], device);

            if (IsLedEnabledForPlayer(p))
            {
                var topRgb = Volatile.Read(ref lastTopLedRgb[p]);
                if (topRgb >= 0)
                {
                    device.SetTopLedColor((byte)(topRgb >> 16), (byte)(topRgb >> 8), (byte)topRgb);
                }
            }

            if (IsTouchEnabledForPlayer(p))
            {
                touchProviderPending[p] = true;
            }

            MelonLogger.Msg($"[NproIO] Device {p + 1}P connected");
            return true;
        }
        catch (Exception e)
        {
            MelonLogger.Msg($"[NproIO] {p + 1}P 连接失败: {e.Message}");
            return false;
        }
    }

    private static void Disconnect(int p)
    {
        var device = Interlocked.Exchange(ref nproDevice[p], null);
        if (device != null)
        {
            try
            {
                device.Dispose();
            }
            catch
            {
                // ignore
            }
        }

        inputLatch[p].Clear();
        touchLatch[p].Clear();
        touchProviderPending[p] = false;
        MelonLogger.Msg($"[NproIO] Device {p + 1}P disconnected");
    }

    private static void MonitorThread(int p)
    {
        while (true)
        {
            var device = Volatile.Read(ref nproDevice[p]);
            if (device == null || !device.IsConnected)
            {
                if (device != null)
                {
                    Disconnect(p);
                }

                if (!RealHotPlugSupport) return;

                Thread.Sleep(500);
                TryConnect(p);
                continue;
            }

            // 关闭某侧灯光时不得发保活包，否则固件 TaskIO 心跳会被刷新导致一直保持黑灯
            if (IsLedEnabledForPlayer(p))
            {
                device.TickKeepAlive();
            }

            Thread.Sleep(50);
        }
    }

    private static void RegisterPendingTouchProviders()
    {
        for (int p = 0; p < touchProviderPending.Length; p++)
        {
            if (!touchProviderPending[p]) continue;
            touchProviderPending[p] = false;
            if (touchProviderRegistered[p]) continue;
            TouchStatusProvider.RegisterTouchStatusProvider(p, GetTouchState);
            touchProviderRegistered[p] = true;
        }
    }

    private static ulong GetTouchState(int p)
    {
        return IsTouchEnabledForPlayer(p) ? touchLatch[p].ReadBits(TouchMask) : 0;
    }

    public static void OnBeforeEnableCheck()
    {
        for (int i = 0; i < 2; i++)
        {
            if (!ShouldInitForPlayer(i)) continue;
            TryConnect(i);
        }

        for (int i = 0; i < 2; i++)
        {
            if (!ShouldInitForPlayer(i)) continue;
            if (monitorThreadRunning[i]) continue;
            if (!RealHotPlugSupport && Volatile.Read(ref nproDevice[i]) == null) continue;

            monitorThreadRunning[i] = true;
            var p = i;
            var thread = new Thread(() => MonitorThread(p))
            {
                IsBackground = true,
                Name = $"NPro-Monitor-{p + 1}P",
            };
            thread.Start();
        }
    }

    public static void OnAfterPatch()
    {
        RegisterPendingTouchProviders();
        if (!IsAnyButtonEnabled) return;
        JvsSwitchHook.RegisterButtonChecker(IsButtonPushed);
        JvsSwitchHook.RegisterAuxiliaryStateProvider(GetAuxiliaryState);
        JvsSwitchHook.RegisterCustomFnStateProvider(GetCustomFnState);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameMain), "Update")]
    [EnableIf(nameof(IsAnyTouchEnabled))]
    public static void PreGameMainUpdate()
    {
        RegisterPendingTouchProviders();
    }

    private static bool IsButtonPushed(int playerNo, int buttonIndex1To8)
    {
        if (!IsButtonEnabledForPlayer(playerNo)) return false;

        int bufIndex = buttonIndex1To8 switch
        {
            1 => 5,
            2 => 4,
            3 => 3,
            4 => 2,
            5 => 9,
            6 => 8,
            7 => 7,
            8 => 6,
            _ => -1,
        };
        if (bufIndex < 0) return false;

        return inputLatch[playerNo].ReadBit(bufIndex);
    }

    private static void ApplyAuxiliaryInput(ref AuxiliaryState state, IOKeyMap keyMap, bool isPushed, int playerNo)
    {
        switch (keyMap)
        {
            case IOKeyMap.Select1P:
                state.select1P |= isPushed;
                break;
            case IOKeyMap.Select2P:
                state.select2P |= isPushed;
                break;
            case IOKeyMap.Select:
                if (playerNo == 0) state.select1P |= isPushed;
                else state.select2P |= isPushed;
                break;
            case IOKeyMap.Service:
                state.service |= isPushed;
                break;
            case IOKeyMap.Test:
                state.test |= isPushed;
                break;
        }
    }

    private static AuxiliaryState GetAuxiliaryState()
    {
        var auxiliaryState = new AuxiliaryState();
        for (int p = 0; p < 2; p++)
        {
            if (!IsButtonEnabledForPlayer(p)) continue;
            var maps = Volatile.Read(ref keyMaps[p]);
            for (int i = 0; i < 4; i++)
            {
                var isPushed = inputLatch[p].ReadBit(10 + i);
                ApplyAuxiliaryInput(ref auxiliaryState, maps[i], isPushed, p);
            }
        }
        return auxiliaryState;
    }

    private static CustomFnState GetCustomFnState()
    {
        var result = new CustomFnState();
        for (int p = 0; p < 2; p++)
        {
            if (!IsButtonEnabledForPlayer(p)) continue;
            var maps = Volatile.Read(ref keyMaps[p]);
            for (int i = 0; i < 4; i++)
            {
                var isPushed = inputLatch[p].ReadBit(10 + i);
                switch (maps[i])
                {
                    case IOKeyMap.CustomFn1:
                        result.CustomFn1 |= isPushed;
                        break;
                    case IOKeyMap.CustomFn2:
                        result.CustomFn2 |= isPushed;
                        break;
                    case IOKeyMap.CustomFn3:
                        result.CustomFn3 |= isPushed;
                        break;
                    case IOKeyMap.CustomFn4:
                        result.CustomFn4 |= isPushed;
                        break;
                }
            }
        }
        return result;
    }

    /// <summary>
    /// NPro 灯光接管：在 BoardCtrlBase.SendForceCommand 拦截并转发游戏的原始 SEGA 灯板帧。
    /// </summary>
    [HarmonyPatch]
    [EnableIf(typeof(NproIO), nameof(IsAnyLedEnabled))]
    public static class NproLedPatches
    {
        private static readonly FieldInfo ControlBoardField = AccessTools.Field(typeof(Bd15070_4Control), "_board");
        private static readonly ConcurrentDictionary<BoardCtrlBase, int> boardCtrlPlayers = new();

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Bd15070_4Control), MethodType.Constructor, typeof(string), typeof(int))]
        public static void PostControlConstructor(Bd15070_4Control __instance, int index)
        {
            if (index < 0 || index > 1) return;
            if (ControlBoardField?.GetValue(__instance) is BoardBase board && board.GetCtrlBase() is { } ctrl)
            {
                boardCtrlPlayers[ctrl] = index;
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(BoardCtrlBase), nameof(BoardCtrlBase.SendForceCommand))]
        public static bool PreSendForceCommand(BoardCtrlBase __instance, CommandBase cmd)
        {
            if (!boardCtrlPlayers.TryGetValue(__instance, out var p)) return true;
            if (!IsLedEnabledForPlayer(p)) return true;

            var npro = Volatile.Read(ref nproDevice[p]);
            if (npro == null) return true;

            if (cmd != null)
            {
                npro.SendLedPacket(cmd.GetReq());
            }

            return false;
        }
    }

    /// <summary>
    /// NPro 顶灯（Billboard）接管：游戏通过 JVS PWM（IO.Jvs.JvsOutputPwm.Set）驱动顶灯，
    /// 拦截后经 NPro GAME 管道 0x3A 扩展命令转发。返回 void，不阻断原生 JVS 输出（兼容混用 1P/2P）。
    /// </summary>
    [HarmonyPatch]
    [EnableIf(typeof(NproIO), nameof(IsAnyLedEnabled))]
    public static class NproTopLedPatch
    {
        public static MethodBase TargetMethod() =>
            typeof(IO.Jvs).GetNestedType("JvsOutputPwm", BindingFlags.NonPublic | BindingFlags.Public)
                ?.GetMethod("Set", new[] { typeof(byte), typeof(Color32), typeof(bool) });

        public static void Prefix(byte index, Color32 color)
        {
            if (index >= 2) return;
            Volatile.Write(ref lastTopLedRgb[index], (color.r << 16) | (color.g << 8) | color.b);
            if (!IsLedEnabledForPlayer(index)) return;

            Volatile.Read(ref nproDevice[index])?.SetTopLedColor(color.r, color.g, color.b);
        }
    }
}
