using System;
using System.IO;
using System.Text;
using AquaMai.Config.Attributes;
using AquaMai.Core;
using AquaMai.Core.Helpers;
using AquaMai.Mods.GameSettings;
using MelonLoader;
using UnityEngine;
using global::PdxTouch;
using global::PdxTouch.Sdk;
using global::PdxTouch.Sdk.Windows;

#nullable enable
namespace AquaMai.Mods.GameSystem.PdxTouch;

[ConfigCollapseNamespace]
[ConfigSection("PDX 独占触摸")]
public class PdxTouch
{
    [ConfigEntry("触摸体积半径", zh: "基准是 1440x1440")]
    public static readonly int radius = 20;

    [ConfigEntry("A 区额外半径",
        en: "Extra radius for A area (outer ring buttons). Can be negative to shrink.",
        zh: "A 区（外圈按键）的额外半径，可以为负值来缩小")]
    public static readonly float aAreaExtraRadius = 0;

    [ConfigEntry("B 区额外半径",
        en: "Extra radius for B area (middle ring sensors). Can be negative to shrink.",
        zh: "B 区（中圈传感器）的额外半径，可以为负值来缩小")]
    public static readonly float bAreaExtraRadius = 25;

    [ConfigEntry("C 区额外半径",
        en: "Extra radius for C area (center sensors). Can be negative to shrink.",
        zh: "C 区（中心传感器）的额外半径，可以为负值来缩小")]
    public static readonly float cAreaExtraRadius = 0;

    [ConfigEntry("D 区额外半径",
        en: "Extra radius for D area (inner ring sensors). Can be negative to shrink.",
        zh: "D 区（内圈传感器）的额外半径，可以为负值来缩小")]
    public static readonly float dAreaExtraRadius = 0;

    [ConfigEntry("E 区额外半径",
        en: "Extra radius for E area (innermost ring sensors). Can be negative to shrink.",
        zh: "E 区（最内圈传感器）的额外半径，可以为负值来缩小")]
    public static readonly float eAreaExtraRadius = 30;

    [ConfigEntry("1P 设备标识", zh: "USB 序列号或端口路径，例如 2.2。请使用配置工具中显示的标识。留空则使用第一个检测到的设备作为 1P")]
    public static readonly string path1p = "";

    [ConfigEntry("2P 设备标识")]
    public static readonly string path2p = "";

    [ConfigEntry("触摸诊断日志",
        en: "Write touch report diagnostics to UserData/AquaMaiTouch.log.",
        zh: "将触摸报告诊断信息写入 UserData/AquaMaiTouch.log")]
    public static readonly bool diagnosticLog = false;

    public static void OnBeforeEnableCheck()
    {
        var settings = CreateSettings();
        var log = diagnosticLog ? OpenLog() : null;
        var first = !string.IsNullOrWhiteSpace(path1p);
        var second = !string.IsNullOrWhiteSpace(path2p);
        if (first || !second)
        {
            RegisterPlayer(0, path1p, settings, log);
        }
        if (second)
        {
            RegisterPlayer(1, path2p, settings, log);
        }
        if (log != null)
        {
            Application.quitting += log.Dispose;
        }
    }

    private static TouchSettings CreateSettings()
    {
        try
        {
            return new TouchSettings(radius, aAreaExtraRadius, bAreaExtraRadius, cAreaExtraRadius,
                dAreaExtraRadius, eAreaExtraRadius);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            MelonLogger.Warning($"[PdxTouch] Invalid {ex.ParamName}, using default radii");
            return new TouchSettings(20, b: 25, e: 30);
        }
    }

    private static void RegisterPlayer(int playerNo, string identifier, TouchSettings settings, TextWriter? log)
    {
        TouchDevice? device = null;
        var quitting = false;

        void Shutdown()
        {
            quitting = true;
            try
            {
                device?.Dispose();
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[PdxTouch] Failed to close {playerNo + 1}P: {ex}");
            }
        }

        try
        {
            var options = new TouchDeviceOptions(settings, connection: new UsbConnectionOptions(identifier: identifier));
            device = TouchDeviceFactory.Create(options);
            var latch = new InputLatch();
            var adjusted = false;
            ulong state = 0;
            Action snapshot = () => state = latch.Read();

            // The SDK serializes these callbacks and the snapshot, including between-frame pulses.
            device.StateChanged += latch.Update;
            device.Disconnected += latch.Clear;
            if (log != null)
            {
                device.Diagnostic += message => log.WriteLine($"{DateTime.UtcNow:O} player={playerNo + 1} {message}");
            }

            // A registered provider takes over this player's panel and cannot be removed.
            device.Start();
            Application.quitting += Shutdown;
            TouchStatusProvider.RegisterTouchStatusProvider(playerNo, requestedPlayer =>
            {
                if (quitting || requestedPlayer != playerNo) return 0;

                // Only the game thread may patch JudgeAdjust. Reconnects must not add another offset.
                if (!adjusted && device.IsConnected)
                {
                    adjusted = true;
                    JudgeAdjust.shouldEnableImplicitly = true;
                    Startup.ApplyPatch(typeof(JudgeAdjust));
                    if (playerNo == 0) JudgeAdjust.b_1P += 1.0;
                    else JudgeAdjust.b_2P += 1.0;
                    MelonLogger.Msg($"[PdxTouch] {playerNo + 1}P connected");
                }

                device.Poll(snapshot);
                return state;
            });
        }
        catch (Exception ex)
        {
            Application.quitting -= Shutdown;
            MelonLogger.Error($"[PdxTouch] Failed to register {playerNo + 1}P: {ex}");
            Shutdown();
        }
    }

    private static TextWriter? OpenLog()
    {
        try
        {
            var directory = Path.Combine(Environment.CurrentDirectory, "UserData");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "AquaMaiTouch.log");
            var writer = new StreamWriter(path, append: true, Encoding.UTF8) { AutoFlush = true };
            MelonLogger.Msg($"[PdxTouch] Diagnostic log: {path}");
            return TextWriter.Synchronized(writer);
        }
        catch (Exception ex)
        {
            MelonLogger.Error($"[PdxTouch] Cannot open diagnostic log: {ex.Message}");
            return null;
        }
    }
}
