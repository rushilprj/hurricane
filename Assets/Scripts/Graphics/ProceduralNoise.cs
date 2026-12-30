using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Hurricane.Graphics
{
    /// <summary>
    /// Fast, deterministic, thread-safe 2D/3D procedural noise library.
    /// Provides Perlin, Tileable Perlin, FBM (Fractal Brownian Motion),
    /// Voronoi/Worley (F1, F2-F1, CellID), Ridged Multifractal, and Domain Warping.
    /// </summary>
    public static class ProceduralNoise
    {
        private const float Sqrt2Inv = 0.70710678f;
        private const float Sqrt3Inv = 0.57735027f;

        // 16 unit-length 2D gradients for Perlin2D
        private static readonly Vector2[] Gradients2D =
        {
            new Vector2( 1f,  0f), new Vector2(-1f,  0f),
            new Vector2( 0f,  1f), new Vector2( 0f, -1f),
            new Vector2( Sqrt2Inv,  Sqrt2Inv), new Vector2(-Sqrt2Inv,  Sqrt2Inv),
            new Vector2( Sqrt2Inv, -Sqrt2Inv), new Vector2(-Sqrt2Inv, -Sqrt2Inv),
            new Vector2( 0.9238795f,  0.3826834f), new Vector2(-0.9238795f,  0.3826834f),
            new Vector2( 0.9238795f, -0.3826834f), new Vector2(-0.9238795f, -0.3826834f),
            new Vector2( 0.3826834f,  0.9238795f), new Vector2(-0.3826834f,  0.9238795f),
            new Vector2( 0.3826834f, -0.9238795f), new Vector2(-0.3826834f, -0.9238795f)
        };

        // 12 classic 3D Perlin gradients (edges of a cube)
        private static readonly Vector3[] Gradients3D =
        {
            new Vector3( 1,  1,  0), new Vector3(-1,  1,  0), new Vector3( 1, -1,  0), new Vector3(-1, -1,  0),
            new Vector3( 1,  0,  1), new Vector3(-1,  0,  1), new Vector3( 1,  0, -1), new Vector3(-1,  0, -1),
            new Vector3( 0,  1,  1), new Vector3( 0, -1,  1), new Vector3( 0,  1, -1), new Vector3( 0, -1, -1)
        };

        #region Hashing & Math Helpers

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FastFloor(float x)
        {
            int xi = (int)x;
            return x < xi ? xi - 1 : xi;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int PositiveMod(int value, int modulus)
        {
            int r = value % modulus;
            return r < 0 ? r + modulus : r;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Fade(float t)
        {
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Lerp(float a, float b, float t)
        {
            return a + t * (b - a);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint Hash2D(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 374761393u;
                h += (uint)x * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h += (uint)y * 2246822519u;
                h = (h ^ (h >> 16)) * 3266489917u;
                h ^= h >> 15;
                return h;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint Hash3D(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 374761393u;
                h += (uint)x * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h += (uint)y * 2246822519u;
                h = (h ^ (h >> 15)) * 3266489917u;
                h += (uint)z * 2654435761u;
                h = (h ^ (h >> 16)) * 2246822519u;
                h ^= h >> 13;
                return h;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float HashTo01(uint h)
        {
            return (h & 0x00FFFFFFu) / 16777215f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Grad2D(int ix, int iy, float dx, float dy, int seed)
        {
            Vector2 g = Gradients2D[Hash2D(ix, iy, seed) & 15u];
            return g.x * dx + g.y * dy;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Grad3D(int ix, int iy, int iz, float dx, float dy, float dz, int seed)
        {
            Vector3 g = Gradients3D[Hash3D(ix, iy, iz, seed) % 12u];
            return g.x * dx + g.y * dy + g.z * dz;
        }

        #endregion

        #region Perlin Noise (2D / 3D / Tileable)

        /// <summary>
        /// Deterministic 2D Perlin gradient noise in [-1, 1].
        /// </summary>
        public static float Perlin2D(float x, float y, int seed = 0)
        {
            int x0 = FastFloor(x);
            int y0 = FastFloor(y);
            int x1 = x0 + 1;
            int y1 = y0 + 1;

            float fx = x - x0;
            float fy = y - y0;

            float u = Fade(fx);
            float v = Fade(fy);

            float n00 = Grad2D(x0, y0, fx,      fy,      seed);
            float n10 = Grad2D(x1, y0, fx - 1f, fy,      seed);
            float n01 = Grad2D(x0, y1, fx,      fy - 1f, seed);
            float n11 = Grad2D(x1, y1, fx - 1f, fy - 1f, seed);

            float nx0 = Lerp(n00, n10, u);
            float nx1 = Lerp(n01, n11, u);
            return Mathf.Clamp(Lerp(nx0, nx1, v) * 1.41421356f, -1f, 1f);
        }

        /// <summary>
        /// Deterministic 2D Perlin noise normalized to [0, 1].
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Perlin2D01(float x, float y, int seed = 0)
        {
            return Perlin2D(x, y, seed) * 0.5f + 0.5f;
        }

        /// <summary>
        /// Seamlessly tileable 2D Perlin noise in [-1, 1] over [0, periodX) x [0, periodY).
        /// </summary>
        public static float TileablePerlin2D(float x, float y, int periodX, int periodY, int seed = 0)
        {
            if (periodX <= 0) periodX = 1;
            if (periodY <= 0) periodY = 1;

            int x0 = FastFloor(x);
            int y0 = FastFloor(y);
            float fx = x - x0;
            float fy = y - y0;

            int ix0 = PositiveMod(x0, periodX);
            int ix1 = PositiveMod(x0 + 1, periodX);
            int iy0 = PositiveMod(y0, periodY);
            int iy1 = PositiveMod(y0 + 1, periodY);

            float u = Fade(fx);
            float v = Fade(fy);

            float n00 = Grad2D(ix0, iy0, fx,      fy,      seed);
            float n10 = Grad2D(ix1, iy0, fx - 1f, fy,      seed);
            float n01 = Grad2D(ix0, iy1, fx,      fy - 1f, seed);
            float n11 = Grad2D(ix1, iy1, fx - 1f, fy - 1f, seed);

            float nx0 = Lerp(n00, n10, u);
            float nx1 = Lerp(n01, n11, u);
            return Mathf.Clamp(Lerp(nx0, nx1, v) * 1.41421356f, -1f, 1f);
        }

        /// <summary>
        /// Seamlessly tileable 2D Perlin noise normalized to [0, 1].
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float TileablePerlin2D01(float x, float y, int periodX, int periodY, int seed = 0)
        {
            return TileablePerlin2D(x, y, periodX, periodY, seed) * 0.5f + 0.5f;
        }

        /// <summary>
        /// Deterministic 3D Perlin gradient noise in [-1, 1].
        /// </summary>
        public static float Perlin3D(float x, float y, float z, int seed = 0)
        {
            int x0 = FastFloor(x);
            int y0 = FastFloor(y);
            int z0 = FastFloor(z);
            int x1 = x0 + 1;
            int y1 = y0 + 1;
            int z1 = z0 + 1;

            float fx = x - x0;
            float fy = y - y0;
            float fz = z - z0;

            float u = Fade(fx);
            float v = Fade(fy);
            float w = Fade(fz);

            float n000 = Grad3D(x0, y0, z0, fx,      fy,      fz,      seed);
            float n100 = Grad3D(x1, y0, z0, fx - 1f, fy,      fz,      seed);
            float n010 = Grad3D(x0, y1, z0, fx,      fy - 1f, fz,      seed);
            float n110 = Grad3D(x1, y1, z0, fx - 1f, fy - 1f, fz,      seed);

            float n001 = Grad3D(x0, y0, z1, fx,      fy,      fz - 1f, seed);
            float n101 = Grad3D(x1, y0, z1, fx - 1f, fy,      fz - 1f, seed);
            float n011 = Grad3D(x0, y1, z1, fx,      fy - 1f, fz - 1f, seed);
            float n111 = Grad3D(x1, y1, z1, fx - 1f, fy - 1f, fz - 1f, seed);

            float nx00 = Lerp(n000, n100, u);
            float nx10 = Lerp(n010, n110, u);
            float nx01 = Lerp(n001, n101, u);
            float nx11 = Lerp(n011, n111, u);

            float nxy0 = Lerp(nx00, nx10, v);
            float nxy1 = Lerp(nx01, nx11, v);

            return Mathf.Clamp(Lerp(nxy0, nxy1, w) * 0.9649214f, -1f, 1f);
        }

        /// <summary>
        /// Deterministic 3D Perlin noise normalized to [0, 1].
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Perlin3D01(float x, float y, float z, int seed = 0)
        {
            return Perlin3D(x, y, z, seed) * 0.5f + 0.5f;
        }

        #endregion

        #region FBM (Fractal Brownian Motion)

        /// <summary>
        /// 2D Fractal Brownian Motion normalized to [0, 1].
        /// </summary>
        public static float Fbm2D(float x, float y, int octaves = 4, float lacunarity = 2f, float gain = 0.5f, int seed = 0)
        {
            octaves = Mathf.Clamp(octaves, 1, 12);
            float sum = 0f;
            float amp = 0.5f;
            float freq = 1f;
            float norm = 0f;

            for (int i = 0; i < octaves; i++)
            {
                sum += Perlin2D01(x * freq, y * freq, seed + i * 1013) * amp;
                norm += amp;
                freq *= lacunarity;
                amp *= gain;
            }

            return norm > 0f ? Mathf.Clamp01(sum / norm) : 0.5f;
        }

        /// <summary>
        /// Seamlessly tileable 2D FBM normalized to [0, 1].
        /// Input u, v should be in [0, 1] UV space; basePeriodX/Y define the base tiling frequency.
        /// </summary>
        public static float TileableFbm2D(float u, float v, int basePeriodX, int basePeriodY, int octaves = 4, int lacunarity = 2, float gain = 0.5f, int seed = 0)
        {
            octaves = Mathf.Clamp(octaves, 1, 12);
            lacunarity = Mathf.Max(1, lacunarity);
            int px = Mathf.Max(1, basePeriodX);
            int py = Mathf.Max(1, basePeriodY);

            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;

            for (int i = 0; i < octaves; i++)
            {
                sum += TileablePerlin2D01(u * px, v * py, px, py, seed + i * 1013) * amp;
                norm += amp;
                px *= lacunarity;
                py *= lacunarity;
                amp *= gain;
            }

            return norm > 0f ? Mathf.Clamp01(sum / norm) : 0.5f;
        }

        /// <summary>
        /// 3D Fractal Brownian Motion normalized to [0, 1].
        /// </summary>
        public static float Fbm3D(float x, float y, float z, int octaves = 4, float lacunarity = 2f, float gain = 0.5f, int seed = 0)
        {
            octaves = Mathf.Clamp(octaves, 1, 12);
            float sum = 0f;
            float amp = 0.5f;
            float freq = 1f;
            float norm = 0f;

            for (int i = 0; i < octaves; i++)
            {
                sum += Perlin3D01(x * freq, y * freq, z * freq, seed + i * 1013) * amp;
                norm += amp;
                freq *= lacunarity;
                amp *= gain;
            }

            return norm > 0f ? Mathf.Clamp01(sum / norm) : 0.5f;
        }

        #endregion

        #region Voronoi / Worley Noise

        /// <summary>
        /// 2D Voronoi/Worley cellular noise. Returns F1 distance to nearest feature point.
        /// Also outputs F2 - F1 (distance to cell border) and deterministic cellId in [0, 1].
        /// </summary>
        public static float Voronoi2D(float x, float y, out float f2MinusF1, out float cellId, float jitter = 1f, int seed = 0)
        {
            int ix = FastFloor(x);
            int iy = FastFloor(y);

            float f1 = float.MaxValue;
            float f2 = float.MaxValue;
            uint bestHash = 0u;

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = ix + dx;
                    int cy = iy + dy;

                    uint h1 = Hash2D(cx, cy, seed);
                    uint h2 = Hash2D(cx, cy, seed + 7919);

                    float px = cx + 0.5f + (HashTo01(h1) - 0.5f) * jitter;
                    float py = cy + 0.5f + (HashTo01(h2) - 0.5f) * jitter;

                    float distSq = (px - x) * (px - x) + (py - y) * (py - y);
                    if (distSq < f1)
                    {
                        f2 = f1;
                        f1 = distSq;
                        bestHash = h1;
                    }
                    else if (distSq < f2)
                    {
                        f2 = distSq;
                    }
                }
            }

            float d1 = Mathf.Sqrt(f1);
            float d2 = Mathf.Sqrt(f2);
            f2MinusF1 = d2 - d1;
            cellId = HashTo01(bestHash);
            return d1;
        }

        /// <summary>
        /// Simplified 2D Voronoi returning F1 distance.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Voronoi2D(float x, float y, int seed = 0)
        {
            return Voronoi2D(x, y, out _, out _, 1f, seed);
        }

        /// <summary>
        /// Seamlessly tileable 2D Voronoi/Worley noise over [0, periodX) x [0, periodY).
        /// </summary>
        public static float TileableVoronoi2D(float x, float y, int periodX, int periodY, out float f2MinusF1, out float cellId, float jitter = 1f, int seed = 0)
        {
            periodX = Mathf.Max(1, periodX);
            periodY = Mathf.Max(1, periodY);

            int ix = FastFloor(x);
            int iy = FastFloor(y);

            float f1 = float.MaxValue;
            float f2 = float.MaxValue;
            uint bestHash = 0u;

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = ix + dx;
                    int cy = iy + dy;

                    int wx = PositiveMod(cx, periodX);
                    int wy = PositiveMod(cy, periodY);

                    uint h1 = Hash2D(wx, wy, seed);
                    uint h2 = Hash2D(wx, wy, seed + 7919);

                    float px = cx + 0.5f + (HashTo01(h1) - 0.5f) * jitter;
                    float py = cy + 0.5f + (HashTo01(h2) - 0.5f) * jitter;

                    float distSq = (px - x) * (px - x) + (py - y) * (py - y);
                    if (distSq < f1)
                    {
                        f2 = f1;
                        f1 = distSq;
                        bestHash = h1;
                    }
                    else if (distSq < f2)
                    {
                        f2 = distSq;
                    }
                }
            }

            float d1 = Mathf.Sqrt(f1);
            float d2 = Mathf.Sqrt(f2);
            f2MinusF1 = d2 - d1;
            cellId = HashTo01(bestHash);
            return d1;
        }

        /// <summary>
        /// 3D Voronoi/Worley cellular noise. Returns F1 distance to nearest feature point.
        /// </summary>
        public static float Voronoi3D(float x, float y, float z, out float f2MinusF1, out float cellId, float jitter = 1f, int seed = 0)
        {
            int ix = FastFloor(x);
            int iy = FastFloor(y);
            int iz = FastFloor(z);

            float f1 = float.MaxValue;
            float f2 = float.MaxValue;
            uint bestHash = 0u;

            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int cx = ix + dx;
                        int cy = iy + dy;
                        int cz = iz + dz;

                        uint h1 = Hash3D(cx, cy, cz, seed);
                        uint h2 = Hash3D(cx, cy, cz, seed + 7919);
                        uint h3 = Hash3D(cx, cy, cz, seed + 15731);

                        float px = cx + 0.5f + (HashTo01(h1) - 0.5f) * jitter;
                        float py = cy + 0.5f + (HashTo01(h2) - 0.5f) * jitter;
                        float pz = cz + 0.5f + (HashTo01(h3) - 0.5f) * jitter;

                        float distSq = (px - x) * (px - x) + (py - y) * (py - y) + (pz - z) * (pz - z);
                        if (distSq < f1)
                        {
                            f2 = f1;
                            f1 = distSq;
                            bestHash = h1;
                        }
                        else if (distSq < f2)
                        {
                            f2 = distSq;
                        }
                    }
                }
            }

            float d1 = Mathf.Sqrt(f1);
            float d2 = Mathf.Sqrt(f2);
            f2MinusF1 = d2 - d1;
            cellId = HashTo01(bestHash);
            return d1;
        }

        #endregion

        #region Ridged Multifractal Noise

        /// <summary>
        /// 2D Ridged Multifractal noise normalized to [0, 1].
        /// Ideal for cracks, terrain ridges, rock fractures, and wind-carved snow drifts.
        /// </summary>
        public static float Ridged2D(float x, float y, int octaves = 4, float lacunarity = 2f, float gain = 0.5f, float ridgeOffset = 1f, int seed = 0)
        {
            octaves = Mathf.Clamp(octaves, 1, 12);
            float sum = 0f;
            float amp = 0.5f;
            float freq = 1f;
            float weight = 1f;
            float norm = 0f;

            for (int i = 0; i < octaves; i++)
            {
                float n = Perlin2D(x * freq, y * freq, seed + i * 2027);
                float signal = ridgeOffset - Mathf.Abs(n);
                signal *= signal;
                signal *= weight;
                weight = Mathf.Clamp01(signal * 2f);

                sum += signal * amp;
                norm += amp;
                freq *= lacunarity;
                amp *= gain;
            }

            return norm > 0f ? Mathf.Clamp01(sum / norm) : 0f;
        }

        /// <summary>
        /// Seamlessly tileable 2D Ridged Multifractal noise in [0, 1] for UV space [0, 1].
        /// </summary>
        public static float TileableRidged2D(float u, float v, int basePeriodX, int basePeriodY, int octaves = 4, int lacunarity = 2, float gain = 0.5f, float ridgeOffset = 1f, int seed = 0)
        {
            octaves = Mathf.Clamp(octaves, 1, 12);
            lacunarity = Mathf.Max(1, lacunarity);
            int px = Mathf.Max(1, basePeriodX);
            int py = Mathf.Max(1, basePeriodY);

            float sum = 0f;
            float amp = 0.5f;
            float weight = 1f;
            float norm = 0f;

            for (int i = 0; i < octaves; i++)
            {
                float n = TileablePerlin2D(u * px, v * py, px, py, seed + i * 2027);
                float signal = ridgeOffset - Mathf.Abs(n);
                signal *= signal;
                signal *= weight;
                weight = Mathf.Clamp01(signal * 2f);

                sum += signal * amp;
                norm += amp;
                px *= lacunarity;
                py *= lacunarity;
                amp *= gain;
            }

            return norm > 0f ? Mathf.Clamp01(sum / norm) : 0f;
        }

        /// <summary>
        /// 3D Ridged Multifractal noise normalized to [0, 1].
        /// </summary>
        public static float Ridged3D(float x, float y, float z, int octaves = 4, float lacunarity = 2f, float gain = 0.5f, float ridgeOffset = 1f, int seed = 0)
        {
            octaves = Mathf.Clamp(octaves, 1, 12);
            float sum = 0f;
            float amp = 0.5f;
            float freq = 1f;
            float weight = 1f;
            float norm = 0f;

            for (int i = 0; i < octaves; i++)
            {
                float n = Perlin3D(x * freq, y * freq, z * freq, seed + i * 2027);
                float signal = ridgeOffset - Mathf.Abs(n);
                signal *= signal;
                signal *= weight;
                weight = Mathf.Clamp01(signal * 2f);

                sum += signal * amp;
                norm += amp;
                freq *= lacunarity;
                amp *= gain;
            }

            return norm > 0f ? Mathf.Clamp01(sum / norm) : 0f;
        }

        #endregion

        #region Domain Warping

        /// <summary>
        /// Applies 2D FBM domain warping to coordinates for organic distortion.
        /// </summary>
        public static Vector2 DomainWarp2D(float x, float y, float warpStrength = 0.5f, int octaves = 3, int seed = 0)
        {
            float wx = Fbm2D(x + 5.2f, y + 1.3f, octaves, 2f, 0.5f, seed + 17) * 2f - 1f;
            float wy = Fbm2D(x + 1.7f, y + 9.2f, octaves, 2f, 0.5f, seed + 53) * 2f - 1f;
            return new Vector2(x + wx * warpStrength, y + wy * warpStrength);
        }

        #endregion
    }
}
