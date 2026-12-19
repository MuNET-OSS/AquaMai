using System;
using AquaMai.Mods.GameSystem.ExclusiveTouch;
using AquaMai.Mods.GameSystem.Lib;
using global::PdxTouch;
using Options = AquaMai.Mods.GameSystem.PdxTouch.PdxTouch;

#nullable enable
namespace AquaMai.Mods.GameSystem.PdxTouch
{
    /// <summary>Publishes decoded masks through the existing per-player input latch.</summary>
    internal sealed class PdxTouchDevice : ExclusiveTouchTransport
    {
        /// <summary>Serializes input, configuration and the consuming read.</summary>
        private readonly object _gate = new();
        /// <summary>Retains brief touches until the player's next poll.</summary>
        private readonly InputLatch _latch = new();
        /// <summary>Processes one player's PDX reports.</summary>
        private readonly PdxPanel _panel;

        /// <summary>Only devices created by the host factory follow AquaMai configuration changes.</summary>
        private Calibration? _hostCalibration;

        /// <summary>Captures the six configured radii without allocating on every read.</summary>
        private readonly record struct Calibration(in int Radius, in float A, in float B, in float C, in float D, in float E)
        {
            // Mono can inline static readonly values even after Config.SetEntryValue writes them.
            // Read the fields by reference so subsequent changes are visible to the active device.
            public static Calibration Read() => new(in Options.radius, in Options.aAreaExtraRadius,
                in Options.bAreaExtraRadius, in Options.cAreaExtraRadius, in Options.dAreaExtraRadius,
                in Options.eAreaExtraRadius);

            public TouchSettings ToSettings(TouchSettings? previous = null) => previous == null
                ? new TouchSettings(Radius, A, B, C, D, E)
                : new TouchSettings(Radius, A, B, C, D, E, previous.TimeoutMilliseconds,
                    (ushort)previous.MinX, (ushort)previous.MinY, (ushort)previous.MaxX, (ushort)previous.MaxY,
                    previous.SwapAxes);
        }

        /// <summary>Sequence number used only for opt-in report logging.</summary>
        private long _reportSequence;

        /// <summary>Gets the immutable USB policy for the next connection attempt.</summary>
        public UsbConnectionOptions ConnectionSettings => NextConnection;

        /// <summary>Gets the active immutable touch configuration.</summary>
        public TouchSettings CurrentTouchSettings
        {
            get
            {
                lock (_gate)
                {
                    return _panel.Settings;
                }
            }
        }

        /// <summary>Preserves the existing device factory signature and configured defaults.</summary>
        /// <param name="playerNo">Zero-based player index.</param>
        /// <param name="locationPath">Device selector.</param>
        public PdxTouchDevice(int playerNo, string? locationPath)
            : this(playerNo, locationPath, Calibration.Read())
        {
        }

        private PdxTouchDevice(int playerNo, string? locationPath, Calibration calibration)
            : this(playerNo, new UsbConnectionOptions(identifier: locationPath), calibration.ToSettings())
        {
            _hostCalibration = calibration;
        }

        /// <summary>Creates a player-specific transport and latch.</summary>
        /// <param name="playerNo">Zero-based player index.</param>
        /// <param name="connection">USB settings for the first attempt.</param>
        /// <param name="settings">Initial touch settings.</param>
        /// <param name="clock">Optional Stopwatch-compatible replay clock.</param>
        /// <exception cref="ArgumentNullException">Required settings are missing.</exception>
        public PdxTouchDevice(int playerNo, UsbConnectionOptions connection, TouchSettings settings, Func<long>? clock = null)
            : base(playerNo, connection ?? throw new ArgumentNullException(nameof(connection)), PdxDecoder.ReportSize)
        {
            _panel = new PdxPanel(settings, (mask, ticks) => _latch.Update(mask), clock);
        }

        /// <summary>Stages USB parameters for the next connection attempt.</summary>
        /// <param name="options">Complete replacement policy.</param>
        /// <exception cref="ArgumentNullException">Missing options.</exception>
        public void ConfigureConnection(UsbConnectionOptions options)
        {
            NextConnection = options ?? throw new ArgumentNullException(nameof(options));
        }

        /// <summary>Immediately remaps held contacts and applies the new lifetime.</summary>
        /// <param name="settings">Replacement touch policy.</param>
        /// <exception cref="ArgumentNullException">Missing settings.</exception>
        public void ConfigureTouch(TouchSettings settings)
        {
            lock (_gate)
            {
                _panel.Configure(settings);
            }
        }

        /// <summary>Applies changed radii under the input lock, including while a finger is stationary.</summary>
        private void RefreshCalibration()
        {
            if (_hostCalibration is not { } previous)
            {
                return;
            }

            var current = Calibration.Read();
            if (current == previous)
            {
                return;
            }

            // Remember rejected values too, so a bad edit cannot throw on every report.
            _hostCalibration = current;
            TouchSettings settings;
            try
            {
                settings = current.ToSettings(_panel.Settings);
            }
            catch (ArgumentOutOfRangeException ex)
            {
                ExclusiveTouchDiagnostics.Log("PDX player={0} invalid calibration: {1}", PlayerNo + 1, ex.Message);
                return;
            }
            ConfigureTouch(settings);
        }

        /// <inheritdoc/>
        protected override string DiagnosticName => _panel.IsAt32 ? "PDX-AT32" : "PDX";

        /// <inheritdoc/>
        protected override TouchEndpoint ResolveEndpoint(WinUsbIo.DevicePath devicePath)
        {
            lock (_gate)
            {
                return new TouchEndpoint(devicePath.InterfaceNumber, _panel.Bind(devicePath.InterfaceNumber));
            }
        }

        /// <inheritdoc/>
        protected override void OnDeviceDisconnected()
        {
            lock (_gate)
            {
                _panel.Disconnect();
                _latch.Clear();
            }
        }

        /// <inheritdoc/>
        protected override void ReceiveReport(byte[] data, int bytesRead)
        {
            lock (_gate)
            {
                RefreshCalibration();
                var accepted = _panel.Feed(data, bytesRead);
                if (ExclusiveTouchDiagnostics.Enabled)
                {
                    ExclusiveTouchDiagnostics.Log(
                        "{0} player={1} report={2} bytes={3} accepted={4} mask=0x{5:X16} raw={6}",
                        DiagnosticName, PlayerNo + 1, ++_reportSequence, bytesRead, accepted, _panel.Mask,
                        BitConverter.ToString(data, 0, bytesRead));
                }
            }
        }

        /// <inheritdoc/>
        internal override ulong GetTouchState(int player)
        {
            if (player != PlayerNo)
            {
                return 0;
            }
            lock (_gate)
            {
                RefreshCalibration();
                _panel.Poll();
                return _latch.Read();
            }
        }
    }
}
