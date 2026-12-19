using System;
using AquaMai.Mods.GameSystem.ExclusiveTouch;
using AquaMai.Mods.GameSystem.Lib;
using global::PdxTouch;

#nullable enable
namespace AquaMai.Mods.GameSystem.PdxTouch;

/// <summary>Opens an FLTouch interface and negotiates the firmware layout on every connection.</summary>
internal sealed class FlTouchDevice : ExclusiveTouchBase
{
    /// <summary>Creates the fallback transport with the host's configured radii.</summary>
    public FlTouchDevice(int playerNo, string? locationPath)
        : base(playerNo, new UsbConnectionOptions(FlTouchProtocol.VendorId, FlTouchProtocol.ProductId,
            locationPath, FlTouchProtocol.InterfaceNumber),
            new TouchCalibration(playerNo, FlTouchProtocol.TimeoutMilliseconds).Read)
    {
    }

    /// <summary>Creates a panel with explicit settings and an optional replay clock.</summary>
    public FlTouchDevice(int playerNo, UsbConnectionOptions connection, TouchSettings settings, Func<long>? clock = null)
        : base(playerNo, connection, settings, clock)
    {
    }

    /// <inheritdoc/>
    protected override string DiagnosticName => "FL";

    /// <inheritdoc/>
    protected override TouchEndpoint ResolveEndpoint(WinUsbIo.DevicePath devicePath)
    {
        if (devicePath.InterfaceNumber != FlTouchProtocol.InterfaceNumber)
        {
            throw new InvalidOperationException($"FLTouch has unsupported interface {devicePath.InterfaceNumber}");
        }
        return new TouchEndpoint(devicePath.InterfaceNumber, FlTouchProtocol.EndpointId);
    }

    /// <inheritdoc/>
    protected override void InitializeDevice(WinUsbIo.Device device)
    {
        InitializePanel(device.ControlTransfer);
    }

    /// <summary>Performs blocking control transfers outside the input lock.</summary>
    internal void InitializePanel(FlTouchControlTransfer transfer)
    {
        var layout = FlTouchProtocol.Initialize(transfer, out var detail);
        lock (Gate)
        {
            Panel.BindFlTouch(layout);
        }
        if (ExclusiveTouchDiagnostics.Enabled)
        {
            ExclusiveTouchDiagnostics.Log("FL player={0} layout={1} detail={2}", PlayerNo + 1, layout, detail);
        }
    }
}
