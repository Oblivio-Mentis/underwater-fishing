using UnityEngine;

namespace Raid.World
{
    // Same numbers on every peer for the same campaign seed. Each purpose gets its own
    // stream, so adding a feature type never reshuffles the ones generated before it.
    public struct ReefRandom
    {
        ulong state;

        public ReefRandom(int seed, int stream)
        {
            state = Mix(((ulong)(uint)seed << 32) ^ (uint)stream ^ 0x9E3779B97F4A7C15UL);
        }

        static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public ulong NextULong()
        {
            state += 0x9E3779B97F4A7C15UL;
            return Mix(state);
        }

        public float Value() => (NextULong() >> 40) * (1f / 16777216f);
        public float Range(float min, float max) => min + (max - min) * Value();
        public int Next(int count) => count <= 1 ? 0 : (int)((NextULong() >> 33) % (ulong)count);
        public int Between(int min, int maxInclusive) => min + Next(maxInclusive - min + 1);
        public bool Chance(float probability) => Value() < probability;

        public Vector2 InCircle(float radius)
        {
            float angle = Value() * Mathf.PI * 2;
            float distance = Mathf.Sqrt(Value()) * radius;
            return new Vector2(Mathf.Cos(angle) * distance, Mathf.Sin(angle) * distance);
        }

        public static int Combine(int seed, int a, int b = 0)
        {
            unchecked
            {
                return (int)Mix(((ulong)(uint)seed << 32) ^ ((ulong)(uint)a * 0x2545F4914F6CDD1DUL) ^ (uint)b);
            }
        }
    }

    // Lattice value noise. Integer hashing keeps it identical on every machine.
    public static class ReefNoise
    {
        static float Lattice(int x, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 0x27d4eb2dU ^ (uint)x * 0x165667b1U ^ (uint)z * 0x85ebca77U;
                h ^= h >> 15; h *= 0x2c1b3c6dU; h ^= h >> 12; h *= 0x297a2d39U; h ^= h >> 15;
                return (h & 0xFFFFFF) * (1f / 16777215f);
            }
        }

        static float Fade(float t) => t * t * (3 - 2 * t);

        public static float Value(float x, float z, int seed)
        {
            int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
            float fx = Fade(x - ix), fz = Fade(z - iz);
            float a = Lattice(ix, iz, seed), b = Lattice(ix + 1, iz, seed);
            float c = Lattice(ix, iz + 1, seed), d = Lattice(ix + 1, iz + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
        }

        public static float Fbm(float x, float z, int seed, int octaves = 3)
        {
            float sum = 0, weight = .5f, total = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += Value(x, z, seed + i * 1013) * weight;
                total += weight;
                x = x * 2.03f + 17.1f; z = z * 2.03f - 9.7f; weight *= .5f;
            }
            return sum / total;
        }

        // Sharp crests along noise contours: limestone ribs and fault lines.
        public static float Ridged(float x, float z, int seed)
        {
            float n = 1 - Mathf.Abs(Fbm(x, z, seed, 3) * 2 - 1);
            return n * n;
        }
    }
}
