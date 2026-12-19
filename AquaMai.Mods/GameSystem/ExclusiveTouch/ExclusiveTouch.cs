using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MelonLoader;
using global::PdxTouch;

#nullable enable
namespace AquaMai.Mods.GameSystem.ExclusiveTouch;

/// <summary>Serializes each USB panel with its player-specific short-press latch.</summary>
public abstract class ExclusiveTouchBase : ExclusiveTouchTransport
{
    private readonly InputLatch _latch = new();
    private readonly Func<TouchSettings?, TouchSettings>? _readCalibration;
    private long _reportSequence;
    private ulong? _lastRead;
    private StringBuilder? _expired;

    /// <summary>Guards the panel, configuration and snapshot as one unit.</summary>
    private protected object Gate { get; } = new();
    /// <summary>Processes the currently bound device's reports.</summary>
    private protected PdxPanel Panel { get; }

    /// <summary>Gets the USB policy staged for the next connection.</summary>
    public UsbConnectionOptions ConnectionSettings => NextConnection;

    /// <summary>Gets the active calibration.</summary>
    public TouchSettings CurrentTouchSettings
    {
        get
        {
            lock (Gate)
            {
                return Panel.Settings;
            }
        }
    }

    /// <summary>Preserves the constructor used by custom full-packet decoders.</summary>
    protected ExclusiveTouchBase(int playerNo, ushort vid, ushort pid, string identifier, int packetSize,
        int minX, int minY, int maxX, int maxY, bool flip, int radius,
        float aExtraRadius = 0, float bExtraRadius = 0, float cExtraRadius = 0, float dExtraRadius = 0,
        float eExtraRadius = 0, int timeoutMilliseconds = 20)
        : this(playerNo, new UsbConnectionOptions(vid, pid, identifier),
            new TouchSettings(radius, aExtraRadius, bExtraRadius, cExtraRadius, dExtraRadius, eExtraRadius,
                timeoutMilliseconds, checked((ushort)minX), checked((ushort)minY),
                checked((ushort)maxX), checked((ushort)maxY), flip), packetSize: packetSize)
    {
    }

    /// <summary>Creates a panel that follows the host's radius settings.</summary>
    private protected ExclusiveTouchBase(int playerNo, UsbConnectionOptions connection,
        Func<TouchSettings?, TouchSettings> readCalibration)
        : this(playerNo, connection, readCalibration(null))
    {
        _readCalibration = readCalibration;
    }

    /// <summary>Creates a panel with an explicit policy and optional replay clock.</summary>
    private protected ExclusiveTouchBase(int playerNo, UsbConnectionOptions connection, TouchSettings settings,
        Func<long>? clock = null, int packetSize = PdxDecoder.ReportSize)
        : base(playerNo, connection ?? throw new ArgumentNullException(nameof(connection)), packetSize)
    {
        Panel = new PdxPanel(settings, (mask, _) => _latch.Update(mask), clock);
        Panel.FingerExpired += RecordExpiry;
    }

