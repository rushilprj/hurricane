(function (global) {
    'use strict';

    var HurricaneWeb = global.HurricaneWeb = global.HurricaneWeb || {};

    /**
     * Pooled 3D particle simulation + camera-following weather particles for Three.js r128.
     */
    function ParticleSimulation(scene) {
        this.scene = scene;
        this.weatherSeason = 'summer';

        var THREE = global.THREE;
        if (!THREE || !scene) {
            this._disabled = true;
            return;
        }

        this._disabled = false;
        this._additivePool = this._createBurstPool(320, true, 0.55);
        this._alphaPool = this._createBurstPool(320, false, 0.72);
        this._weather = this._createWeatherSystem(850);
        this.setWeather('summer');
    }

    ParticleSimulation.prototype._createBurstPool = function (capacity, additive, baseSize) {
        var THREE = global.THREE;
        var positions = new Float32Array(capacity * 3);
        var colors = new Float32Array(capacity * 3);

        for (var i = 0; i < capacity; i++) {
            positions[i * 3 + 1] = -9999;
        }

        var geometry = new THREE.BufferGeometry();
        geometry.setAttribute('position', new THREE.BufferAttribute(positions, 3));
        geometry.setAttribute('color', new THREE.BufferAttribute(colors, 3));

        var material = new THREE.PointsMaterial({
            size: baseSize,
            vertexColors: true,
            transparent: true,
            opacity: additive ? 0.92 : 0.72,
            depthWrite: false,
            blending: additive ? THREE.AdditiveBlending : THREE.NormalBlending,
            sizeAttenuation: true
        });

        var points = new THREE.Points(geometry, material);
        points.frustumCulled = false;
        points.name = additive ? 'VFX_AdditiveBurstPool' : 'VFX_AlphaBurstPool';
        this.scene.add(points);

        var particles = new Array(capacity);
        for (var j = 0; j < capacity; j++) {
            particles[j] = {
                active: false,
                age: 0,
                life: 1,
                vx: 0, vy: 0, vz: 0,
                gravity: 0,
                drag: 1,
                r: 1, g: 1, b: 1
            };
        }

        return {
            capacity: capacity,
            cursor: 0,
            positions: positions,
            colors: colors,
            geometry: geometry,
            material: material,
            points: points,
            particles: particles
        };
    };

    ParticleSimulation.prototype._spawnParticle = function (pool, x, y, z, vx, vy, vz, r, g, b, life, gravity, drag) {
        if (this._disabled || !pool) return;

        var idx = pool.cursor;
        pool.cursor = (pool.cursor + 1) % pool.capacity;

        var p = pool.particles[idx];
        p.active = true;
        p.age = 0;
        p.life = Math.max(0.05, life);
        p.vx = vx;
        p.vy = vy;
        p.vz = vz;
        p.gravity = gravity;
        p.drag = drag;
        p.r = r;
        p.g = g;
        p.b = b;

        var i3 = idx * 3;
        pool.positions[i3] = x;
        pool.positions[i3 + 1] = y;
        pool.positions[i3 + 2] = z;
        pool.colors[i3] = r;
        pool.colors[i3 + 1] = g;
        pool.colors[i3 + 2] = b;
    };

    ParticleSimulation.prototype._createWeatherSystem = function (count) {
        var THREE = global.THREE;
        var positions = new Float32Array(count * 3);
        var velocities = new Float32Array(count * 3);

        for (var i = 0; i < count; i++) {
            var i3 = i * 3;
            positions[i3] = (Math.random() - 0.5) * 90;
            positions[i3 + 1] = Math.random() * 34;
            positions[i3 + 2] = (Math.random() - 0.5) * 90;
        }

        var geometry = new THREE.BufferGeometry();
        geometry.setAttribute('position', new THREE.BufferAttribute(positions, 3));

        var material = new THREE.PointsMaterial({
            color: 0xffe4b5,
            size: 0.22,
            transparent: true,
            opacity: 0.35,
            depthWrite: false,
            sizeAttenuation: true
        });

        var points = new THREE.Points(geometry, material);
        points.frustumCulled = false;
        points.name = 'VFX_WeatherParticles';
        this.scene.add(points);

        return {
            count: count,
            rangeX: 90,
            rangeY: 34,
            rangeZ: 90,
            positions: positions,
            velocities: velocities,
            geometry: geometry,
            material: material,
            points: points
        };
    };

    ParticleSimulation.prototype.setWeather = function (season) {
        if (this._disabled || !this._weather) return;
        var s = (season || 'summer').toLowerCase();
        this.weatherSeason = s;

        var w = this._weather;
        var vel = w.velocities;
        if (s === 'monsoon' || s === 'rain') {
            w.material.color.setHex(0x9ec5e8);
            w.material.size = 0.28;
            w.material.opacity = 0.62;
            for (var i = 0; i < w.count; i++) {
                var i3 = i * 3;
                vel[i3] = -2.2 + (Math.random() - 0.5) * 0.8;
                vel[i3 + 1] = -24 - Math.random() * 8;
                vel[i3 + 2] = -1.5 + (Math.random() - 0.5) * 0.8;
            }
        } else if (s === 'winter' || s === 'snow') {
            w.material.color.setHex(0xf2f7ff);
            w.material.size = 0.34;
            w.material.opacity = 0.75;
            for (var j = 0; j < w.count; j++) {
                var j3 = j * 3;
                vel[j3] = (Math.random() - 0.5) * 2.4;
                vel[j3 + 1] = -2.6 - Math.random() * 1.8;
                vel[j3 + 2] = (Math.random() - 0.5) * 2.4;
            }
        } else {
            // Summer dust motes
            w.material.color.setHex(0xffdf9e);
            w.material.size = 0.16;
            w.material.opacity = 0.26;
            for (var k = 0; k < w.count; k++) {
                var k3 = k * 3;
                vel[k3] = (Math.random() - 0.5) * 1.4;
                vel[k3 + 1] = 0.15 + (Math.random() - 0.5) * 0.5;
                vel[k3 + 2] = (Math.random() - 0.5) * 1.4;
            }
        }
    };

    ParticleSimulation.prototype.playMuzzleFlash = function (pos) {
        if (this._disabled || !pos) return;
        for (var i = 0; i < 12; i++) {
            var spread = 3.5;
            this._spawnParticle(
                this._additivePool,
                pos.x, pos.y, pos.z,
                (Math.random() - 0.5) * spread,
                (Math.random() - 0.2) * spread,
                (Math.random() - 0.5) * spread,
                1.0, 0.72 + Math.random() * 0.25, 0.18,
                0.08 + Math.random() * 0.06,
                0, 0.85
            );
        }
    };

    ParticleSimulation.prototype.playBulletSpark = function (pos) {
        if (this._disabled || !pos) return;
        for (var i = 0; i < 14; i++) {
            this._spawnParticle(
                this._additivePool,
                pos.x, pos.y, pos.z,
                (Math.random() - 0.5) * 9.0,
                2.0 + Math.random() * 6.0,
                (Math.random() - 0.5) * 9.0,
                1.0, 0.85, 0.35,
                0.18 + Math.random() * 0.14,
                -18, 0.94
            );
        }
    };

    ParticleSimulation.prototype.playExplosion = function (pos, scale) {
        if (this._disabled || !pos) return;
        var s = typeof scale === 'number' && scale > 0 ? scale : 1.0;

        // Fireball core
        for (var i = 0; i < 36; i++) {
            var speed = (4 + Math.random() * 12) * s;
            var theta = Math.random() * Math.PI * 2;
            var phi = Math.random() * Math.PI * 0.75;
            this._spawnParticle(
                this._additivePool,
                pos.x, pos.y + 0.3, pos.z,
                Math.cos(theta) * Math.sin(phi) * speed,
                Math.cos(phi) * speed * 0.9 + 2,
                Math.sin(theta) * Math.sin(phi) * speed,
                1.0, 0.45 + Math.random() * 0.35, 0.08,
                0.35 + Math.random() * 0.35,
                -6, 0.92
            );
        }

        // Smoke & debris
        for (var j = 0; j < 28; j++) {
            var dSpeed = (3 + Math.random() * 10) * s;
            var isDebris = j % 3 === 0;
            this._spawnParticle(
                this._alphaPool,
                pos.x + (Math.random() - 0.5) * 1.2 * s,
                pos.y + 0.4,
                pos.z + (Math.random() - 0.5) * 1.2 * s,
                (Math.random() - 0.5) * dSpeed * 1.4,
                (isDebris ? 6 : 2.5) + Math.random() * 6 * s,
                (Math.random() - 0.5) * dSpeed * 1.4,
                isDebris ? 0.16 : 0.28,
                isDebris ? 0.14 : 0.28,
                isDebris ? 0.12 : 0.30,
                isDebris ? (0.7 + Math.random() * 0.5) : (0.9 + Math.random() * 0.8),
                isDebris ? -20 : 1.5,
                isDebris ? 0.97 : 0.94
            );
        }
    };

    ParticleSimulation.prototype.playTireSpray = function (pos, weather, intensity) {
        if (this._disabled || !pos) return;
        var inten = typeof intensity === 'number' ? Math.max(0.1, Math.min(2.0, intensity)) : 1.0;
        var w = (weather || this.weatherSeason || 'summer').toLowerCase();
        var count = Math.max(2, Math.round(4 * inten));

        var r = 0.72, g = 0.72, b = 0.74;
        if (w === 'monsoon' || w === 'rain') {
            r = 0.34; g = 0.26; b = 0.18;
        } else if (w === 'winter' || w === 'snow') {
            r = 0.90; g = 0.94; b = 0.98;
        }

        for (var i = 0; i < count; i++) {
            this._spawnParticle(
                this._alphaPool,
                pos.x + (Math.random() - 0.5) * 0.45,
                pos.y + 0.12,
                pos.z + (Math.random() - 0.5) * 0.45,
                (Math.random() - 0.5) * 2.2 * inten,
                1.0 + Math.random() * 2.2 * inten,
                (Math.random() - 0.5) * 2.2 * inten,
                r, g, b,
                0.35 + Math.random() * 0.25,
                -5.5, 0.94
            );
        }
    };

    ParticleSimulation.prototype._updatePool = function (pool, dt) {
        var anyChanged = false;
        var pos = pool.positions;
        var col = pool.colors;
        var parts = pool.particles;
        var dragFactor = Math.pow(0.95, dt * 60);

        for (var i = 0; i < pool.capacity; i++) {
            var p = parts[i];
            if (!p.active) continue;

            anyChanged = true;
            p.age += dt;
            if (p.age >= p.life) {
                p.active = false;
                pos[i * 3 + 1] = -9999;
                continue;
            }

            p.vy += p.gravity * dt;
            var d = Math.pow(p.drag, dt * 60) * dragFactor;
            p.vx *= d;
            p.vy *= d;
            p.vz *= d;

            var i3 = i * 3;
            pos[i3] += p.vx * dt;
            pos[i3 + 1] += p.vy * dt;
            pos[i3 + 2] += p.vz * dt;

            var fade = Math.max(0, 1 - (p.age / p.life));
            col[i3] = p.r * fade;
            col[i3 + 1] = p.g * fade;
            col[i3 + 2] = p.b * fade;
        }

        if (anyChanged) {
            pool.geometry.attributes.position.needsUpdate = true;
            pool.geometry.attributes.color.needsUpdate = true;
        }
    };

    ParticleSimulation.prototype._updateWeather = function (dt, focusPos) {
        var w = this._weather;
        if (!w) return;

        var cx = focusPos ? focusPos.x : 0;
        var cy = focusPos ? focusPos.y : 0;
        var cz = focusPos ? focusPos.z : 0;

        var halfX = w.rangeX * 0.5;
        var halfZ = w.rangeZ * 0.5;
        var minY = cy - 4;
        var maxY = cy + w.rangeY;
        var pos = w.positions;
        var vel = w.velocities;

        for (var i = 0; i < w.count; i++) {
            var i3 = i * 3;
            pos[i3] += vel[i3] * dt;
            pos[i3 + 1] += vel[i3 + 1] * dt;
            pos[i3 + 2] += vel[i3 + 2] * dt;

            if (pos[i3] < cx - halfX) pos[i3] += w.rangeX;
            else if (pos[i3] > cx + halfX) pos[i3] -= w.rangeX;

            if (pos[i3 + 2] < cz - halfZ) pos[i3 + 2] += w.rangeZ;
            else if (pos[i3 + 2] > cz + halfZ) pos[i3 + 2] -= w.rangeZ;

            if (pos[i3 + 1] < minY) pos[i3 + 1] = maxY;
            else if (pos[i3 + 1] > maxY) pos[i3 + 1] = minY + 1;
        }

        w.geometry.attributes.position.needsUpdate = true;
    };

    ParticleSimulation.prototype.update = function (dt, focusPos) {
        if (this._disabled) return;
        var step = Math.min(0.05, Math.max(0.001, dt || 0.016));
        this._updatePool(this._additivePool, step);
        this._updatePool(this._alphaPool, step);
        this._updateWeather(step, focusPos);
    };

    /**
     * WebAudio API procedural synthesizer (zero external audio files, auto-unlocks on first user gesture).
     */
    function ProceduralAudio() {
        this.ctx = null;
        this.masterGain = null;
        this.noiseBuffer = null;
        this.muted = false;
        this.unlocked = false;

        // Continuous siren nodes
        this._sirenActive = false;
        this._sirenOsc = null;
        this._sirenLfo = null;
        this._sirenGain = null;

        // Continuous engine nodes
        this._engineOsc = null;
        this._engineFilter = null;
        this._engineGain = null;

        this._bindAutoUnlock();
    }

    ProceduralAudio.prototype._bindAutoUnlock = function () {
        if (typeof global.addEventListener !== 'function') return;
        var self = this;
        var onGesture = function () {
            self.unlock();
            if (self.unlocked) {
                global.removeEventListener('pointerdown', onGesture, true);
                global.removeEventListener('keydown', onGesture, true);
                global.removeEventListener('touchstart', onGesture, true);
            }
        };
        global.addEventListener('pointerdown', onGesture, true);
        global.addEventListener('keydown', onGesture, true);
        global.addEventListener('touchstart', onGesture, true);
    };

    ProceduralAudio.prototype._ensureContext = function () {
        if (this.ctx) return true;
        var AudioCtx = global.AudioContext || global.webkitAudioContext;
        if (!AudioCtx) return false;

        this.ctx = new AudioCtx();
        this.masterGain = this.ctx.createGain();
        this.masterGain.gain.value = this.muted ? 0 : 0.85;
        this.masterGain.connect(this.ctx.destination);

        // Pre-build 1.5s white noise buffer
        var length = Math.floor(this.ctx.sampleRate * 1.5);
        this.noiseBuffer = this.ctx.createBuffer(1, length, this.ctx.sampleRate);
        var data = this.noiseBuffer.getChannelData(0);
        for (var i = 0; i < length; i++) {
            data[i] = Math.random() * 2 - 1;
        }
        return true;
    };

    ProceduralAudio.prototype.unlock = function () {
        if (!this._ensureContext()) return false;
        if (this.ctx.state === 'suspended') {
            this.ctx.resume().catch(function () {});
        }
        this.unlocked = true;
        if (this._sirenActive) {
            this.setPoliceSiren(true);
        }
        return true;
    };

    ProceduralAudio.prototype.setMuted = function (muted) {
        this.muted = !!muted;
        if (this.masterGain && this.ctx) {
            this.masterGain.gain.setTargetAtTime(this.muted ? 0 : 0.85, this.ctx.currentTime, 0.02);
        }
    };

    ProceduralAudio.prototype.playPistol = function () {
        if (this.muted || !this._ensureContext()) return;
        var t = this.ctx.currentTime;

        var osc = this.ctx.createOscillator();
        var gain = this.ctx.createGain();
        osc.type = 'triangle';
        osc.frequency.setValueAtTime(880, t);
        osc.frequency.exponentialRampToValueAtTime(90, t + 0.07);
        gain.gain.setValueAtTime(0.42, t);
        gain.gain.exponentialRampToValueAtTime(0.001, t + 0.16);
        osc.connect(gain);
        gain.connect(this.masterGain);
        osc.start(t);
        osc.stop(t + 0.17);

        this._playNoiseBurst(0.18, 1600, 'lowpass', 0.45);
    };

    ProceduralAudio.prototype.playMachineGun = function () {
        if (this.muted || !this._ensureContext()) return;
        var t = this.ctx.currentTime;

        var osc = this.ctx.createOscillator();
        var gain = this.ctx.createGain();
        osc.type = 'sawtooth';
        osc.frequency.setValueAtTime(1150, t);
        osc.frequency.exponentialRampToValueAtTime(150, t + 0.045);
        gain.gain.setValueAtTime(0.30, t);
        gain.gain.exponentialRampToValueAtTime(0.001, t + 0.095);
        osc.connect(gain);
        gain.connect(this.masterGain);
        osc.start(t);
        osc.stop(t + 0.10);

        this._playNoiseBurst(0.09, 2400, 'bandpass', 0.35);
    };

    ProceduralAudio.prototype.playRocket = function () {
        if (this.muted || !this._ensureContext()) return;
        var t = this.ctx.currentTime;

        var osc = this.ctx.createOscillator();
        var gain = this.ctx.createGain();
        osc.type = 'sawtooth';
        osc.frequency.setValueAtTime(140, t);
        osc.frequency.exponentialRampToValueAtTime(55, t + 0.55);
        gain.gain.setValueAtTime(0.28, t);
        gain.gain.exponentialRampToValueAtTime(0.001, t + 0.58);
        osc.connect(gain);
        gain.connect(this.masterGain);
        osc.start(t);
        osc.stop(t + 0.6);

        this._playNoiseBurst(0.60, 700, 'bandpass', 0.48);
    };

    ProceduralAudio.prototype.playExplosion = function () {
        if (this.muted || !this._ensureContext()) return;
        var t = this.ctx.currentTime;

        var osc = this.ctx.createOscillator();
        var gain = this.ctx.createGain();
        osc.type = 'sine';
        osc.frequency.setValueAtTime(115, t);
        osc.frequency.exponentialRampToValueAtTime(26, t + 0.45);
        gain.gain.setValueAtTime(0.75, t);
        gain.gain.exponentialRampToValueAtTime(0.001, t + 0.85);
        osc.connect(gain);
        gain.connect(this.masterGain);
        osc.start(t);
        osc.stop(t + 0.9);

        this._playNoiseBurst(1.1, 420, 'lowpass', 0.85);
    };

    ProceduralAudio.prototype.playCash = function () {
        if (this.muted || !this._ensureContext()) return;
        var t = this.ctx.currentTime;
        var notes = [987.77, 1318.51];
        for (var i = 0; i < notes.length; i++) {
            var start = t + i * 0.085;
            var osc = this.ctx.createOscillator();
            var gain = this.ctx.createGain();
            osc.type = 'sine';
            osc.frequency.setValueAtTime(notes[i], start);
            gain.gain.setValueAtTime(0.28, start);
            gain.gain.exponentialRampToValueAtTime(0.001, start + 0.19);
            osc.connect(gain);
            gain.connect(this.masterGain);
            osc.start(start);
            osc.stop(start + 0.20);
        }
    };

    ProceduralAudio.prototype.playThunder = function () {
        if (this.muted || !this._ensureContext()) return;
        this._playNoiseBurst(1.5, 190, 'lowpass', 0.72);
    };

    ProceduralAudio.prototype.playUiClick = function () {
        if (this.muted || !this._ensureContext()) return;
        var t = this.ctx.currentTime;
        var osc = this.ctx.createOscillator();
        var gain = this.ctx.createGain();
        osc.type = 'sine';
        osc.frequency.setValueAtTime(1400, t);
        osc.frequency.exponentialRampToValueAtTime(880, t + 0.04);
        gain.gain.setValueAtTime(0.18, t);
        gain.gain.exponentialRampToValueAtTime(0.001, t + 0.045);
        osc.connect(gain);
        gain.connect(this.masterGain);
        osc.start(t);
        osc.stop(t + 0.05);
    };

    ProceduralAudio.prototype.setPoliceSiren = function (active) {
        this._sirenActive = !!active;
        if (!this._ensureContext()) return;
        var t = this.ctx.currentTime;

        if (this._sirenActive && !this.muted) {
            if (!this._sirenOsc) {
                this._sirenOsc = this.ctx.createOscillator();
                this._sirenLfo = this.ctx.createOscillator();
                var lfoGain = this.ctx.createGain();
                this._sirenGain = this.ctx.createGain();

                this._sirenOsc.type = 'triangle';
                this._sirenOsc.frequency.value = 880;
                this._sirenLfo.type = 'sine';
                this._sirenLfo.frequency.value = 1.4;
                lfoGain.gain.value = 280;

                this._sirenGain.gain.value = 0;

                this._sirenLfo.connect(lfoGain);
                lfoGain.connect(this._sirenOsc.frequency);
                this._sirenOsc.connect(this._sirenGain);
                this._sirenGain.connect(this.masterGain);

                this._sirenOsc.start(t);
                this._sirenLfo.start(t);
            }
            this._sirenGain.gain.setTargetAtTime(0.14, t, 0.08);
        } else if (this._sirenGain) {
            this._sirenGain.gain.setTargetAtTime(0, t, 0.08);
        }
    };

    ProceduralAudio.prototype.updateEngine = function (inVehicle, speedNorm) {
        if (!this._ensureContext()) return;
        var t = this.ctx.currentTime;
        var speed = Math.max(0, Math.min(1, speedNorm || 0));

        if (inVehicle && !this.muted) {
            if (!this._engineOsc) {
                this._engineOsc = this.ctx.createOscillator();
                this._engineFilter = this.ctx.createBiquadFilter();
                this._engineGain = this.ctx.createGain();

                this._engineOsc.type = 'sawtooth';
                this._engineOsc.frequency.value = 55;
                this._engineFilter.type = 'lowpass';
                this._engineFilter.frequency.value = 260;
                this._engineGain.gain.value = 0;

                this._engineOsc.connect(this._engineFilter);
                this._engineFilter.connect(this._engineGain);
                this._engineGain.connect(this.masterGain);
                this._engineOsc.start(t);
            }
            this._engineOsc.frequency.setTargetAtTime(52 + speed * 98, t, 0.06);
            this._engineFilter.frequency.setTargetAtTime(220 + speed * 420, t, 0.06);
            this._engineGain.gain.setTargetAtTime(0.08 + speed * 0.11, t, 0.08);
        } else if (this._engineGain) {
            this._engineGain.gain.setTargetAtTime(0, t, 0.08);
        }
    };

    ProceduralAudio.prototype._playNoiseBurst = function (duration, filterFreq, filterType, volume) {
        var t = this.ctx.currentTime;
        var src = this.ctx.createBufferSource();
        src.buffer = this.noiseBuffer;

        var filter = this.ctx.createBiquadFilter();
        filter.type = filterType || 'lowpass';
        filter.frequency.setValueAtTime(filterFreq || 1000, t);

        var gain = this.ctx.createGain();
        gain.gain.setValueAtTime(volume || 0.4, t);
        gain.gain.exponentialRampToValueAtTime(0.001, t + duration);

        src.connect(filter);
        filter.connect(gain);
        gain.connect(this.masterGain);

        src.start(t);
        src.stop(t + duration + 0.02);
    };

    HurricaneWeb.VfxAudio = {
        ParticleSimulation: ParticleSimulation,
        ProceduralAudio: ProceduralAudio
    };
})(typeof window !== 'undefined' ? window : globalThis);
