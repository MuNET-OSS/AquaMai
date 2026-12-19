using global::PdxTouch;

namespace AquaMai.Mods.GameSystem.ExclusiveTouch;

/// <summary>Compatibility adapter for callers using floating-point coordinate ranges.</summary>
public class TouchSensorMapper(float minX, float minY, float maxX, float maxY, float radius, bool flip,
    float aExtraRadius = 0, float bExtraRadius = 0, float cExtraRadius = 0, float dExtraRadius = 0, float eExtraRadius = 0)
{
    private readonly TouchSettings _settings = new(radius, aExtraRadius, bExtraRadius,
        cExtraRadius, dExtraRadius, eExtraRadius, swapAxes: flip);

    public ulong ParseTouchPoint(float x, float y)
    {
        return SensorMapper.MapRange(x, y, minX, minY, maxX, maxY, _settings);
    }
}