    /// <summary>Stages USB parameters for the next connection attempt.</summary>
    public void ConfigureConnection(UsbConnectionOptions options)
    {
        NextConnection = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <summary>Remaps held contacts while preserving their last physical timestamps.</summary>
    public void ConfigureTouch(TouchSettings settings)
    {
        lock (Gate)
        {
            Panel.Configure(settings);
        }
    }

    private void RefreshCalibration(bool polling = false)
    {
        var settings = _readCalibration?.Invoke(Panel.Settings);
        if (settings != null && settings != Panel.Settings)
        {
            ConfigureTouch(settings);
        }
        // Keep poll-triggered expiry in the poll log. Reports must log it before the next poll.
        if (!polling && _expired != null)
        {
            ExclusiveTouchDiagnostics.Log("{0} player={1} calibration timeout=[{2}]",
                DiagnosticName, PlayerNo + 1, _expired);
            _expired = null;
        }
    }

    private void RecordExpiry(byte id)
    {
        if (!ExclusiveTouchDiagnostics.Enabled) return;
        _expired ??= new StringBuilder();
        if (_expired.Length > 0) _expired.Append(',');
        _expired.Append(id);
    }

    /// <inheritdoc/>
    protected override void OnDeviceDisconnected()
    {
        lock (Gate)
        {
            Panel.Disconnect();
            _latch.Clear();
            _lastRead = null;
            _expired = null;
        }
    }

    /// <inheritdoc/>
    protected override void ReceiveReport(byte[] data, int bytesRead)
    {
        if (bytesRead <= 0 || bytesRead > data.Length) return;
        if (bytesRead == data.Length)
        {
            OnTouchData(data);
        }
        else
        {
            Feed(data, bytesRead);
        }
    }

    /// <summary>Legacy extensions receive full buffers only. Bound panels also accept valid prefixes.</summary>
    protected virtual void OnTouchData(byte[] data) => Feed(data, data.Length);

    private void Feed(byte[] data, int bytesRead)
    {
        lock (Gate)
        {
            RefreshCalibration();
            var accepted = Panel.Feed(data, bytesRead);
            if (ExclusiveTouchDiagnostics.Enabled)
            {
                LogReport(data, bytesRead, accepted);
            }
        }
    }

    /// <summary>Formats only the valid transfer prefix and the decoder's reported outcome.</summary>
    private void LogReport(byte[] data, int bytesRead, bool accepted)
    {
        var number = ++_reportSequence;
        if (Panel.FlLayout is { } layout)
        {
            var info = Panel.LastFlReport;
            var reason = info.Status switch
            {
                FlTouchReportStatus.TruncatedHeader => "truncated-header",
                FlTouchReportStatus.TruncatedSlots => "truncated-slots",
                FlTouchReportStatus.Orphan => "zero-count-no-pending",
                FlTouchReportStatus.Accepted when info.DroppedContacts > 0 => "resync",
                _ => info.Status.ToString()
            };
            ExclusiveTouchDiagnostics.Log(
                "FL player={0} layout={1} report={2} {3} bytes={4} required={5} drop-pending={6} take={7} remaining={8} mask=0x{9:X16} raw={10}",
                PlayerNo + 1, layout, number, reason, bytesRead, info.RequiredLength, info.DroppedContacts,
                info.Slots, info.Remaining, Panel.Mask, BitConverter.ToString(data, 0, bytesRead));
            return;
        }
        ExclusiveTouchDiagnostics.Log(
            "{0} player={1} report={2} bytes={3} accepted={4} mask=0x{5:X16} raw={6}",
            DiagnosticName, PlayerNo + 1, number, bytesRead, accepted, Panel.Mask,
            BitConverter.ToString(data, 0, bytesRead));
    }

    /// <inheritdoc/>
    internal override ulong GetTouchState(int player)
    {
        if (player != PlayerNo) return 0;
        lock (Gate)
        {
            RefreshCalibration(polling: true);
            Panel.Poll();
            var result = _latch.Read();
            if (ExclusiveTouchDiagnostics.Enabled && (_expired != null || _lastRead != result))
            {
                ExclusiveTouchDiagnostics.Log(
                    "{0} player={1} poll state=0x{2:X16} result=0x{3:X16} timeout=[{4}]",
                    DiagnosticName, PlayerNo + 1, Panel.Mask, result, _expired);
                _lastRead = result;
            }
            _expired = null;
            return result;
        }
    }

    // Existing custom decoders can still submit individual contacts and batches.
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

    private List<PdxContact>? _contacts;

    protected void HandleFinger(ushort x, ushort y, int fingerId, bool isPressed)
    {
        if ((uint)fingerId > byte.MaxValue) return;
        lock (Gate)
        {
            RefreshCalibration();
            ((IPdxSink)Panel).OnDelta(new PdxContact((byte)fingerId, x, y, isPressed));
        }
    }

    protected void HandleFrame(List<TouchUpdate> updates) => Submit(updates, true);

    protected void HandleReleases(List<TouchUpdate> updates) => Submit(updates, false);

    private void Submit(List<TouchUpdate> updates, bool frame)
    {
        lock (Gate)
        {
            RefreshCalibration();
            _contacts ??= new List<PdxContact>(byte.MaxValue);
            _contacts.Clear();
            foreach (var point in updates)
            {
                if ((uint)point.FingerId <= byte.MaxValue)
                {
                    _contacts.Add(new PdxContact((byte)point.FingerId, point.X, point.Y, point.IsPressed));
                }
            }
            IPdxSink sink = Panel;
            if (frame) sink.OnFrame(_contacts);
            else sink.OnReleases(_contacts);
        }
    }
}

internal static class ExclusiveTouchDiagnostics
{
    private static readonly object Sync = new();
    private static StreamWriter? writer;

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

    public static void Log(string format, params object?[] args)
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
