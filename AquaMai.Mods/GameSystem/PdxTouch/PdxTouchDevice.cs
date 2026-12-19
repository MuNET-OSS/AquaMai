using System;
using AquaMai.Mods.GameSystem.ExclusiveTouch;
using AquaMai.Mods.GameSystem.Lib;
using global::PdxTouch;
using PdxTouchConfig = AquaMai.Mods.GameSystem.PdxTouch.PdxTouch;

#nullable enable
namespace AquaMai.Mods.GameSystem.PdxTouch
{
    /// <summary>Publishes decoded masks through the existing per-player input latch.</summary>
    internal sealed class PdxTouchDevice : ExclusiveTouchTransport
    {
        /// <summary>Serializes input and the consuming read.</summary>
        private readonly object _gate = new();
        /// <summary>Retains brief touches until the player's next poll.</summary>
        private readonly InputLatch _latch = new();
        /// <summary>Processes one player's PDX reports.</summary>
        private readonly PdxPanel _panel;

        /// <summary>Sequence number used only for opt-in report logging.</summary>
        private long _reportSequence;

        /// <summary>Preserves the existing device factory signature and configured defaults.</summary>
        /// <param name="playerNo">Zero-based player index.</param>
        /// <param name="locationPath">Device selector.</param>
        public PdxTouchDevice(int playerNo, string? locationPath)
            : base(playerNo, 0x3356, 0x3003, locationPath, PdxDecoder.ReportSize)
        {
            TouchSettings settings;
            try
            {
                settings = new TouchSettings(
                    PdxTouchConfig.radius,
                    PdxTouchConfig.aAreaExtraRadius,
                    PdxTouchConfig.bAreaExtraRadius,
                    PdxTouchConfig.cAreaExtraRadius,
                    PdxTouchConfig.dAreaExtraRadius,
                    PdxTouchConfig.eAreaExtraRadius);
            }
            catch (ArgumentOutOfRangeException ex)
            {
                ExclusiveTouchDiagnostics.Log("PDX player={0} invalid calibration: {1}, using defaults",
                    playerNo + 1, ex.ParamName);
                settings = new TouchSettings(20, b: 25, e: 30);
            }
            _panel = new PdxPanel(settings, (mask, _) => _latch.Update(mask));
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
                _panel.Poll();
                return _latch.Read();
            }
        }
    }
}
