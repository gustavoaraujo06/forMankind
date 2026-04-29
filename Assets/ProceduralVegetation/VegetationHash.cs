using UnityEngine;

public static class VegetationHash
{
    public static int Combine(params int[] values)
    {
        unchecked
        {
            uint hash = 2166136261u;
            for (int i = 0; i < values.Length; i++)
            {
                hash ^= (uint)values[i];
                hash *= 16777619u;
            }

            return (int)(hash & 0x7fffffff);
        }
    }

    public static float Random01(int seed)
    {
        unchecked
        {
            uint x = (uint)seed;
            x ^= x >> 16;
            x *= 2246822519u;
            x ^= x >> 13;
            x *= 3266489917u;
            x ^= x >> 16;
            return (x & 0x00ffffff) / 16777215f;
        }
    }

    public static float Range(int seed, float min, float max)
    {
        if (max < min)
            (min, max) = (max, min);

        return Mathf.Lerp(min, max, Random01(seed));
    }

    public static int Range(int seed, int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive)
            return minInclusive;

        int range = maxExclusive - minInclusive;
        return minInclusive + Mathf.FloorToInt(Random01(seed) * range) % range;
    }

    public static Vector2 Jitter2D(int seed)
    {
        return new Vector2(
            Random01(Combine(seed, 17)),
            Random01(Combine(seed, 31)));
    }
}
