(function (global) {
    'use strict';

    const HurricaneWeb = (global.HurricaneWeb = global.HurricaneWeb || {});

    // =========================================================================
    // 1. ProceduralNoise: Deterministic 2D Perlin, Tileable Perlin, FBM, Voronoi
    // =========================================================================
    const ProceduralNoise = (function () {
        const SQRT2_INV = 0.70710678118;
        const GRADS = [
            [1, 0], [-1, 0], [0, 1], [0, -1],
            [SQRT2_INV, SQRT2_INV], [-SQRT2_INV, SQRT2_INV],
            [SQRT2_INV, -SQRT2_INV], [-SQRT2_INV, -SQRT2_INV],
            [0.9238795, 0.3826834], [-0.9238795, 0.3826834],
            [0.9238795, -0.3826834], [-0.9238795, -0.3826834],
            [0.3826834, 0.9238795], [-0.3826834, 0.9238795],
            [0.3826834, -0.9238795], [-0.3826834, -0.9238795]
        ];

        function clamp(v, min, max) {
            return v < min ? min : (v > max ? max : v);
        }

        function clamp01(v) {
            return v < 0 ? 0 : (v > 1 ? 1 : v);
        }

        function smoothstep(edge0, edge1, x) {
            const t = clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3 - 2 * t);
        }

        function lerp(a, b, t) {
            return a + (b - a) * t;
        }

        function fade(t) {
            return t * t * t * (t * (t * 6 - 15) + 10);
        }

        function posMod(v, m) {
            const r = v % m;
            return r < 0 ? r + m : r;
        }

        function hash2D(x, y, seed) {
            let h = Math.imul(seed | 0, 374761393);
            h = (h + Math.imul(x | 0, 668265263)) | 0;
            h = Math.imul(h ^ (h >>> 13), 1274126177);
            h = (h + Math.imul(y | 0, 2246822519)) | 0;
            h = Math.imul(h ^ (h >>> 16), 3266489917);
            h = (h ^ (h >>> 15)) >>> 0;
            return h;
        }

        function hashTo01(h) {
            return (h & 0x00ffffff) / 16777215;
        }

        function grad2D(ix, iy, dx, dy, seed) {
            const g = GRADS[hash2D(ix, iy, seed) & 15];
            return g[0] * dx + g[1] * dy;
        }

        function perlin2D(x, y, seed = 0) {
            const x0 = Math.floor(x);
            const y0 = Math.floor(y);
            const fx = x - x0;
            const fy = y - y0;
            const u = fade(fx);
            const v = fade(fy);

            const n00 = grad2D(x0, y0, fx, fy, seed);
            const n10 = grad2D(x0 + 1, y0, fx - 1, fy, seed);
            const n01 = grad2D(x0, y0 + 1, fx, fy - 1, seed);
            const n11 = grad2D(x0 + 1, y0 + 1, fx - 1, fy - 1, seed);

            return clamp(lerp(lerp(n00, n10, u), lerp(n01, n11, u), v) * 1.41421356, -1, 1);
        }

        function perlin2D01(x, y, seed = 0) {
            return perlin2D(x, y, seed) * 0.5 + 0.5;
        }

        function tileablePerlin2D(x, y, periodX, periodY, seed = 0) {
            periodX = Math.max(1, periodX | 0);
            periodY = Math.max(1, periodY | 0);
            const x0 = Math.floor(x);
            const y0 = Math.floor(y);
            const fx = x - x0;
            const fy = y - y0;

            const ix0 = posMod(x0, periodX);
            const ix1 = posMod(x0 + 1, periodX);
            const iy0 = posMod(y0, periodY);
            const iy1 = posMod(y0 + 1, periodY);

            const u = fade(fx);
            const v = fade(fy);

            const n00 = grad2D(ix0, iy0, fx, fy, seed);
            const n10 = grad2D(ix1, iy0, fx - 1, fy, seed);
            const n01 = grad2D(ix0, iy1, fx, fy - 1, seed);
            const n11 = grad2D(ix1, iy1, fx - 1, fy - 1, seed);

            return clamp(lerp(lerp(n00, n10, u), lerp(n01, n11, u), v) * 1.41421356, -1, 1);
        }

        function tileablePerlin2D01(x, y, periodX, periodY, seed = 0) {
            return tileablePerlin2D(x, y, periodX, periodY, seed) * 0.5 + 0.5;
        }

        function fbm2D(x, y, octaves = 4, lacunarity = 2, gain = 0.5, seed = 0) {
            let sum = 0;
            let amp = 0.5;
            let freq = 1;
            let norm = 0;
            for (let i = 0; i < octaves; i++) {
                sum += perlin2D01(x * freq, y * freq, seed + i * 1013) * amp;
                norm += amp;
                freq *= lacunarity;
                amp *= gain;
            }
            return norm > 0 ? clamp01(sum / norm) : 0.5;
        }

        function tileableFbm2D(u, v, basePeriodX, basePeriodY, octaves = 4, lacunarity = 2, gain = 0.5, seed = 0) {
            let px = Math.max(1, basePeriodX | 0);
            let py = Math.max(1, basePeriodY | 0);
            const lac = Math.max(1, Math.round(lacunarity));
            let sum = 0;
            let amp = 0.5;
            let norm = 0;
            for (let i = 0; i < octaves; i++) {
                sum += tileablePerlin2D01(u * px, v * py, px, py, seed + i * 1013) * amp;
                norm += amp;
                px *= lac;
                py *= lac;
                amp *= gain;
            }
            return norm > 0 ? clamp01(sum / norm) : 0.5;
        }

        function voronoi2D(x, y, jitter = 1, seed = 0) {
            const ix = Math.floor(x);
            const iy = Math.floor(y);
            let f1 = 1e9;
            let f2 = 1e9;
            let bestHash = 0;

            for (let dy = -1; dy <= 1; dy++) {
                for (let dx = -1; dx <= 1; dx++) {
                    const cx = ix + dx;
                    const cy = iy + dy;
                    const h1 = hash2D(cx, cy, seed);
                    const h2 = hash2D(cx, cy, seed + 7919);
                    const px = cx + 0.5 + (hashTo01(h1) - 0.5) * jitter;
                    const py = cy + 0.5 + (hashTo01(h2) - 0.5) * jitter;
                    const d2 = (px - x) * (px - x) + (py - y) * (py - y);
                    if (d2 < f1) {
                        f2 = f1;
                        f1 = d2;
                        bestHash = h1;
                    } else if (d2 < f2) {
                        f2 = d2;
                    }
                }
            }
            const d1 = Math.sqrt(f1);
            const d2 = Math.sqrt(f2);
            return { f1: d1, f2MinusF1: d2 - d1, cellId: hashTo01(bestHash) };
        }

        function tileableVoronoi2D(x, y, periodX, periodY, jitter = 1, seed = 0) {
            periodX = Math.max(1, periodX | 0);
            periodY = Math.max(1, periodY | 0);
            const ix = Math.floor(x);
            const iy = Math.floor(y);
            let f1 = 1e9;
            let f2 = 1e9;
            let bestHash = 0;

            for (let dy = -1; dy <= 1; dy++) {
                for (let dx = -1; dx <= 1; dx++) {
                    const cx = ix + dx;
                    const cy = iy + dy;
                    const wx = posMod(cx, periodX);
                    const wy = posMod(cy, periodY);
                    const h1 = hash2D(wx, wy, seed);
                    const h2 = hash2D(wx, wy, seed + 7919);
                    const px = cx + 0.5 + (hashTo01(h1) - 0.5) * jitter;
                    const py = cy + 0.5 + (hashTo01(h2) - 0.5) * jitter;
                    const d2 = (px - x) * (px - x) + (py - y) * (py - y);
                    if (d2 < f1) {
                        f2 = f1;
                        f1 = d2;
                        bestHash = h1;
                    } else if (d2 < f2) {
                        f2 = d2;
                    }
                }
            }
            const d1 = Math.sqrt(f1);
            const d2 = Math.sqrt(f2);
            return { f1: d1, f2MinusF1: d2 - d1, cellId: hashTo01(bestHash) };
        }

        function tileableRidged2D(u, v, basePeriodX, basePeriodY, octaves = 4, lacunarity = 2, gain = 0.5, seed = 0) {
            let px = Math.max(1, basePeriodX | 0);
            let py = Math.max(1, basePeriodY | 0);
            const lac = Math.max(1, Math.round(lacunarity));
            let sum = 0;
            let amp = 0.5;
            let weight = 1;
            let norm = 0;

            for (let i = 0; i < octaves; i++) {
                const n = tileablePerlin2D(u * px, v * py, px, py, seed + i * 2027);
                let signal = 1.0 - Math.abs(n);
                signal = signal * signal * weight;
                weight = clamp01(signal * 2.0);
                sum += signal * amp;
                norm += amp;
                px *= lac;
                py *= lac;
                amp *= gain;
            }
            return norm > 0 ? clamp01(sum / norm) : 0;
        }

        return {
            clamp,
            clamp01,
            smoothstep,
            lerp,
            perlin2D,
            perlin2D01,
            tileablePerlin2D,
            tileablePerlin2D01,
            fbm2D,
            tileableFbm2D,
            voronoi2D,
            tileableVoronoi2D,
            tileableRidged2D
        };
    })();

    // =========================================================================
    // 2. ProceduralPBR: CanvasTexture PBR Maps + MeshStandardMaterial + Weather
    // =========================================================================
    const ProceduralPBR = (function () {
        const TYPES = ['asphalt', 'concrete', 'brick', 'dirt', 'grass', 'metal', 'snow'];
        const _registry = new Map();

        function makeCanvasTexture(res, drawFn, isSRGB) {
            const THREE = global.THREE;
            const canvas = document.createElement('canvas');
            canvas.width = res;
            canvas.height = res;
            const ctx = canvas.getContext('2d');
            const img = ctx.createImageData(res, res);
            drawFn(img.data, res);
            ctx.putImageData(img, 0, 0);

            const tex = new THREE.CanvasTexture(canvas);
            tex.wrapS = THREE.RepeatWrapping;
            tex.wrapT = THREE.RepeatWrapping;
            tex.anisotropy = 4;
            if (isSRGB && THREE.sRGBEncoding !== undefined) {
                tex.encoding = THREE.sRGBEncoding;
            }
            tex.needsUpdate = true;
            return tex;
        }

        function buildNormalTexture(heightMap, res, strength) {
            return makeCanvasTexture(res, function (data) {
                for (let y = 0; y < res; y++) {
                    const ym = (y - 1 + res) % res;
                    const yp = (y + 1) % res;
                    for (let x = 0; x < res; x++) {
                        const xm = (x - 1 + res) % res;
                        const xp = (x + 1) % res;

                        const tl = heightMap[yp * res + xm];
                        const t = heightMap[yp * res + x];
                        const tr = heightMap[yp * res + xp];
                        const l = heightMap[y * res + xm];
                        const r = heightMap[y * res + xp];
                        const bl = heightMap[ym * res + xm];
                        const b = heightMap[ym * res + x];
                        const br = heightMap[ym * res + xp];

                        const dX = (tr + 2 * r + br) - (tl + 2 * l + bl);
                        const dY = (tl + 2 * t + tr) - (bl + 2 * b + br);

                        let nx = -dX * strength;
                        let ny = -dY * strength;
                        let nz = 1.0;
                        const len = Math.sqrt(nx * nx + ny * ny + nz * nz) || 1;
                        nx /= len;
                        ny /= len;
                        nz /= len;

                        const o = (y * res + x) * 4;
                        data[o] = Math.round((nx * 0.5 + 0.5) * 255);
                        data[o + 1] = Math.round((ny * 0.5 + 0.5) * 255);
                        data[o + 2] = Math.round((nz * 0.5 + 0.5) * 255);
                        data[o + 3] = 255;
                    }
                }
            }, false);
        }

        function buildAOTexture(heightMap, res, strength) {
            const dx = [-1, 1, 0, 0, -2, 2, 0, 0];
            const dy = [0, 0, -1, 1, 0, 0, -2, 2];
            return makeCanvasTexture(res, function (data) {
                for (let y = 0; y < res; y++) {
                    for (let x = 0; x < res; x++) {
                        const center = heightMap[y * res + x];
                        let occ = 0;
                        for (let k = 0; k < 8; k++) {
                            const sx = (x + dx[k] + res) % res;
                            const sy = (y + dy[k] + res) % res;
                            const diff = heightMap[sy * res + sx] - center;
                            if (diff > 0) occ += diff;
                        }
                        const ao = Math.round(ProceduralNoise.clamp01(1 - occ * 0.55 * strength) * 255);
                        const o = (y * res + x) * 4;
                        data[o] = ao;
                        data[o + 1] = ao;
                        data[o + 2] = ao;
                        data[o + 3] = 255;
                    }
                }
            }, false);
        }

        function buildGrayTexture(values, res) {
            return makeCanvasTexture(res, function (data) {
                for (let i = 0; i < res * res; i++) {
                    const v = Math.round(ProceduralNoise.clamp01(values[i]) * 255);
                    const o = i * 4;
                    data[o] = v;
                    data[o + 1] = v;
                    data[o + 2] = v;
                    data[o + 3] = 255;
                }
            }, false);
        }

        function generateSurfaceData(type, res, seed) {
            const count = res * res;
            const albedo = new Uint8ClampedArray(count * 4);
            const height = new Float32Array(count);
            const roughness = new Float32Array(count);
            let normalStrength = 2.6;
            let baseRoughness = 0.72;
            let baseMetalness = 0.0;

            for (let y = 0; y < res; y++) {
                const v = y / res;
                for (let x = 0; x < res; x++) {
                    const u = x / res;
                    const idx = y * res + x;
                    const o = idx * 4;
                    let r = 128, g = 128, b = 128, h = 0.5, rough = 0.75;

                    if (type === 'asphalt') {
                        const coarse = ProceduralNoise.tileableFbm2D(u, v, 4, 4, 4, 2, 0.5, seed);
                        const fine = ProceduralNoise.tileablePerlin2D01(u * 40, v * 40, 40, 40, seed + 101);
                        const vor = ProceduralNoise.tileableVoronoi2D(u * 24, v * 24, 24, 24, 0.9, seed + 303);
                        const crack = ProceduralNoise.tileableRidged2D(u, v, 3, 3, 4, 2, 0.5, seed + 505);
                        const crackMask = ProceduralNoise.smoothstep(0.76, 0.90, crack);
                        const pebble = ProceduralNoise.clamp01(1 - vor.f1 * 1.3) * 0.4 + fine * 0.6;
                        const mixVal = coarse * 0.5 + pebble * 0.45;
                        const tone = (1 - crackMask * 0.35) * ProceduralNoise.lerp(0.92, 1.08, vor.cellId);
                        r = ProceduralNoise.lerp(28, 62, mixVal) * tone;
                        g = ProceduralNoise.lerp(29, 64, mixVal) * tone;
                        b = ProceduralNoise.lerp(32, 68, mixVal) * tone;
                        h = ProceduralNoise.clamp01(coarse * 0.35 + pebble * 0.55 - crackMask * 0.45);
                        rough = ProceduralNoise.lerp(0.64, 0.88, 1 - coarse) + crackMask * 0.1;
                        normalStrength = 3.0;
                        baseRoughness = 0.78;
                    } else if (type === 'concrete') {
                        const fbm = ProceduralNoise.tileableFbm2D(u, v, 4, 4, 4, 2, 0.5, seed);
                        const pores = ProceduralNoise.tileablePerlin2D01(u * 32, v * 32, 32, 32, seed + 77);
                        const gx = Math.abs(((u * 2) % 1) - 0.5) * 2;
                        const gy = Math.abs(((v * 2) % 1) - 0.5) * 2;
                        const seam = Math.max(
                            ProceduralNoise.smoothstep(0.96, 0.995, gx),
                            ProceduralNoise.smoothstep(0.96, 0.995, gy)
                        );
                        const t = fbm * 0.75 + pores * 0.25;
                        const seamMul = 1 - seam * 0.38;
                        r = ProceduralNoise.lerp(100, 144, t) * seamMul;
                        g = ProceduralNoise.lerp(101, 144, t) * seamMul;
                        b = ProceduralNoise.lerp(98, 139, t) * seamMul;
                        h = ProceduralNoise.clamp01(0.55 + (fbm - 0.5) * 0.35 + (pores - 0.5) * 0.18 - seam * 0.45);
                        rough = ProceduralNoise.lerp(0.66, 0.84, 1 - fbm) + seam * 0.1;
                        normalStrength = 2.4;
                        baseRoughness = 0.74;
                    } else if (type === 'brick') {
                        const rows = 8;
                        const cols = 4;
                        const mortarW = 0.07;
                        const rowCoord = v * rows;
                        const rowIdx = Math.floor(rowCoord) % rows;
                        const rowFrac = rowCoord - Math.floor(rowCoord);
                        const stagger = (rowIdx % 2 === 1) ? 0.5 : 0;
                        const colCoord = u * cols + stagger;
                        const colIdx = Math.floor(colCoord) % cols;
                        const colFrac = colCoord - Math.floor(colCoord);
                        const edgeU = Math.min(colFrac, 1 - colFrac);
                        const edgeV = Math.min(rowFrac, 1 - rowFrac);
                        const mU = 1 - ProceduralNoise.smoothstep(mortarW * 0.5, mortarW, edgeU);
                        const mV = 1 - ProceduralNoise.smoothstep(mortarW, mortarW * 1.8, edgeV);
                        const mortar = Math.max(mU, mV);
                        const brickVar = ProceduralNoise.perlin2D01(colIdx * 3.17 + rowIdx * 7.31, rowIdx * 5.13, seed);
                        const surf = ProceduralNoise.tileableFbm2D(u, v, 8, 8, 4, 2, 0.5, seed + 211);
                        const grit = ProceduralNoise.lerp(0.84, 1.14, surf);
                        const br = ProceduralNoise.lerp(105, 154, brickVar) * grit;
                        const bg = ProceduralNoise.lerp(42, 62, brickVar) * grit;
                        const bb = ProceduralNoise.lerp(32, 44, brickVar) * grit;
                        const mCol = 152 * ProceduralNoise.lerp(0.88, 1.05, surf);
                        r = ProceduralNoise.lerp(br, mCol, mortar);
                        g = ProceduralNoise.lerp(bg, mCol * 0.96, mortar);
                        b = ProceduralNoise.lerp(bb, mCol * 0.90, mortar);
                        h = ProceduralNoise.clamp01(ProceduralNoise.lerp(0.65 + (surf - 0.5) * 0.25, 0.15 + surf * 0.12, mortar));
                        rough = ProceduralNoise.lerp(0.74, 0.90, mortar);
                        normalStrength = 4.2;
                        baseRoughness = 0.80;
                    } else if (type === 'dirt') {
                        const fbm = ProceduralNoise.tileableFbm2D(u, v, 4, 4, 4, 2, 0.55, seed);
                        const ridged = ProceduralNoise.tileableRidged2D(u, v, 3, 3, 4, 2, 0.5, seed + 401);
                        const vor = ProceduralNoise.tileableVoronoi2D(u * 14, v * 14, 14, 14, 0.95, seed + 601);
                        const pebble = ProceduralNoise.smoothstep(0.32, 0.12, vor.f1) * (vor.cellId > 0.55 ? 1 : 0);
                        const t = fbm * 0.8 + ridged * 0.2;
                        r = ProceduralNoise.lerp(ProceduralNoise.lerp(72, 118, t), 124, pebble);
                        g = ProceduralNoise.lerp(ProceduralNoise.lerp(52, 90, t), 115, pebble);
                        b = ProceduralNoise.lerp(ProceduralNoise.lerp(34, 62, t), 102, pebble);
                        h = ProceduralNoise.clamp01(fbm * 0.55 + ridged * 0.25 + pebble * 0.25);
                        rough = ProceduralNoise.lerp(0.88, 0.70, pebble);
                        normalStrength = 3.2;
                        baseRoughness = 0.86;
                    } else if (type === 'grass') {
                        const patch = ProceduralNoise.tileableFbm2D(u, v, 3, 3, 4, 2, 0.5, seed);
                        const blades = ProceduralNoise.tileableFbm2D(u, v, 20, 8, 3, 2, 0.55, seed + 809);
                        const dry = ProceduralNoise.smoothstep(0.62, 0.88, patch) * 0.55;
                        r = ProceduralNoise.lerp(ProceduralNoise.lerp(32, 64, blades), 112, dry);
                        g = ProceduralNoise.lerp(ProceduralNoise.lerp(74, 126, blades), 120, dry);
                        b = ProceduralNoise.lerp(ProceduralNoise.lerp(22, 38, blades), 48, dry);
                        h = ProceduralNoise.clamp01(patch * 0.4 + blades * 0.6);
                        rough = ProceduralNoise.lerp(0.86, 0.74, blades);
                        normalStrength = 2.8;
                        baseRoughness = 0.82;
                    } else if (type === 'metal') {
                        const brushed = ProceduralNoise.tileableFbm2D(u, v, 2, 28, 3, 2, 0.5, seed);
                        const micro = ProceduralNoise.tileableFbm2D(u, v, 6, 6, 3, 2, 0.5, seed + 911);
                        const t = brushed * 0.7 + micro * 0.3;
                        r = ProceduralNoise.lerp(132, 184, t);
                        g = ProceduralNoise.lerp(138, 190, t);
                        b = ProceduralNoise.lerp(148, 200, t);
                        h = ProceduralNoise.clamp01(0.5 + (brushed - 0.5) * 0.3 + (micro - 0.5) * 0.2);
                        rough = ProceduralNoise.lerp(0.16, 0.34, 1 - t);
                        normalStrength = 1.5;
                        baseRoughness = 0.26;
                        baseMetalness = 0.88;
                    } else if (type === 'snow') {
                        const drift = ProceduralNoise.tileableFbm2D(u, v, 3, 3, 4, 2, 0.5, seed);
                        const ridged = ProceduralNoise.tileableRidged2D(u, v, 2, 4, 3, 2, 0.5, seed + 331);
                        const sparkle = ProceduralNoise.tileablePerlin2D01(u * 40, v * 40, 40, 40, seed + 773);
                        h = ProceduralNoise.clamp01(drift * 0.55 + ridged * 0.45);
                        const shade = h * 0.8 + 0.2;
                        r = ProceduralNoise.lerp(200, 245, shade);
                        g = ProceduralNoise.lerp(216, 249, shade);
                        b = ProceduralNoise.lerp(240, 255, shade);
                        rough = sparkle > 0.82 ? 0.18 : ProceduralNoise.lerp(0.52, 0.70, 1 - h);
                        normalStrength = 1.9;
                        baseRoughness = 0.58;
                    }

                    albedo[o] = ProceduralNoise.clamp(Math.round(r), 0, 255);
                    albedo[o + 1] = ProceduralNoise.clamp(Math.round(g), 0, 255);
                    albedo[o + 2] = ProceduralNoise.clamp(Math.round(b), 0, 255);
                    albedo[o + 3] = 255;
                    height[idx] = h;
                    roughness[idx] = ProceduralNoise.clamp01(rough);
                }
            }

            return { albedo, height, roughness, normalStrength, baseRoughness, baseMetalness };
        }

        function createMaterialSet(type, options = {}) {
            const THREE = global.THREE;
            const res = options.resolution || 128;
            const seed = (options.seed || 1337) + TYPES.indexOf(type) * 997;
            const repeat = options.repeat || 1;
            const surf = generateSurfaceData(type, res, seed);

            const map = makeCanvasTexture(res, function (data) {
                data.set(surf.albedo);
            }, true);
            const normalMap = buildNormalTexture(surf.height, res, surf.normalStrength);
            const roughnessMap = buildGrayTexture(surf.roughness, res);
            const aoMap = buildAOTexture(surf.height, res, 1.0);

            if (repeat !== 1) {
                [map, normalMap, roughnessMap, aoMap].forEach(function (tex) {
                    tex.repeat.set(repeat, repeat);
                });
            }

            const material = new THREE.MeshStandardMaterial({
                map: map,
                normalMap: normalMap,
                normalScale: new THREE.Vector2(1, 1),
                roughnessMap: roughnessMap,
                roughness: surf.baseRoughness,
                metalness: surf.baseMetalness,
                aoMap: aoMap,
                aoMapIntensity: 0.75,
                color: new THREE.Color(0xffffff)
            });

            const entry = {
                type,
                material,
                map,
                normalMap,
                roughnessMap,
                aoMap,
                baseColor: new THREE.Color(0xffffff),
                baseRoughness: surf.baseRoughness,
                baseMetalness: surf.baseMetalness
            };
            _registry.set(type, entry);
            return entry;
        }

        function applyWeatherToMaterials(wetness = 0, snow = 0) {
            const THREE = global.THREE;
            const w = ProceduralNoise.clamp01(wetness);
            const s = ProceduralNoise.clamp01(snow);
            const snowTint = new THREE.Color(0xdbe8f8);
            const tmp = new THREE.Color();

            _registry.forEach(function (entry, type) {
                const mat = entry.material;
                if (!mat) return;
                tmp.copy(entry.baseColor);
                let rough = entry.baseRoughness;

                if (type === 'asphalt') {
                    tmp.multiplyScalar(ProceduralNoise.lerp(1.0, 0.50, w));
                    rough = ProceduralNoise.lerp(entry.baseRoughness, 0.14, w);
                    tmp.lerp(snowTint, s * 0.55);
                    rough = ProceduralNoise.lerp(rough, 0.58, s * 0.45);
                } else if (type === 'concrete') {
                    tmp.multiplyScalar(ProceduralNoise.lerp(1.0, 0.64, w));
                    rough = ProceduralNoise.lerp(entry.baseRoughness, 0.24, w);
                    tmp.lerp(snowTint, s * 0.62);
                } else if (type === 'brick') {
                    tmp.multiplyScalar(ProceduralNoise.lerp(1.0, 0.72, w));
                    rough = ProceduralNoise.lerp(entry.baseRoughness, 0.38, w);
                    tmp.lerp(snowTint, s * 0.30);
                } else if (type === 'dirt') {
                    tmp.multiplyScalar(ProceduralNoise.lerp(1.0, 0.54, w));
                    rough = ProceduralNoise.lerp(entry.baseRoughness, 0.34, w);
                    tmp.lerp(snowTint, s * 0.80);
                } else if (type === 'grass') {
                    tmp.multiplyScalar(ProceduralNoise.lerp(1.0, 0.82, w));
                    rough = ProceduralNoise.lerp(entry.baseRoughness, 0.48, w);
                    tmp.lerp(snowTint, s * 0.88);
                } else if (type === 'metal') {
                    rough = ProceduralNoise.lerp(entry.baseRoughness, 0.10, w * 0.7);
                    tmp.lerp(snowTint, s * 0.22);
                } else if (type === 'snow') {
                    tmp.multiplyScalar(ProceduralNoise.lerp(1.0, 0.86, w * 0.35));
                    rough = ProceduralNoise.lerp(entry.baseRoughness, 0.45, w * 0.4);
                }

                mat.color.copy(tmp);
                mat.roughness = rough;
            });
        }

        function generateAll(options = {}) {
            const materials = {};
            const textures = {};
            TYPES.forEach(function (type) {
                const entry = createMaterialSet(type, options);
                materials[type] = entry.material;
                textures[type] = {
                    map: entry.map,
                    normalMap: entry.normalMap,
                    roughnessMap: entry.roughnessMap,
                    aoMap: entry.aoMap
                };
            });
            return {
                materials,
                textures,
                applyWeatherToMaterials
            };
        }

        function setEnvironmentIntensity(intensity = 1.0) {
            _registry.forEach(function (entry) {
                if (entry.material) {
                    entry.material.envMapIntensity = intensity;
                    entry.material.needsUpdate = true;
                }
            });
        }

        return {
            TYPES,
            createMaterialSet,
            generateAll,
            applyWeatherToMaterials,
            setEnvironmentIntensity
        };
    })();

    // =========================================================================
    // 3. ProceduralHDRISky: Three.js ShaderMaterial Sky Dome + Season Presets
    // =========================================================================
    const ProceduralHDRISky = (function () {
        const VERTEX_SHADER = `
            varying vec3 vWorldDir;
            void main() {
                vWorldDir = position;
                gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
            }
        `;

        const FRAGMENT_SHADER = `
            uniform float uTime;
            uniform vec3 uSunDir;
            uniform vec3 uSunColor;
            uniform float uSunSize;
            uniform float uSunIntensity;
            uniform float uCoronaIntensity;

            uniform vec3 uZenithColor;
            uniform vec3 uHorizonColor;
            uniform vec3 uGroundColor;
            uniform float uRayleighStrength;
            uniform float uMieStrength;
            uniform float uMieAnisotropy;
            uniform float uAtmosphereThickness;
            uniform float uExposure;

            uniform float uCloudCoverage;
            uniform float uCloudDensity;
            uniform float uCloudSoftness;
            uniform float uCloudScale;
            uniform float uCloudSpeed;
            uniform vec3 uCloudColor;
            uniform vec3 uCloudShadowColor;

            uniform float uOvercast;
            uniform float uLightningFlash;

            varying vec3 vWorldDir;

            float hash21(vec2 p) {
                p = fract(p * vec2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return fract(p.x * p.y);
            }

            float valueNoise(vec2 p) {
                vec2 i = floor(p);
                vec2 f = fract(p);
                vec2 u = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + vec2(1.0, 0.0));
                float c = hash21(i + vec2(0.0, 1.0));
                float d = hash21(i + vec2(1.0, 1.0));
                return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
            }

            float cloudFbm(vec2 p) {
                float sum = 0.0;
                float amp = 0.5;
                mat2 rot = mat2(0.80, -0.60, 0.60, 0.80);
                for (int i = 0; i < 4; i++) {
                    sum += amp * valueNoise(p);
                    p = rot * p * 2.03 + vec2(17.1, 31.7);
                    amp *= 0.5;
                }
                return sum;
            }

            void main() {
                vec3 dir = normalize(vWorldDir);
                vec3 sunDir = normalize(uSunDir);
                float y = dir.y;
                float upMask = clamp(y, 0.0, 1.0);
                float horizonFactor = pow(1.0 - upMask, 2.2 / max(uAtmosphereThickness, 0.1));

                vec3 skyColor = mix(uZenithColor, uHorizonColor, horizonFactor) * uRayleighStrength;

                float cosTheta = dot(dir, sunDir);
                float g = clamp(uMieAnisotropy, 0.05, 0.98);
                float g2 = g * g;
                float miePhase = (1.0 - g2) / (4.0 * 3.14159265 * pow(max(0.0005, 1.0 + g2 - 2.0 * g * cosTheta), 1.5));
                float horizonDamp = smoothstep(-0.15, 0.25, y);
                vec3 mieScatter = uSunColor * (miePhase * uMieStrength * 0.18 * horizonDamp);

                float sunAngle = acos(clamp(cosTheta, -1.0, 1.0));
                float sunDisc = 1.0 - smoothstep(uSunSize * 0.65, uSunSize, sunAngle);
                float sunCorona = exp(-sunAngle / max(uSunSize * 4.5, 0.01)) * uCoronaIntensity;
                float sunVis = (1.0 - uOvercast * 0.85) * smoothstep(-0.04, 0.06, sunDir.y) * smoothstep(-0.05, 0.08, y);
                vec3 sunContrib = uSunColor * (sunDisc * uSunIntensity + sunCorona) * sunVis;

                vec3 finalSky = skyColor + mieScatter + sunContrib;

                if (y > 0.001 && uCloudDensity > 0.001 && uCloudCoverage > 0.001) {
                    vec2 uv = dir.xz / (y + 0.14) * uCloudScale;
                    uv += vec2(uTime * uCloudSpeed, uTime * uCloudSpeed * 0.42);
                    float baseN = cloudFbm(uv);
                    float detailN = valueNoise(uv * 3.7 - vec2(uTime * uCloudSpeed * 1.4, 0.0));
                    float sampleN = baseN * 0.82 + detailN * 0.18;

                    float threshold = 1.0 - uCloudCoverage;
                    float alpha = smoothstep(threshold - uCloudSoftness, threshold + uCloudSoftness, sampleN);
                    alpha *= clamp(uCloudDensity, 0.0, 1.0) * smoothstep(0.0, 0.16, y);

                    float lightSample = clamp((sampleN - threshold) / max(uCloudSoftness, 0.01), 0.0, 1.0);
                    float silver = pow(clamp(cosTheta, 0.0, 1.0), 6.0) * (1.0 - uOvercast * 0.8) * 0.65;
                    vec3 cloudCol = mix(uCloudShadowColor, uCloudColor, clamp(lightSample * 0.75 + 0.25, 0.0, 1.0));
                    cloudCol += uSunColor * silver;
                    cloudCol += vec3(0.75, 0.85, 1.0) * (uLightningFlash * (0.4 + 0.6 * lightSample));

                    finalSky = mix(finalSky, cloudCol, clamp(alpha, 0.0, 1.0));
                }

                if (y < 0.0) {
                    float groundT = clamp(-y * 4.5, 0.0, 1.0);
                    finalSky = mix(uHorizonColor * uRayleighStrength, uGroundColor, groundT);
                }

                finalSky += vec3(0.65, 0.78, 1.0) * (uLightningFlash * 0.28);
                finalSky *= uExposure;

                gl_FragColor = vec4(finalSky, 1.0);
            }
        `;

        const SEASON_PRESETS = {
            summer: {
                sunDir: [0.35, 0.72, 0.58],
                sunColor: 0xfff0d1,
                sunLightColor: 0xfff1d6,
                sunLightIntensity: 1.55,
                sunSize: 0.028,
                sunIntensity: 5.0,
                coronaIntensity: 1.35,
                zenithColor: 0x1c5cc7,
                horizonColor: 0x9ecbf2,
                groundColor: 0x2e2b26,
                rayleighStrength: 1.05,
                mieStrength: 0.70,
                mieAnisotropy: 0.78,
                atmosphereThickness: 1.1,
                exposure: 1.15,
                cloudCoverage: 0.34,
                cloudDensity: 0.82,
                cloudSoftness: 0.22,
                cloudScale: 2.2,
                cloudSpeed: 0.03,
                cloudColor: 0xfffaf2,
                cloudShadowColor: 0x7a8fad,
                overcast: 0.0
            },
            winter: {
                sunDir: [0.42, 0.45, 0.78],
                sunColor: 0xebf2ff,
                sunLightColor: 0xdbe9ff,
                sunLightIntensity: 1.15,
                sunSize: 0.034,
                sunIntensity: 3.4,
                coronaIntensity: 1.10,
                zenithColor: 0x3d6194,
                horizonColor: 0xbfd1e6,
                groundColor: 0x8c99ad,
                rayleighStrength: 0.92,
                mieStrength: 0.85,
                mieAnisotropy: 0.72,
                atmosphereThickness: 1.45,
                exposure: 1.05,
                cloudCoverage: 0.56,
                cloudDensity: 0.90,
                cloudSoftness: 0.28,
                cloudScale: 2.6,
                cloudSpeed: 0.025,
                cloudColor: 0xf0f5fc,
                cloudShadowColor: 0x8594a8,
                overcast: 0.28
            },
            monsoon: {
                sunDir: [0.22, 0.52, 0.82],
                sunColor: 0xb8c7db,
                sunLightColor: 0x9ab0cc,
                sunLightIntensity: 0.75,
                sunSize: 0.045,
                sunIntensity: 1.4,
                coronaIntensity: 0.65,
                zenithColor: 0x1c263b,
                horizonColor: 0x526173,
                groundColor: 0x1a1f24,
                rayleighStrength: 0.78,
                mieStrength: 0.45,
                mieAnisotropy: 0.62,
                atmosphereThickness: 1.85,
                exposure: 0.95,
                cloudCoverage: 0.88,
                cloudDensity: 1.0,
                cloudSoftness: 0.18,
                cloudScale: 3.1,
                cloudSpeed: 0.095,
                cloudColor: 0x808c9e,
                cloudShadowColor: 0x293342,
                overcast: 0.82
            }
        };

        function create(scene, sunLight) {
            const THREE = global.THREE;
            const p = SEASON_PRESETS.summer;
            const uniforms = {
                uTime: { value: 0 },
                uSunDir: { value: new THREE.Vector3(p.sunDir[0], p.sunDir[1], p.sunDir[2]).normalize() },
                uSunColor: { value: new THREE.Color(p.sunColor) },
                uSunSize: { value: p.sunSize },
                uSunIntensity: { value: p.sunIntensity },
                uCoronaIntensity: { value: p.coronaIntensity },
                uZenithColor: { value: new THREE.Color(p.zenithColor) },
                uHorizonColor: { value: new THREE.Color(p.horizonColor) },
                uGroundColor: { value: new THREE.Color(p.groundColor) },
                uRayleighStrength: { value: p.rayleighStrength },
                uMieStrength: { value: p.mieStrength },
                uMieAnisotropy: { value: p.mieAnisotropy },
                uAtmosphereThickness: { value: p.atmosphereThickness },
                uExposure: { value: p.exposure },
                uCloudCoverage: { value: p.cloudCoverage },
                uCloudDensity: { value: p.cloudDensity },
                uCloudSoftness: { value: p.cloudSoftness },
                uCloudScale: { value: p.cloudScale },
                uCloudSpeed: { value: p.cloudSpeed },
                uCloudColor: { value: new THREE.Color(p.cloudColor) },
                uCloudShadowColor: { value: new THREE.Color(p.cloudShadowColor) },
                uOvercast: { value: p.overcast },
                uLightningFlash: { value: 0 }
            };

            const material = new THREE.ShaderMaterial({
                vertexShader: VERTEX_SHADER,
                fragmentShader: FRAGMENT_SHADER,
                uniforms: uniforms,
                side: THREE.BackSide,
                depthWrite: false
            });

            const geometry = new THREE.SphereGeometry(420, 32, 20);
            const mesh = new THREE.Mesh(geometry, material);
            mesh.name = 'HurricaneProceduralHDRISky';
            mesh.frustumCulled = false;
            if (scene) scene.add(mesh);

            let currentSeason = 'summer';
            let flashIntensity = 0;

            function setSeason(season, targetSunLight) {
                const key = (season || 'summer').toLowerCase();
                const preset = SEASON_PRESETS[key] || SEASON_PRESETS.summer;
                currentSeason = SEASON_PRESETS[key] ? key : 'summer';

                uniforms.uSunDir.value.set(preset.sunDir[0], preset.sunDir[1], preset.sunDir[2]).normalize();
                uniforms.uSunColor.value.setHex(preset.sunColor);
                uniforms.uSunSize.value = preset.sunSize;
                uniforms.uSunIntensity.value = preset.sunIntensity;
                uniforms.uCoronaIntensity.value = preset.coronaIntensity;
                uniforms.uZenithColor.value.setHex(preset.zenithColor);
                uniforms.uHorizonColor.value.setHex(preset.horizonColor);
                uniforms.uGroundColor.value.setHex(preset.groundColor);
                uniforms.uRayleighStrength.value = preset.rayleighStrength;
                uniforms.uMieStrength.value = preset.mieStrength;
                uniforms.uMieAnisotropy.value = preset.mieAnisotropy;
                uniforms.uAtmosphereThickness.value = preset.atmosphereThickness;
                uniforms.uExposure.value = preset.exposure;
                uniforms.uCloudCoverage.value = preset.cloudCoverage;
                uniforms.uCloudDensity.value = preset.cloudDensity;
                uniforms.uCloudSoftness.value = preset.cloudSoftness;
                uniforms.uCloudScale.value = preset.cloudScale;
                uniforms.uCloudSpeed.value = preset.cloudSpeed;
                uniforms.uCloudColor.value.setHex(preset.cloudColor);
                uniforms.uCloudShadowColor.value.setHex(preset.cloudShadowColor);
                uniforms.uOvercast.value = preset.overcast;

                const light = targetSunLight || sunLight;
                if (light) {
                    light.color.setHex(preset.sunLightColor);
                    light.intensity = preset.sunLightIntensity;
                    light.position.copy(uniforms.uSunDir.value).multiplyScalar(140);
                }
            }

            function triggerLightning(peak = 2.6) {
                flashIntensity = Math.max(flashIntensity, peak);
                uniforms.uLightningFlash.value = flashIntensity;
            }

            function update(dt, playerPos, targetSunLight) {
                uniforms.uTime.value += dt;
                if (playerPos) {
                    mesh.position.set(playerPos.x, 0, playerPos.z);
                }
                if (flashIntensity > 0.001) {
                    flashIntensity = Math.max(0, flashIntensity - dt * 5.5);
                    uniforms.uLightningFlash.value = flashIntensity;
                }
                const light = targetSunLight || sunLight;
                if (light && light.position.lengthSq() > 0.001) {
                    uniforms.uSunDir.value.copy(light.position).normalize();
                }
            }

            setSeason('summer', sunLight);

            return {
                mesh,
                material,
                uniforms,
                getSeason: () => currentSeason,
                setSeason,
                triggerLightning,
                update
            };
        }

        return {
            SEASON_PRESETS,
            create
        };
    })();

    // =========================================================================
    // 4. CinematicPostAndVolumetrics: ACES, Soft Shadows, Grading, Motion Blur, Beams
    // =========================================================================
    const CinematicPostAndVolumetrics = (function () {
        const BEAM_VERTEX_SHADER = `
            varying vec3 vNormalView;
            varying vec3 vViewPos;
            varying vec2 vUv;
            void main() {
                vUv = uv;
                vec4 mvPos = modelViewMatrix * vec4(position, 1.0);
                vViewPos = -mvPos.xyz;
                vNormalView = normalize(normalMatrix * normal);
                gl_Position = projectionMatrix * mvPos;
            }
        `;

        const BEAM_FRAGMENT_SHADER = `
            uniform vec3 uColor;
            uniform float uIntensity;
            uniform float uTime;
            varying vec3 vNormalView;
            varying vec3 vViewPos;
            varying vec2 vUv;

            void main() {
                vec3 V = normalize(vViewPos);
                vec3 N = normalize(vNormalView);
                float fresnel = pow(abs(dot(N, V)), 1.65);
                float heightFade = smoothstep(0.0, 0.25, vUv.y) * smoothstep(1.0, 0.08, vUv.y);
                float shimmer = 0.88 + 0.12 * sin(vUv.y * 14.0 - uTime * 2.2 + vUv.x * 6.2831);
                float alpha = fresnel * heightFade * shimmer * uIntensity;
                gl_FragColor = vec4(uColor * alpha, alpha);
            }
        `;

        function createOverlays() {
            if (typeof document === 'undefined') return { gradeEl: null, blurEl: null };

            let gradeEl = document.getElementById('hurricane-color-grade-overlay');
            if (!gradeEl) {
                gradeEl = document.createElement('div');
                gradeEl.id = 'hurricane-color-grade-overlay';
                gradeEl.style.cssText = [
                    'position:fixed', 'inset:0', 'pointer-events:none', 'z-index:4',
                    'transition:background 0.8s ease, opacity 0.8s ease',
                    'mix-blend-mode:soft-light', 'opacity:0.45'
                ].join(';');
                document.body.appendChild(gradeEl);
            }

            let blurEl = document.getElementById('hurricane-motion-blur-overlay');
            if (!blurEl) {
                blurEl = document.createElement('div');
                blurEl.id = 'hurricane-motion-blur-overlay';
                blurEl.style.cssText = [
                    'position:fixed', 'inset:0', 'pointer-events:none', 'z-index:5',
                    'background:radial-gradient(circle at center, rgba(0,0,0,0) 52%, rgba(8,14,24,0.38) 100%)',
                    'opacity:0', 'transition:opacity 0.12s linear'
                ].join(';');
                document.body.appendChild(blurEl);
            }

            return { gradeEl, blurEl };
        }

        function create(renderer, scene) {
            const THREE = global.THREE;
            if (renderer) {
                if (THREE.ACESFilmicToneMapping !== undefined) {
                    renderer.toneMapping = THREE.ACESFilmicToneMapping;
                }
                renderer.toneMappingExposure = 1.12;
                if (renderer.shadowMap) {
                    renderer.shadowMap.enabled = true;
                    if (THREE.PCFSoftShadowMap !== undefined) {
                        renderer.shadowMap.type = THREE.PCFSoftShadowMap;
                    }
                }
            }

            const { gradeEl, blurEl } = createOverlays();
            const beams = [];
            let currentSeason = 'summer';

            function createVolumetricBeam(color = 0xfff2cc, radius = 2.4, height = 10, intensity = 0.28) {
                const geo = new THREE.ConeGeometry(radius, height, 18, 1, true);
                geo.translate(0, -height * 0.5, 0);

                const uniforms = {
                    uColor: { value: new THREE.Color(color) },
                    uIntensity: { value: intensity },
                    uTime: { value: 0 }
                };

                const mat = new THREE.ShaderMaterial({
                    vertexShader: BEAM_VERTEX_SHADER,
                    fragmentShader: BEAM_FRAGMENT_SHADER,
                    uniforms: uniforms,
                    transparent: true,
                    depthWrite: false,
                    blending: THREE.AdditiveBlending,
                    side: THREE.DoubleSide
                });

                const mesh = new THREE.Mesh(geo, mat);
                mesh.name = 'VolumetricBeam';
                mesh.userData.baseIntensity = intensity;
                mesh.userData.volumetricUniforms = uniforms;
                beams.push(mesh);
                return mesh;
            }

            function setMotionBlur(speedNorm) {
                if (!blurEl) return;
                const s = ProceduralNoise.clamp01(speedNorm);
                const opacity = s > 0.22 ? ProceduralNoise.clamp01((s - 0.22) * 1.15) * 0.78 : 0;
                blurEl.style.opacity = opacity.toFixed(3);
            }

            function updateSeasonVolumetrics(season, fogDensity = 0.002, flash = 0) {
                const key = (season || 'summer').toLowerCase();
                currentSeason = key;

                if (gradeEl) {
                    if (key === 'summer') {
                        gradeEl.style.background = 'radial-gradient(circle at 50% 40%, rgba(255,214,140,0.22), rgba(28,16,4,0.18))';
                        gradeEl.style.opacity = '0.45';
                    } else if (key === 'winter') {
                        gradeEl.style.background = 'radial-gradient(circle at 50% 40%, rgba(185,220,255,0.24), rgba(16,32,58,0.26))';
                        gradeEl.style.opacity = '0.52';
                    } else {
                        gradeEl.style.background = 'radial-gradient(circle at 50% 40%, rgba(90,130,150,0.22), rgba(8,14,24,0.45))';
                        gradeEl.style.opacity = '0.62';
                    }
                }

                if (renderer) {
                    const baseExp = key === 'summer' ? 1.14 : (key === 'winter' ? 1.06 : 0.94);
                    renderer.toneMappingExposure = baseExp + flash * 0.35;
                }

                if (scene && scene.fog) {
                    if (typeof scene.fog.density === 'number') {
                        scene.fog.density = fogDensity;
                    }
                    if (scene.fog.color) {
                        if (key === 'summer') scene.fog.color.setHex(0x9ec8eb);
                        else if (key === 'winter') scene.fog.color.setHex(0xc4d4e6);
                        else scene.fog.color.setHex(0x4a5869);
                    }
                }

                const seasonMult = key === 'monsoon' ? 1.35 : (key === 'winter' ? 1.10 : 0.85);
                for (let i = 0; i < beams.length; i++) {
                    const b = beams[i];
                    if (b && b.userData.volumetricUniforms) {
                        b.userData.volumetricUniforms.uIntensity.value =
                            (b.userData.baseIntensity || 0.25) * seasonMult * (1 + flash * 0.2);
                    }
                }
            }

            function update(dt) {
                for (let i = 0; i < beams.length; i++) {
                    const b = beams[i];
                    if (b && b.userData.volumetricUniforms) {
                        b.userData.volumetricUniforms.uTime.value += dt;
                    }
                }
            }

            let pathTracingEnabled = false;

            function setPathTracingMode(enabled) {
                pathTracingEnabled = !!enabled;
                ProceduralPBR.setEnvironmentIntensity(pathTracingEnabled ? 1.65 : 1.0);
                if (renderer) {
                    const baseExp = currentSeason === 'summer' ? 1.14 : (currentSeason === 'winter' ? 1.06 : 0.94);
                    renderer.toneMappingExposure = pathTracingEnabled ? baseExp * 1.18 : baseExp;
                    if (renderer.shadowMap) {
                        renderer.shadowMap.enabled = true;
                        renderer.shadowMap.autoUpdate = true;
                    }
                }
                if (scene) {
                    scene.traverse(function (obj) {
                        if (obj.isHemisphereLight) {
                            if (obj.userData.baseIntensity === undefined) obj.userData.baseIntensity = obj.intensity;
                            obj.intensity = obj.userData.baseIntensity * (pathTracingEnabled ? 1.45 : 1.0);
                        } else if (obj.isDirectionalLight) {
                            if (obj.userData.baseIntensity === undefined) obj.userData.baseIntensity = obj.intensity;
                            obj.intensity = obj.userData.baseIntensity * (pathTracingEnabled ? 1.18 : 1.0);
                        }
                    });
                }
                if (gradeEl) {
                    gradeEl.style.filter = pathTracingEnabled ? 'contrast(1.06) saturate(1.10)' : '';
                }
            }

            updateSeasonVolumetrics(currentSeason, 0.0022, 0);

            return {
                createVolumetricBeam,
                setMotionBlur,
                updateSeasonVolumetrics,
                setPathTracingMode,
                isPathTracingMode: () => pathTracingEnabled,
                update
            };
        }

        return {
            create
        };
    })();

    // =========================================================================
    // 5. EnvironmentMap: PMREMGenerator HDRI IBL from Procedural Sky Dome
    // =========================================================================
    const EnvironmentMap = (function () {
        let _pmremGenerator = null;
        let _currentEnvRT = null;

        function updateEnvironmentMap(renderer, skyScene, targetScene) {
            const THREE = global.THREE;
            if (!renderer || !skyScene || typeof THREE.PMREMGenerator !== 'function') return null;

            if (!_pmremGenerator) {
                _pmremGenerator = new THREE.PMREMGenerator(renderer);
                if (typeof _pmremGenerator.compileEquirectangularShader === 'function') {
                    _pmremGenerator.compileEquirectangularShader();
                }
            }

            const prevRT = _currentEnvRT;
            _currentEnvRT = _pmremGenerator.fromScene(skyScene, 0.04);
            if (prevRT && prevRT.dispose) {
                prevRT.dispose();
            }

            const dest = targetScene || skyScene;
            if (dest && _currentEnvRT && _currentEnvRT.texture) {
                dest.environment = _currentEnvRT.texture;
            }
            return _currentEnvRT ? _currentEnvRT.texture : null;
        }

        function dispose() {
            if (_currentEnvRT && _currentEnvRT.dispose) _currentEnvRT.dispose();
            if (_pmremGenerator && _pmremGenerator.dispose) _pmremGenerator.dispose();
            _currentEnvRT = null;
            _pmremGenerator = null;
        }

        return {
            updateEnvironmentMap,
            dispose
        };
    })();

    // =========================================================================
    // 6. PlanarReflection: Mirrored PerspectiveCamera + WebGLRenderTarget
    // =========================================================================
    const PlanarReflection = (function () {
        function createPlanarReflection(width = 512, height = 512, yPos = 0) {
            const THREE = global.THREE;
            const renderTarget = new THREE.WebGLRenderTarget(width, height, {
                minFilter: THREE.LinearFilter,
                magFilter: THREE.LinearFilter,
                format: THREE.RGBAFormat,
                depthBuffer: true
            });
            const mirrorCamera = new THREE.PerspectiveCamera(60, width / height, 0.2, 600);
            const textureMatrix = new THREE.Matrix4();
            const biasMatrix = new THREE.Matrix4().set(
                0.5, 0.0, 0.0, 0.5,
                0.0, 0.5, 0.0, 0.5,
                0.0, 0.0, 0.5, 0.5,
                0.0, 0.0, 0.0, 1.0
            );
            const lookTarget = new THREE.Vector3();
            const forward = new THREE.Vector3();
            let planeY = yPos;

            function render(renderer, scene, mainCam, waterMesh) {
                if (!renderer || !scene || !mainCam) return;

                const prevVis = waterMesh ? waterMesh.visible : false;
                if (waterMesh) waterMesh.visible = false;

                mirrorCamera.fov = mainCam.fov;
                mirrorCamera.aspect = mainCam.aspect;
                mirrorCamera.near = mainCam.near;
                mirrorCamera.far = mainCam.far;
                mirrorCamera.updateProjectionMatrix();

                mirrorCamera.position.set(
                    mainCam.position.x,
                    2 * planeY - mainCam.position.y,
                    mainCam.position.z
                );

                mainCam.getWorldDirection(forward);
                lookTarget.set(
                    mainCam.position.x + forward.x * 20,
                    2 * planeY - (mainCam.position.y + forward.y * 20),
                    mainCam.position.z + forward.z * 20
                );
                mirrorCamera.up.set(0, 1, 0);
                mirrorCamera.lookAt(lookTarget);
                mirrorCamera.updateMatrixWorld();

                textureMatrix.copy(biasMatrix);
                textureMatrix.multiply(mirrorCamera.projectionMatrix);
                textureMatrix.multiply(mirrorCamera.matrixWorldInverse);

                const prevTarget = renderer.getRenderTarget();
                renderer.setRenderTarget(renderTarget);
                renderer.clear();
                renderer.render(scene, mirrorCamera);
                renderer.setRenderTarget(prevTarget);

                if (waterMesh) waterMesh.visible = prevVis;
            }

            return {
                renderTarget,
                mirrorCamera,
                textureMatrix,
                setY: (y) => { planeY = y; },
                render
            };
        }

        return {
            createPlanarReflection
        };
    })();

    // =========================================================================
    // 7. WaterShader: Animated Normal Waves + Fresnel + Planar Reflection + Foam
    // =========================================================================
    const WaterShader = (function () {
        const WATER_VERT = `
            uniform mat4 uTextureMatrix;
            uniform float uTime;
            varying vec4 vReflCoord;
            varying vec3 vWorldPos;
            varying vec2 vUv;

            void main() {
                vUv = uv;
                vec3 pos = position;
                vec4 worldPos = modelMatrix * vec4(pos, 1.0);
                worldPos.y += sin(worldPos.x * 0.4 + uTime * 1.5) * cos(worldPos.z * 0.35 + uTime * 1.2) * 0.04;
                vWorldPos = worldPos.xyz;
                vReflCoord = uTextureMatrix * worldPos;
                gl_Position = projectionMatrix * viewMatrix * worldPos;
            }
        `;

        const WATER_FRAG = `
            uniform sampler2D uReflectionMap;
            uniform float uHasPlanarRef;
            uniform float uTime;
            uniform vec3 uSunDir;
            uniform vec3 uSunColor;
            uniform vec3 uShallowColor;
            uniform vec3 uDeepColor;
            uniform vec3 uSkyColor;
            uniform vec3 uFogColor;
            uniform float uFogDensity;

            varying vec4 vReflCoord;
            varying vec3 vWorldPos;
            varying vec2 vUv;

            float waveHeight(vec2 p, float t) {
                float w1 = sin(p.x * 0.55 + t * 1.4) * cos(p.y * 0.45 - t * 1.1);
                float w2 = sin((p.x + p.y) * 0.9 - t * 1.8) * 0.5;
                float w3 = cos((p.x * 1.7 - p.y * 1.3) + t * 2.3) * 0.25;
                return (w1 + w2 + w3) * 0.35;
            }

            vec3 computeWaveNormal(vec2 p, float t) {
                float e = 0.12;
                float hL = waveHeight(p - vec2(e, 0.0), t);
                float hR = waveHeight(p + vec2(e, 0.0), t);
                float hD = waveHeight(p - vec2(0.0, e), t);
                float hU = waveHeight(p + vec2(0.0, e), t);
                return normalize(vec3(hL - hR, 2.0 * e * 3.2, hD - hU));
            }

            void main() {
                vec3 N = computeWaveNormal(vWorldPos.xz, uTime);
                vec3 V = normalize(cameraPosition - vWorldPos);
                float fresnel = pow(1.0 - max(dot(N, V), 0.0), 3.4);
                fresnel = clamp(0.10 + 0.90 * fresnel, 0.0, 1.0);

                vec3 baseWater = mix(uDeepColor, uShallowColor, fresnel * 0.45 + 0.25);

                vec3 reflColor = uSkyColor;
                if (uHasPlanarRef > 0.5 && vReflCoord.w > 0.001) {
                    vec2 projUv = vReflCoord.xy / vReflCoord.w;
                    projUv += N.xz * 0.045;
                    projUv = clamp(projUv, 0.002, 0.998);
                    vec3 planar = texture2D(uReflectionMap, projUv).rgb;
                    reflColor = mix(uSkyColor, planar, 0.88);
                }

                vec3 L = normalize(uSunDir);
                vec3 H = normalize(L + V);
                float spec = pow(max(dot(N, H), 0.0), 160.0) * 1.45;
                vec3 specCol = uSunColor * spec;

                // Edge/shoreline & crest foam
                float edgeDist = min(min(vUv.x, 1.0 - vUv.x), min(vUv.y, 1.0 - vUv.y));
                float shoreFoam = 1.0 - smoothstep(0.0, 0.06, edgeDist);
                float crestFoam = smoothstep(0.38, 0.62, waveHeight(vWorldPos.xz * 1.6, uTime));
                float foam = clamp(shoreFoam * 0.85 + crestFoam * 0.22, 0.0, 1.0);

                vec3 col = mix(baseWater, reflColor, fresnel) + specCol;
                col = mix(col, vec3(0.92, 0.96, 1.0), foam * 0.75);

                float dist = length(cameraPosition - vWorldPos);
                float fogFactor = 1.0 - exp(-uFogDensity * uFogDensity * dist * dist);
                col = mix(col, uFogColor, clamp(fogFactor, 0.0, 1.0));

                gl_FragColor = vec4(col, clamp(0.76 + fresnel * 0.22 + foam * 0.15, 0.0, 0.97));
            }
        `;

        function createWaterMesh(width = 80, depth = 80, yPos = 0, planarRef = null) {
            const THREE = global.THREE;
            const geo = new THREE.PlaneGeometry(width, depth, 24, 24);
            geo.rotateX(-Math.PI / 2);

            const uniforms = {
                uReflectionMap: { value: planarRef ? planarRef.renderTarget.texture : null },
                uTextureMatrix: { value: planarRef ? planarRef.textureMatrix : new THREE.Matrix4() },
                uHasPlanarRef: { value: planarRef ? 1.0 : 0.0 },
                uTime: { value: 0 },
                uSunDir: { value: new THREE.Vector3(0.35, 0.72, 0.58).normalize() },
                uSunColor: { value: new THREE.Color(0xfff0d1) },
                uShallowColor: { value: new THREE.Color(0x147085) },
                uDeepColor: { value: new THREE.Color(0x052438) },
                uSkyColor: { value: new THREE.Color(0x78addb) },
                uFogColor: { value: new THREE.Color(0x9ec8eb) },
                uFogDensity: { value: 0.002 }
            };

            const mat = new THREE.ShaderMaterial({
                vertexShader: WATER_VERT,
                fragmentShader: WATER_FRAG,
                uniforms: uniforms,
                transparent: true,
                depthWrite: false
            });

            const mesh = new THREE.Mesh(geo, mat);
            mesh.position.set(0, yPos, 0);
            mesh.name = 'HurricaneWaterMesh';

            mesh.userData.updateWater = function (dt, sunDir, sunColor, skyColor, fogColor, fogDensity) {
                uniforms.uTime.value += dt;
                if (sunDir) uniforms.uSunDir.value.copy(sunDir).normalize();
                if (sunColor) uniforms.uSunColor.value.copy(sunColor);
                if (skyColor) uniforms.uSkyColor.value.copy(skyColor);
                if (fogColor) uniforms.uFogColor.value.copy(fogColor);
                if (typeof fogDensity === 'number') uniforms.uFogDensity.value = fogDensity;
            };

            return mesh;
        }

        return {
            createWaterMesh
        };
    })();

    HurricaneWeb.Graphics = {
        ProceduralNoise,
        ProceduralPBR,
        ProceduralHDRISky,
        CinematicPostAndVolumetrics,
        EnvironmentMap,
        PlanarReflection,
        WaterShader
    };
})(typeof window !== 'undefined' ? window : globalThis);
