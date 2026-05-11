using Unity.Burst;
using Unity.Mathematics;

[BurstCompile]
public static class FractalTreeBurstMath
{
    public const float GoldenAngleDegrees = 137.507764f;
    public const float TwoPi = math.PI2;

    public static uint Hash(uint a, uint b, uint c, uint d = 0u)
    {
        unchecked
        {
            uint h = 0x811C9DC5u;
            h = (h ^ (a + 0x9E3779B9u)) * 0x01000193u;
            h = (h ^ (b + 0x85EBCA6Bu)) * 0x01000193u;
            h = (h ^ (c + 0xC2B2AE35u)) * 0x01000193u;
            h = (h ^ (d + 0x27D4EB2Fu)) * 0x01000193u;
            h ^= h >> 16;
            h *= 0x7FEB352Du;
            h ^= h >> 15;
            h *= 0x846CA68Bu;
            h ^= h >> 16;
            return h == 0u ? 1u : h;
        }
    }

    public static float3 NormalizeOrFallback(float3 value, float3 fallback)
    {
        return math.lengthsq(value) > 1e-8f ? math.normalize(value) : math.normalize(fallback);
    }

    public static float3 AnyPerpendicular(float3 direction)
    {
        float3 normalized = NormalizeOrFallback(direction, new float3(0f, 0f, 1f));
        float3 axis = math.abs(math.dot(normalized, new float3(0f, 1f, 0f))) < 0.92f
            ? new float3(0f, 1f, 0f)
            : new float3(1f, 0f, 0f);
        float3 perpendicular = math.cross(direction, axis);
        return math.lengthsq(perpendicular) > 1e-8f
            ? math.normalize(perpendicular)
            : new float3(0f, 0f, 1f);
    }

    public static float3 ProjectOnPlaneOrFallback(float3 value, float3 normal, float3 fallback)
    {
        float3 projected = value - normal * math.dot(value, normal);
        if (math.lengthsq(projected) > 1e-8f)
            return math.normalize(projected);
        return AnyPerpendicular(fallback);
    }

    public static quaternion SafeLookRotation(float3 forward, float3 up)
    {
        forward = NormalizeOrFallback(forward, new float3(0f, 0f, 1f));
        float3 projectedUp = up - forward * math.dot(up, forward);
        if (math.lengthsq(projectedUp) < 1e-8f)
            projectedUp = AnyPerpendicular(forward);
        else
            projectedUp = math.normalize(projectedUp);

        return quaternion.LookRotation(forward, projectedUp);
    }

    public static float Smooth01(float t)
    {
        t = math.saturate(t);
        return t * t * (3f - 2f * t);
    }

    public static float3 RotateAroundAxis(float3 vector, float3 axis, float angleRadians)
    {
        return math.mul(quaternion.AxisAngle(axis, angleRadians), vector);
    }

    public static float3 RotateAroundAxisDegrees(float3 vector, float3 axis, float angleDegrees)
    {
        return math.mul(quaternion.AxisAngle(axis, math.radians(angleDegrees)), vector);
    }

    public static float3 ProjectOnPlane(float3 value, float3 normal)
    {
        return value - normal * math.dot(value, normal);
    }

    public static float3 Slerp(float3 from, float3 to, float t)
    {
        float fromLen = math.length(from);
        float toLen = math.length(to);
        if (fromLen < 1e-8f || toLen < 1e-8f)
            return math.lerp(from, to, t);

        float3 fromN = from / fromLen;
        float3 toN = to / toLen;
        float d = math.clamp(math.dot(fromN, toN), -1f, 1f);
        if (d > 0.9995f)
            return math.normalize(math.lerp(fromN, toN, t)) * math.lerp(fromLen, toLen, t);

        float theta = math.acos(d);
        float sinTheta = math.sin(theta);
        float a = math.sin((1f - t) * theta) / sinTheta;
        float b = math.sin(t * theta) / sinTheta;
        float3 dir = fromN * a + toN * b;
        return math.normalize(dir) * math.lerp(fromLen, toLen, t);
    }

    public static quaternion FromToRotation(float3 from, float3 to)
    {
        from = NormalizeOrFallback(from, new float3(0f, 0f, 1f));
        to = NormalizeOrFallback(to, new float3(0f, 0f, 1f));
        float d = math.dot(from, to);
        if (d > 0.99999f)
            return quaternion.identity;
        if (d < -0.99999f)
        {
            float3 axisOrtho = AnyPerpendicular(from);
            return quaternion.AxisAngle(axisOrtho, math.PI);
        }
        float3 axis = math.cross(from, to);
        float axisLen = math.length(axis);
        if (axisLen < 1e-8f)
            return quaternion.identity;
        axis /= axisLen;
        float angle = math.acos(math.clamp(d, -1f, 1f));
        return quaternion.AxisAngle(axis, angle);
    }
}

public struct FractalTreeBurstRandom
{
    private uint state;

    public FractalTreeBurstRandom(uint seed)
    {
        state = seed == 0u ? 0x6E624EB7u : seed;
    }

    public uint NextUInt()
    {
        unchecked
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }
    }

    public float NextFloat()
    {
        return (NextUInt() & 0x00FFFFFFu) / 16777216f;
    }

    public float Range(float min, float max)
    {
        return math.lerp(min, max, NextFloat());
    }

    public int RangeInt(int minInclusive, int maxInclusive)
    {
        if (maxInclusive <= minInclusive)
            return minInclusive;
        return minInclusive + (int)(NextUInt() % (uint)(maxInclusive - minInclusive + 1));
    }

    public float3 UnitVector()
    {
        float z = Range(-1f, 1f);
        float angle = Range(0f, FractalTreeBurstMath.TwoPi);
        float radius = math.sqrt(math.max(0f, 1f - z * z));
        return new float3(math.cos(angle) * radius, z, math.sin(angle) * radius);
    }

    public float3 InsideUnitSphere()
    {
        return UnitVector() * math.pow(NextFloat(), 1f / 3f);
    }
}
