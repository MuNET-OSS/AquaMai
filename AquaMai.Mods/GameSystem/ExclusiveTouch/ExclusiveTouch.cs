
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using MelonLoader;
using global::PdxTouch;

namespace AquaMai.Mods.GameSystem.ExclusiveTouch;

public abstract class ExclusiveTouchBase(int playerNo, ushort vid, ushort pid, string identifier, int packetSize,
    int minX, int minY, int maxX, int maxY, bool flip, int radius,
    float aExtraRadius = 0, float bExtraRadius = 0, float cExtraRadius = 0, float dExtraRadius = 0, float eExtraRadius = 0,
    int timeoutMilliseconds = 20)
    : ExclusiveTouchTransport(playerNo, new global::PdxTouch.UsbConnectionOptions(vid, pid, identifier), packetSize)
{
    private TouchSensorMapper touchSensorMapper;
    private TouchSettings calibration;

    private class TouchPoint
    {
        public ushort X;
        public ushort Y;
        public ulong Mask;
        public long LastUpdateTick;
        public bool IsActive;
    }

    protected readonly struct TouchUpdate
    {
        public readonly ushort X;
        public readonly ushort Y;
        public readonly int FingerId;
        public readonly bool IsPressed;

        public TouchUpdate(ushort x, ushort y, int fingerId, bool isPressed)
        {
            X = x;
            Y = y;
            FingerId = fingerId;
            IsPressed = isPressed;
        }
    }

    // [手指ID]
    private readonly TouchPoint[] allFingerPoints = new TouchPoint[256];

    // 防吃键
    private readonly InputLatch _touchLatch = new();
    private readonly object touchLock = new();

    private readonly long TouchTimeoutTicks = Stopwatch.Frequency * timeoutMilliseconds / 1000;

    private ulong _lastDiagnosticRead;
    private bool _hasDiagnosticRead;

    /// <inheritdoc/>
    protected override void InitializeTouchState()
    {
        calibration = ReadCalibration(null);
        touchSensorMapper = CreateMapper(calibration);

        for (int i = 0; i < 256; i++)
        {
            allFingerPoints[i] = new TouchPoint();
        }
    }

    /// <summary>Only the radii can change here. The device retains its axes and timeout.</summary>
    /// <returns>Null for fixed radii or the same settings instance until the radii change.</returns>
    private protected virtual TouchSettings ReadCalibration(TouchSettings current) => current;

    private TouchSensorMapper CreateMapper(TouchSettings settings) =>
        new(minX, minY, maxX, maxY, settings?.Radius ?? radius, flip,
            settings?.A ?? aExtraRadius, settings?.B ?? bExtraRadius, settings?.C ?? cExtraRadius,
            settings?.D ?? dExtraRadius, settings?.E ?? eExtraRadius);

    /// <summary>Expires contacts on every poll and before remapping a changed calibration.</summary>
    /// <returns>Expired finger IDs for the poll log, or null when there are none to report.</returns>
    private StringBuilder RefreshContacts(long now, bool poll)
    {
        var updated = ReadCalibration(calibration);
        var remap = updated != calibration;
        if (!poll && !remap) return null;

        if (remap)
        {
            calibration = updated;
            touchSensorMapper = CreateMapper(updated);
        }

        var diagnosticsEnabled = ExclusiveTouchDiagnostics.Enabled;
        StringBuilder timedOut = null;
        for (int i = 0; i < allFingerPoints.Length; i++)
        {
            var point = allFingerPoints[i];
            if (!point.IsActive) continue;
            if (now - point.LastUpdateTick > TouchTimeoutTicks)
            {
                point.IsActive = false;
                if (diagnosticsEnabled)
                {
                    timedOut ??= new StringBuilder();
                    if (timedOut.Length > 0) timedOut.Append(',');
                    timedOut.Append(i);
                }
            }
            else if (remap)
            {
                point.Mask = touchSensorMapper.ParseTouchPoint(point.X, point.Y);
            }
        }

        // A report can trigger recalibration before the next poll sees the expired contacts.
        if (!poll && timedOut != null)
        {
            ExclusiveTouchDiagnostics.Log("{0} player={1} calibration timeout=[{2}]",
                DiagnosticName, PlayerNo + 1, timedOut);
        }
        return timedOut;
    }

    /// <inheritdoc/>
    protected override void ReceiveReport(byte[] data, int bytesRead)
    {
        // Legacy callbacks have no length argument and can only consume a full buffer.
        if (bytesRead > 0 && bytesRead == data.Length)
        {
            OnTouchData(data);
        }
    }

    protected abstract void OnTouchData(byte[] data);

    private void ApplyFinger(TouchUpdate update, long timestamp)
    {
        if (update.FingerId < 0 || update.FingerId >= 256) return;

        var point = allFingerPoints[update.FingerId];
        if (update.IsPressed)
        {
            point.X = update.X;
            point.Y = update.Y;
            point.Mask = touchSensorMapper.ParseTouchPoint(update.X, update.Y);
            point.IsActive = true;
            point.LastUpdateTick = timestamp;
        }
        else
        {
            point.IsActive = false;
        }
    }

    protected void HandleFinger(ushort x, ushort y, int fingerId, bool isPressed)
    {
        // 安全检查，防止越界
        if (fingerId < 0 || fingerId >= 256) return;
        lock (touchLock)
        {
            var now = Stopwatch.GetTimestamp();
            RefreshContacts(now, poll: false);
            ApplyFinger(new TouchUpdate(x, y, fingerId, isPressed), now);
            var state = ComputeActiveMask();
            _touchLatch.Update(state);
            if (ExclusiveTouchDiagnostics.Enabled)
            {
                ExclusiveTouchDiagnostics.Log(
                    "{0} player={1} finger={2} pressed={3} mask=0x{4:X16}",
                    DiagnosticName, PlayerNo + 1, fingerId, isPressed, state);
            }
        }
    }

    private void HandleUpdates(List<TouchUpdate> updates, string eventName, bool replaceState)
    {
        lock (touchLock)
        {
            var now = Stopwatch.GetTimestamp();
            RefreshContacts(now, poll: false);
            if (replaceState)
            {
                for (int i = 0; i < allFingerPoints.Length; i++)
                {
                    allFingerPoints[i].IsActive = false;
                }
            }
            for (int i = 0; i < updates.Count; i++)
            {
                ApplyFinger(updates[i], now);
            }

            var state = ComputeActiveMask();
            _touchLatch.Update(state);
            if (ExclusiveTouchDiagnostics.Enabled)
            {
                ExclusiveTouchDiagnostics.Log(
                    "{0} player={1} {2} updates={3} state=0x{4:X16}",
                    DiagnosticName, PlayerNo + 1, eventName, updates.Count, state);
            }
        }
    }

    protected void HandleFrame(List<TouchUpdate> updates)
    {
        HandleUpdates(updates, "frame-commit", replaceState: true);
    }

    protected void HandleReleases(List<TouchUpdate> updates)
    {
        HandleUpdates(updates, "release-commit", replaceState: false);
    }

    private ulong ComputeActiveMask()
    {
        ulong mask = 0;
        for (int i = 0; i < allFingerPoints.Length; i++)
        {
            if (allFingerPoints[i].IsActive)
                mask |= allFingerPoints[i].Mask;
        }
        return mask;
    }
    internal override ulong GetTouchState(int player)
    {
        if (player != PlayerNo) return 0;
        lock (touchLock)
        {
            var timedOut = RefreshContacts(Stopwatch.GetTimestamp(), poll: true);
            var state = ComputeActiveMask();
            _touchLatch.Update(state);
            var result = _touchLatch.Read();
            if (ExclusiveTouchDiagnostics.Enabled && (timedOut != null || !_hasDiagnosticRead || result != _lastDiagnosticRead))
            {
                ExclusiveTouchDiagnostics.Log(
                    "{0} player={1} poll state=0x{2:X16} result=0x{3:X16} timeout=[{4}]",
                    DiagnosticName, PlayerNo + 1, state, result, timedOut);
                _lastDiagnosticRead = result;
                _hasDiagnosticRead = true;
            }
            return result;
        }
    }
}

internal static class ExclusiveTouchDiagnostics
{
    private static readonly object Sync = new();
    private static StreamWriter writer;

    public static bool Enabled => writer != null;

    public static void Configure(bool enabled)
    {
        if (!enabled) return;

        lock (Sync)
        {
            if (writer != null) return;
            try
            {
                var directory = Path.Combine(Environment.CurrentDirectory, "UserData");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "AquaMaiTouch.log");
                writer = new StreamWriter(path, append: true, Encoding.UTF8)
                {
                    AutoFlush = true
                };
                MelonLogger.Msg($"[ExclusiveTouch] Diagnostic log: {path}");
                Log("session-start");
            }
            catch (Exception e)
            {
                MelonLogger.Error($"[ExclusiveTouch] Cannot open diagnostic log: {e}");
            }
        }
    }

    public static void Log(string format, params object[] args)
    {
        lock (Sync)
        {
            if (writer == null) return;
            try
            {
                writer.WriteLine($"{DateTime.UtcNow:O} {string.Format(format, args)}");
            }
            catch (Exception e)
            {
                MelonLogger.Error($"[ExclusiveTouch] Diagnostic log write failed: {e}");
                writer.Dispose();
                writer = null;
            }
        }
    }
}
