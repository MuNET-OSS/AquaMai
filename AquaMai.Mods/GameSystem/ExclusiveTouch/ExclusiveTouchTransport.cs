using System;
using System.Collections.Generic;
using System.Threading;
using AquaMai.Mods.GameSystem.Lib;
using MelonLoader;
using UnityEngine;
using global::PdxTouch;

#nullable enable
namespace AquaMai.Mods.GameSystem.ExclusiveTouch;

/// <summary>Owns the per-player WinUSB lifetime independently of contact processing.</summary>
/// <param name="playerNo">Zero-based player number.</param>
/// <param name="options">Initial USB discovery and read settings.</param>
/// <param name="packetSize">Read buffer capacity in bytes.</param>
public abstract class ExclusiveTouchTransport(int playerNo, UsbConnectionOptions options, int packetSize)
{
    /// <summary>Settings captured on the next connection attempt.</summary>
    protected volatile UsbConnectionOptions NextConnection = options;
    /// <summary>Read timeout belonging to the current connection.</summary>
    private int readTimeoutMs;

    /// <summary>Interface and default USB input endpoint.</summary>
    protected readonly record struct TouchEndpoint(byte InterfaceNumber, byte EndpointId);

    /// <summary>Active read handle, detached on shutdown.</summary>
    private WinUsbIo.Device? connection;
    /// <summary>Protects the active handle.</summary>
    private readonly object deviceLock = new();
    /// <summary>Signals shutdown to the reader.</summary>
    private volatile bool stopping;

    /// <summary>Gets whether an interface is currently open.</summary>
    public bool IsConnected
    {
        get
        {
            lock (deviceLock)
            {
                return connection != null;
            }
        }
    }

    /// <summary>Gets the zero-based player index.</summary>
    protected int PlayerNo => playerNo;

    /// <summary>Initializes any host mapping state before starting the reader.</summary>
    protected virtual void InitializeTouchState()
    {
    }

    /// <summary>Polls the player's current and latched sensors.</summary>
    /// <param name="player">Zero-based player number.</param>
    /// <returns>The player's sensor mask or zero for another player.</returns>
    internal abstract ulong GetTouchState(int player);

    /// <summary>Processes one successful USB transfer.</summary>
    /// <param name="data">Reused input buffer.</param>
    /// <param name="bytesRead">Valid prefix length.</param>
    protected abstract void ReceiveReport(byte[] data, int bytesRead);

    /// <summary>Gets the board name used in diagnostics.</summary>
    protected virtual string DiagnosticName => "ExclusiveTouch";

    /// <summary>Resets protocol state after opening an interface.</summary>
    protected virtual void OnDeviceConnected()
    {
    }

    /// <summary>Releases input when an active connection closes.</summary>
    protected virtual void OnDeviceDisconnected()
    {
    }

    /// <summary>Opens a matching device and starts its background reader.</summary>
    /// <param name="logConnectionFailure">Whether to log failed discovery.</param>
    /// <returns>True when a reader was started.</returns>
    public bool Start(bool logConnectionFailure = true)
    {
        stopping = false;
        if (!TryConnectDevice())
        {
            if (logConnectionFailure)
            {
                MelonLogger.Msg($"[ExclusiveTouch] Cannot connect {playerNo + 1}P");
            }
            return false;
        }

        try
        {
            InitializeTouchState();
            Thread readThread = new(ReadThread);
            readThread.IsBackground = true;
            readThread.Start();
            Application.quitting += () =>
            {
                stopping = true;
                CloseCurrentDevice();
            };
            return true;
        }
        catch (Exception e)
        {
            MelonLogger.Error($"[ExclusiveTouch] Cannot initialize {playerNo + 1}P: {e}");
            CloseCurrentDevice();
            return false;
        }
    }

    /// <summary>Runs board-specific setup before publishing the connection.</summary>
    /// <param name="device">The open interface.</param>
    protected virtual void InitializeDevice(WinUsbIo.Device device)
    {
    }

    /// <summary>Chooses a layout and input endpoint for this interface.</summary>
    /// <param name="devicePath">Candidate interface metadata.</param>
    /// <returns>Selected interface and default input endpoint.</returns>
    protected abstract TouchEndpoint ResolveEndpoint(WinUsbIo.DevicePath devicePath);

