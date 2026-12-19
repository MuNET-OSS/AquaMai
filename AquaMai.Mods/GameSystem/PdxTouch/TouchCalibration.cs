using System;
using AquaMai.Mods.GameSystem.ExclusiveTouch;
using global::PdxTouch;

#nullable enable
namespace AquaMai.Mods.GameSystem.PdxTouch;

/// <summary>Tracks host radius edits for one device under its input lock.</summary>
internal sealed class TouchCalibration(int playerNo, int timeoutMilliseconds = 20)
{
    internal const int DefaultRadius = 20;
    internal const float DefaultB = 25;
    internal const float DefaultE = 30;

    private readonly record struct Radii(in int Radius, in float A, in float B, in float C, in float D, in float E);
    private Radii? lastRead;

    /// <summary>Returns the last good settings on invalid edits, or the host defaults at startup.</summary>
    public TouchSettings Read(TouchSettings? previous = null)
    {
        // Pass by reference because Mono can inline readonly fields updated by Config.SetEntryValue.
        var current = new Radii(in PdxTouch.radius, in PdxTouch.aAreaExtraRadius, in PdxTouch.bAreaExtraRadius,
            in PdxTouch.cAreaExtraRadius, in PdxTouch.dAreaExtraRadius, in PdxTouch.eAreaExtraRadius);
        if (previous != null && current == lastRead)
        {
            return previous;
        }

        // Remember invalid edits too, so a bad value is only rejected once per change.
        lastRead = current;
        try
        {
            return previous == null
                ? new TouchSettings(current.Radius, current.A, current.B, current.C, current.D, current.E, timeoutMilliseconds)
                : new TouchSettings(current.Radius, current.A, current.B, current.C, current.D, current.E,
                    previous.TimeoutMilliseconds, (ushort)previous.MinX, (ushort)previous.MinY,
                    (ushort)previous.MaxX, (ushort)previous.MaxY, previous.SwapAxes);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            ExclusiveTouchDiagnostics.Log("player={0} invalid calibration: {1}, using {2}", playerNo + 1,
                ex.ParamName, previous == null ? "defaults" : "previous settings");
            return previous ?? new TouchSettings(DefaultRadius, b: DefaultB, e: DefaultE, timeoutMilliseconds: timeoutMilliseconds);
        }
    }
}
