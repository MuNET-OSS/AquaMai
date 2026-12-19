using AquaMai.Mods.GameSystem.ExclusiveTouch;
using AquaMai.Mods.GameSystem.Lib;
using global::PdxTouch;

#nullable enable
namespace AquaMai.Mods.GameSystem.PdxTouch;

/// <summary>Selects the modern PDX or AT32 decoder for the opened interface.</summary>
internal sealed class PdxTouchDevice : ExclusiveTouchBase
{
    /// <summary>Creates the preferred transport with the host's configured radii.</summary>
    public PdxTouchDevice(int playerNo, string? locationPath)
        : base(playerNo, 0x3356, 0x3003, locationPath, PdxDecoder.ReportSize,
            PdxTouch.CreateSettings(playerNo))
    {
    }

    /// <inheritdoc/>
    protected override string DiagnosticName => Panel.IsAt32 ? "PDX-AT32" : "PDX";

    /// <inheritdoc/>
    protected override TouchEndpoint ResolveEndpoint(WinUsbIo.DevicePath devicePath)
    {
        lock (Gate)
        {
            return new TouchEndpoint(devicePath.InterfaceNumber, Panel.Bind(devicePath.InterfaceNumber));
        }
    }
}