    /// <summary>Opens the first matching device using one settings snapshot.</summary>
    /// <returns>True on success.</returns>
    private bool TryConnectDevice()
    {
        var current = NextConnection;
        var identifier = current.Identifier;
        List<WinUsbIo.DevicePath> paths;
        try
        {
            paths = WinUsbIo.EnumerateWinUsbInterfaces(current.VendorId, current.ProductId);
        }
        catch (Exception e)
        {
            MelonLogger.Error($"[ExclusiveTouch] Cannot enumerate {playerNo + 1}P: {e.Message}");
            return false;
        }

        if (ExclusiveTouchDiagnostics.Enabled)
        {
            ExclusiveTouchDiagnostics.Log(
                "{0} player={1} device-scan identifier={2} interface-count={3}",
                DiagnosticName, playerNo + 1, identifier, paths.Count);
        }

        for (var index = 0; index < paths.Count; index++)
        {
            var path = paths[index];
            if (current.InterfaceNumber.HasValue && path.InterfaceNumber != current.InterfaceNumber.Value)
            {
                continue;
            }
            WinUsbIo.Device? newDevice = null;
            try
            {
                var metadataMatch = path.MatchesIdentifier(identifier);
                var selectedEndpoint = ResolveEndpoint(path);
                if (ExclusiveTouchDiagnostics.Enabled)
                {
                    ExclusiveTouchDiagnostics.Log(
                        "{0} player={1} device-candidate index={2} path={3} interface={4} metadata-match={5}",
                        DiagnosticName, playerNo + 1, index, path.Path, path.InterfaceNumber, metadataMatch);
                }

                newDevice = WinUsbIo.Device.Open(path.Path, current.EndpointId ?? selectedEndpoint.EndpointId);
                newDevice.SetAutoSuspend(current.AutoSuspend);

                if (!metadataMatch && !MatchesSerial(newDevice, identifier))
                {
                    newDevice.Dispose();
                    continue;
                }

                InitializeDevice(newDevice);
                OnDeviceConnected();
                lock (deviceLock)
                {
                    if (stopping)
                    {
                        CloseDevice(newDevice);
                        return false;
                    }

                    readTimeoutMs = current.ReadTimeoutMs;
                    connection = newDevice;
                }
                ExclusiveTouchDiagnostics.Log(
                    "{0} player={1} connected identifier={2} device-path={3} driver=WinUSB interface={4} endpoint=0x{5:X2}",
                    DiagnosticName, playerNo + 1, identifier, path.Path,
                    selectedEndpoint.InterfaceNumber, current.EndpointId ?? selectedEndpoint.EndpointId);
                return true;
            }
            catch (Exception e)
            {
                newDevice?.Dispose();
                ExclusiveTouchDiagnostics.Log(
                    "{0} player={1} candidate path={2} failed={3}",
                    DiagnosticName, playerNo + 1, path.Path, e.Message);
            }
        }

        return false;
    }

    /// <summary>Checks the configured selector against the opened device.</summary>
    /// <param name="device">Open interface.</param>
    /// <param name="identifier">Requested serial.</param>
    /// <returns>True on a case-insensitive match.</returns>
    private static bool MatchesSerial(WinUsbIo.Device device, string identifier)
    {
        var serial = device.SerialNumber?.Trim();
        return !string.IsNullOrWhiteSpace(serial) &&
               string.Equals(identifier?.Trim(), serial, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Detaches and closes the current device at most once.</summary>
    private void CloseCurrentDevice()
    {
        WinUsbIo.Device? oldConnection;
        lock (deviceLock)
        {
            oldConnection = connection;
            connection = null;
        }

        if (oldConnection != null)
        {
            CloseDevice(oldConnection);
            OnDeviceDisconnected();
        }
    }

    /// <summary>Checks whether the read still belongs to this connection.</summary>
    /// <param name="target">Source of the read.</param>
    /// <returns>True while the same device is active.</returns>
    private bool IsCurrentDevice(WinUsbIo.Device target)
    {
        lock (deviceLock)
        {
            return ReferenceEquals(target, connection);
        }
    }

    /// <summary>Closes a device and logs transport failures.</summary>
    /// <param name="target">Device to close.</param>
    private void CloseDevice(WinUsbIo.Device target)
    {
        try
        {
            target.Dispose();
        }
        catch (Exception e)
        {
            MelonLogger.Warning($"[ExclusiveTouch] Cannot close {playerNo + 1}P device: {e.Message}");
        }
    }

    /// <summary>Drains USB transfers and reconnects after a read failure.</summary>
    private void ReadThread()
    {
        byte[] buffer = new byte[packetSize];

        try
        {
            while (!stopping)
            {
                WinUsbIo.Device? currentConnection;
                lock (deviceLock)
                {
                    currentConnection = connection;
                }

                if (currentConnection == null)
                {
                    Thread.Sleep(1000);
                    if (!stopping)
                    {
                        TryConnectDevice();
                    }
                    continue;
                }

                try
                {
                    while (!stopping)
                    {
                        int bytesRead = currentConnection.Read(buffer, 0, buffer.Length, readTimeoutMs);
                        if (bytesRead == 0)
                        {
                            continue;
                        }
                        if (bytesRead < 0)
                        {
                            if (stopping)
                            {
                                break;
                            }
                            MelonLogger.Msg($"[ExclusiveTouch] {playerNo + 1}P: 读取错误，尝试重连");
                            ExclusiveTouchDiagnostics.Log(
                                "{0} player={1} reconnect reason=read-error",
                                DiagnosticName, playerNo + 1);
                            CloseCurrentDevice();
                            break;
                        }

                        if (IsCurrentDevice(currentConnection))
                        {
                            ReceiveReport(buffer, bytesRead);
                        }
                    }
                }
                catch (Exception e)
                {
                    if (stopping)
                    {
                        break;
                    }
                    MelonLogger.Msg($"[ExclusiveTouch] {playerNo + 1}P: 读取异常: {e.Message}，尝试重连");
                    ExclusiveTouchDiagnostics.Log(
                        "{0} player={1} reconnect reason=read-exception error={2}",
                        DiagnosticName, playerNo + 1, e.Message);
                    CloseCurrentDevice();
                }
            }
        }
        finally
        {
            CloseCurrentDevice();
        }
    }
}
