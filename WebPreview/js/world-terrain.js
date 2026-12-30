(function (global) {
  'use strict';

  const HurricaneWeb = (global.HurricaneWeb = global.HurricaneWeb || {});

  function getTHREE() {
    if (!global.THREE) {
      throw new Error('HurricaneWeb.World requires Three.js (window.THREE) to be loaded first.');
    }
    return global.THREE;
  }

  function resolveMaterial(pbrMaterials, key, fallbackColor, roughness, metalness) {
    const THREE = getTHREE();
    if (pbrMaterials && pbrMaterials[key]) {
      const entry = pbrMaterials[key];
      if (entry.isMaterial) return entry;
      if (entry.material && entry.material.isMaterial) return entry.material;
    }
    return new THREE.MeshStandardMaterial({
      color: fallbackColor,
      roughness: roughness !== undefined ? roughness : 0.8,
      metalness: metalness !== undefined ? metalness : 0.05
    });
  }

  function createFallbackBeam(color, radius, height, intensity) {
    const THREE = getTHREE();
    const geom = new THREE.ConeGeometry(radius, height, 14, 1, true);
    geom.translate(0, -height * 0.5, 0);
    const mat = new THREE.MeshBasicMaterial({
      color: color,
      transparent: true,
      opacity: Math.min(0.28, 0.14 * (intensity || 1)),
      blending: THREE.AdditiveBlending,
      depthWrite: false,
      side: THREE.DoubleSide
    });
    return new THREE.Mesh(geom, mat);
  }

  function makeVolumetricCone(volumetrics, color, radius, height, intensity) {
    if (volumetrics && typeof volumetrics.createVolumetricBeam === 'function') {
      return volumetrics.createVolumetricBeam(color, radius, height, intensity);
    }
    return createFallbackBeam(color, radius, height, intensity);
  }

  /**
   * Runtime deformable terrain mesh with vertex-color blending (grass/dirt/snow/scorch),
   * explosion crater carving, and weather-amplified tire ruts.
   */
  class TerrainDeformation {
    constructor(scene, pbrMaterials) {
      const THREE = getTHREE();
      this.width = 340;
      this.depth = 520;
      this.segX = 85;
      this.segZ = 130;
      this.centerZ = 70;
      this.cols = this.segX + 1;
      this.rows = this.segZ + 1;

      this.wetness = 0;
      this.snow = 0;
      this.weatherTrackMultiplier = 1.0;

      this.geometry = new THREE.PlaneGeometry(this.width, this.depth, this.segX, this.segZ);
      const posAttr = this.geometry.attributes.position;
      const vertCount = posAttr.count;

      this.baseHeights = new Float32Array(vertCount);
      this.scorchWeights = new Float32Array(vertCount);
      this.mudWeights = new Float32Array(vertCount);
      this.baseColors = new Float32Array(vertCount * 3);
      const colors = new Float32Array(vertCount * 3);

      const grassA = new THREE.Color(0x3a6128);
      const grassB = new THREE.Color(0x4b7734);
      const shoulder = new THREE.Color(0x6b5c43);
      const tmp = new THREE.Color();

      for (let i = 0; i < vertCount; i++) {
        const vx = posAttr.getX(i);
        const vy = posAttr.getY(i);
        const wz = this.centerZ - vy;

        // Subtle rolling hills outside the main highway corridor
        const distFromRoad = Math.max(0, Math.abs(vx) - 24);
        const hillFactor = Math.min(1, distFromRoad / 55);
        let undulation =
          (Math.sin(vx * 0.045) * Math.cos(wz * 0.038) * 1.4 +
            Math.sin(vx * 0.11 + wz * 0.09) * 0.35) *
          hillFactor;

        // Carve East-West river canal bed at z = 94..116 (center z = 105)
        const canalDistZ = Math.abs(wz - 105);
        if (canalDistZ < 12.5) {
          const bankT = 1 - Math.min(1, Math.max(0, (canalDistZ - 7.5) / 5.0));
          const smoothBank = bankT * bankT * (3 - 2 * bankT);
          undulation = undulation * (1 - smoothBank) - 2.4 * smoothBank;
        }

        posAttr.setZ(i, undulation);
        this.baseHeights[i] = undulation;

        const noiseT = 0.5 + 0.5 * Math.sin(vx * 0.18 + wz * 0.13);
        tmp.copy(grassA).lerp(grassB, noiseT);

        // Dirt/gravel shoulder near highway and sandy/muddy canal bank
        const shoulderBlend = 1 - Math.min(1, Math.max(0, (Math.abs(vx) - 9) / 8));
        if (shoulderBlend > 0) {
          tmp.lerp(shoulder, shoulderBlend * 0.75);
        }
        if (canalDistZ < 13.5) {
          const bankColorT = 1 - Math.min(1, Math.max(0, (canalDistZ - 8.5) / 5.0));
          tmp.lerp(shoulder, bankColorT * 0.85);
        }

        const cIdx = i * 3;
        this.baseColors[cIdx] = tmp.r;
        this.baseColors[cIdx + 1] = tmp.g;
        this.baseColors[cIdx + 2] = tmp.b;
        colors[cIdx] = tmp.r;
        colors[cIdx + 1] = tmp.g;
        colors[cIdx + 2] = tmp.b;
      }

      this.geometry.setAttribute('color', new THREE.BufferAttribute(colors, 3));
      this.geometry.computeVertexNormals();

      const grassSource = resolveMaterial(pbrMaterials, 'grass', 0xffffff, 0.92, 0.02);
      this.material = new THREE.MeshStandardMaterial({
        color: 0xffffff,
        vertexColors: true,
        roughness: 0.92,
        metalness: 0.02,
        map: grassSource.map || null,
        normalMap: grassSource.normalMap || null
      });

      this.mesh = new THREE.Mesh(this.geometry, this.material);
      this.mesh.rotation.x = -Math.PI / 2;
      this.mesh.position.set(0, 0, this.centerZ);
      this.mesh.receiveShadow = true;
      this.mesh.name = 'HurricaneTerrain';

      if (scene) {
        scene.add(this.mesh);
      }
    }

    _worldToGridBounds(x, z, radius) {
      const halfW = this.width * 0.5;
      const halfD = this.depth * 0.5;
      const stepX = this.width / this.segX;
      const stepZ = this.depth / this.segZ;

      const minCol = Math.max(0, Math.floor((x - radius + halfW) / stepX));
      const maxCol = Math.min(this.segX, Math.ceil((x + radius + halfW) / stepX));
      const localZMin = -(z + radius - this.centerZ);
      const localZMax = -(z - radius - this.centerZ);
      const minRow = Math.max(0, Math.floor((halfD - localZMax) / stepZ));
      const maxRow = Math.min(this.segZ, Math.ceil((halfD - localZMin) / stepZ));

      return { minCol, maxCol, minRow, maxRow };
    }

    _isHardRoad(x, z) {
      if (Math.abs(x) <= 8.6 && z >= -155 && z <= 275) return true;
      const crossZ = [-75, 55, 155, 205];
      for (let i = 0; i < crossZ.length; i++) {
        if (Math.abs(z - crossZ[i]) <= 5.5 && Math.abs(x) <= 52) return true;
      }
      return false;
    }

    /**
     * Carves an explosion crater with smooth bowl falloff, raised ejecta rim, and scorched vertex color.
     */
    deformCrater(x, z, radius, depth) {
      const r = Math.max(1.2, radius || 4.5);
      const d = Math.max(0.2, depth || 1.2);
      const outerR = r * 1.38;

      const posAttr = this.geometry.attributes.position;
      const colAttr = this.geometry.attributes.color;
      const { minCol, maxCol, minRow, maxRow } = this._worldToGridBounds(x, z, outerR);

      let modified = false;
      for (let row = minRow; row <= maxRow; row++) {
        for (let col = minCol; col <= maxCol; col++) {
          const idx = row * this.cols + col;
          const vx = posAttr.getX(idx);
          const vz = this.centerZ - posAttr.getY(idx);
          const dx = vx - x;
          const dz = vz - z;
          const dist = Math.sqrt(dx * dx + dz * dz);
          if (dist > outerR) continue;

          let deltaH = 0;
          if (dist <= r) {
            const u = dist / r;
            const bowl = -Math.pow(1 - u * u, 1.55);
            const rimRise = 0.2 * Math.pow(u, 3);
            deltaH = d * (bowl + rimRise);
          } else {
            const v = (dist - r) / Math.max(0.001, outerR - r);
            deltaH = d * 0.2 * Math.pow(1 - v, 2) * (1 + 2 * v);
          }

          const newH = Math.max(-4.5, posAttr.getZ(idx) + deltaH);
          posAttr.setZ(idx, newH);

          if (dist <= r * 1.15) {
            const scorchT = Math.pow(1 - dist / (r * 1.15), 1.4) * 0.92;
            this.scorchWeights[idx] = Math.min(1, Math.max(this.scorchWeights[idx], scorchT));
            this._applyVertexColor(idx, colAttr);
          }

          modified = true;
        }
      }

      if (modified) {
        posAttr.needsUpdate = true;
        colAttr.needsUpdate = true;
        this.geometry.computeVertexNormals();
      }
    }

    /**
     * Impresses subtle real-time tire ruts on soft terrain, amplified in Monsoon and Winter.
     */
    impressTireTrack(x, z, dirX, dirZ, depth) {
      if (this._isHardRoad(x, z)) return;

      const d = (depth !== undefined ? depth : 0.08) * this.weatherTrackMultiplier;
      const trackRadius = 2.6;
      const posAttr = this.geometry.attributes.position;
      const colAttr = this.geometry.attributes.color;
      const { minCol, maxCol, minRow, maxRow } = this._worldToGridBounds(x, z, trackRadius);

      let modified = false;
      for (let row = minRow; row <= maxRow; row++) {
        for (let col = minCol; col <= maxCol; col++) {
          const idx = row * this.cols + col;
          const vx = posAttr.getX(idx);
          const vz = this.centerZ - posAttr.getY(idx);
          const dx = vx - x;
          const dz = vz - z;
          const dist = Math.sqrt(dx * dx + dz * dz);
          if (dist > trackRadius) continue;

          const falloff = 1 - dist / trackRadius;
          const maxRut = 0.42 * this.weatherTrackMultiplier;
          const currentH = posAttr.getZ(idx);
          const minAllowed = this.baseHeights[idx] - maxRut;
          const targetH = Math.max(minAllowed, currentH - d * falloff * falloff);

          if (targetH < currentH) {
            posAttr.setZ(idx, targetH);
            modified = true;
          }

          this.mudWeights[idx] = Math.min(1, Math.max(this.mudWeights[idx], falloff * 0.65));
          this._applyVertexColor(idx, colAttr);
        }
      }

      if (modified) {
        posAttr.needsUpdate = true;
        colAttr.needsUpdate = true;
      }
    }

    /**
     * Blends terrain vertex colors for Monsoon wetness and Winter snow coverage.
     */
    setWeatherTint(wetness, snow) {
      this.wetness = Math.max(0, Math.min(1, wetness || 0));
      this.snow = Math.max(0, Math.min(1, snow || 0));
      this.weatherTrackMultiplier = 1.0 + Math.max(this.wetness * 0.85, this.snow * 0.65);

      const colAttr = this.geometry.attributes.color;
      const count = colAttr.count;
      for (let i = 0; i < count; i++) {
        this._applyVertexColor(i, colAttr);
      }
      colAttr.needsUpdate = true;
    }

    _applyVertexColor(idx, colAttr) {
      const cIdx = idx * 3;
      let r = this.baseColors[cIdx];
      let g = this.baseColors[cIdx + 1];
      let b = this.baseColors[cIdx + 2];

      // Monsoon wetness darkens & saturates soil/grass
      if (this.wetness > 0) {
        const wetFactor = 1 - this.wetness * 0.34;
        r *= wetFactor;
        g *= wetFactor * 1.04;
        b *= wetFactor * 1.06;
      }

      // Winter snow coverage
      if (this.snow > 0) {
        r = r + (0.88 - r) * this.snow;
        g = g + (0.93 - g) * this.snow;
        b = b + (0.98 - b) * this.snow;
      }

      // Tire mud/rut darkening
      const mud = this.mudWeights[idx];
      if (mud > 0) {
        const mudR = this.snow > 0.4 ? 0.52 : 0.24;
        const mudG = this.snow > 0.4 ? 0.56 : 0.19;
        const mudB = this.snow > 0.4 ? 0.62 : 0.13;
        r = r + (mudR - r) * mud;
        g = g + (mudG - g) * mud;
        b = b + (mudB - b) * mud;
      }

      // Explosion scorch
      const scorch = this.scorchWeights[idx];
      if (scorch > 0) {
        r = r + (0.09 - r) * scorch;
        g = g + (0.08 - g) * scorch;
        b = b + (0.08 - b) * scorch;
      }

      colAttr.setXYZ(idx, r, g, b);
    }

    getHeightAt(x, z) {
      // Smoothly follow the raised 3D highway bridge deck over the river canal (z = 90..120)
      if (Math.abs(x) <= 9.2 && z >= 90 && z <= 120) {
        const t = (z - 90) / 30;
        return 0.12 + Math.sin(t * Math.PI) * 0.95;
      }

      const halfW = this.width * 0.5;
      const halfD = this.depth * 0.5;
      const u = (x + halfW) / this.width;
      const v = (halfD - (this.centerZ - z)) / this.depth;
      if (u < 0 || u > 1 || v < 0 || v > 1) return 0;

      const col = Math.min(this.segX, Math.max(0, Math.round(u * this.segX)));
      const row = Math.min(this.segZ, Math.max(0, Math.round(v * this.segZ)));
      return this.geometry.attributes.position.getZ(row * this.cols + col);
    }
  }

  function createSafehouse(scene, spec, materials, volumetrics) {
    const THREE = getTHREE();
    const g = new THREE.Group();
    g.position.set(spec.x, 0, spec.z);

    const wallMat = new THREE.MeshStandardMaterial({
      color: spec.wallColor,
      roughness: 0.78,
      map: materials.brick.map || null
    });
    const roofMat = new THREE.MeshStandardMaterial({
      color: spec.roofColor,
      roughness: 0.65
    });
    const trimMat = new THREE.MeshStandardMaterial({ color: 0xe2e8f0, roughness: 0.5 });
    const winMat = new THREE.MeshStandardMaterial({
      color: 0xfef08a,
      emissive: 0xf59e0b,
      emissiveIntensity: 0.85,
      roughness: 0.2
    });
    const garageFloorMat = resolveMaterial(materials, 'concrete', 0x475569, 0.85, 0.05);

    const w = spec.width || 10;
    const h = spec.height || 5.2;
    const d = spec.depth || 9;

    // Main house body
    const body = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), wallMat);
    body.position.set(0, h * 0.5, 0);
    body.castShadow = true;
    body.receiveShadow = true;
    g.add(body);

    // Pitched roof
    const roof = new THREE.Mesh(new THREE.ConeGeometry(Math.max(w, d) * 0.78, 3.2, 4), roofMat);
    roof.position.set(0, h + 1.55, 0);
    roof.rotation.y = Math.PI * 0.25;
    roof.castShadow = true;
    g.add(roof);

    // Porch + front door facing highway
    const faceDir = spec.x < 0 ? 1 : -1;
    const porch = new THREE.Mesh(new THREE.BoxGeometry(3.2, 0.35, 5.2), trimMat);
    porch.position.set(faceDir * (w * 0.5 + 1.4), 0.18, 0);
    porch.receiveShadow = true;
    g.add(porch);

    const awning = new THREE.Mesh(new THREE.BoxGeometry(3.0, 0.25, 5.2), roofMat);
    awning.position.set(faceDir * (w * 0.5 + 1.3), 3.1, 0);
    awning.castShadow = true;
    g.add(awning);

    const door = new THREE.Mesh(
      new THREE.BoxGeometry(0.25, 2.4, 1.4),
      new THREE.MeshStandardMaterial({ color: 0x451a03, roughness: 0.6 })
    );
    door.position.set(faceDir * (w * 0.5 + 0.05), 1.35, 0);
    g.add(door);

    // Glowing windows
    [-2.4, 2.4].forEach((wz) => {
      const win = new THREE.Mesh(new THREE.BoxGeometry(0.2, 1.3, 1.5), winMat);
      win.position.set(faceDir * (w * 0.5 + 0.06), h * 0.58, wz);
      g.add(win);
    });

    // Garage bay attached to the side
    const garageW = 5.4;
    const garageH = 3.6;
    const garageD = 6.4;
    const garageZ = d * 0.5 + garageD * 0.5 - 0.5;
    const garageBody = new THREE.Mesh(new THREE.BoxGeometry(garageW, garageH, garageD), wallMat);
    garageBody.position.set(faceDir * 0.6, garageH * 0.5, garageZ);
    garageBody.castShadow = true;
    garageBody.receiveShadow = true;
    g.add(garageBody);

    const garageDoor = new THREE.Mesh(
      new THREE.BoxGeometry(0.25, 2.6, 4.2),
      new THREE.MeshStandardMaterial({ color: 0x94a3b8, metalness: 0.45, roughness: 0.4 })
    );
    garageDoor.position.set(faceDir * (0.6 + garageW * 0.5 + 0.05), 1.35, garageZ);
    g.add(garageDoor);

    const pad = new THREE.Mesh(new THREE.BoxGeometry(5.5, 0.12, 5.2), garageFloorMat);
    pad.position.set(faceDir * (0.6 + garageW * 0.5 + 2.8), 0.06, garageZ);
    pad.receiveShadow = true;
    g.add(pad);

    // Warm porch light cone
    const porchCone = makeVolumetricCone(volumetrics, 0xfde68a, 1.8, 3.2, 0.65);
    porchCone.position.set(faceDir * (w * 0.5 + 1.5), 3.0, 0);
    g.add(porchCone);

    scene.add(g);

    return {
      id: spec.id,
      name: spec.name,
      city: spec.city,
      position: new THREE.Vector3(spec.x, 0, spec.z),
      entryPos: new THREE.Vector3(spec.x + faceDir * (w * 0.5 + 2.2), 0, spec.z),
      garagePos: new THREE.Vector3(spec.x + faceDir * (0.6 + garageW * 0.5 + 2.8), 0, spec.z + garageZ),
      group: g
    };
  }

  /**
   * Builds the 3 connected cities, highway, safehouses, landmarks, toll gates, traffic signals, and pickups.
   */
  function buildWorld(scene, pbrMaterials, volumetrics) {
    const THREE = getTHREE();

    const materials = {
      asphalt: resolveMaterial(pbrMaterials, 'asphalt', 0x1e293b, 0.72, 0.05),
      concrete: resolveMaterial(pbrMaterials, 'concrete', 0x64748b, 0.85, 0.05),
      brick: resolveMaterial(pbrMaterials, 'brick', 0x92400e, 0.82, 0.04),
      dirt: resolveMaterial(pbrMaterials, 'dirt', 0x6b533b, 0.92, 0.02),
      grass: resolveMaterial(pbrMaterials, 'grass', 0x3b5e2b, 0.92, 0.02),
      metal: resolveMaterial(pbrMaterials, 'metal', 0x475569, 0.38, 0.65)
    };

    const terrain = new TerrainDeformation(scene, materials);

    // 1. Multi-lane Asphalt Highway (split around River Canal Bridge at z = 90..120) + Cross-Streets
    const roadSegments = [
      { zStart: -155, zEnd: 90 },
      { zStart: 120, zEnd: 275 }
    ];
    roadSegments.forEach((seg) => {
      const len = seg.zEnd - seg.zStart;
      const midZ = (seg.zStart + seg.zEnd) * 0.5;
      const roadMesh = new THREE.Mesh(new THREE.BoxGeometry(16, 0.16, len), materials.asphalt);
      roadMesh.position.set(0, 0.06, midZ);
      roadMesh.receiveShadow = true;
      scene.add(roadMesh);

      [-9.5, 9.5].forEach((sx) => {
        const sidewalk = new THREE.Mesh(new THREE.BoxGeometry(3.0, 0.24, len), materials.concrete);
        sidewalk.position.set(sx, 0.11, midZ);
        sidewalk.receiveShadow = true;
        scene.add(sidewalk);
      });
    });

    const crossStreetZs = [-75, 55, 155, 205];
    crossStreetZs.forEach((cz) => {
      const cross = new THREE.Mesh(new THREE.BoxGeometry(104, 0.15, 10), materials.asphalt);
      cross.position.set(0, 0.055, cz);
      cross.receiveShadow = true;
      scene.add(cross);
    });

    // 1b. Scenic River Canal Embankments & 3D Cable-Stayed Highway Bridge (z = 90..120, canal water at z = 94..116)
    const waterBounds = {
      x: 0,
      z: 105,
      width: 320,
      depth: 22,
      y: -0.65,
      minX: -160,
      maxX: 160,
      minZ: 94,
      maxZ: 116
    };
    const bridgeCenter = new THREE.Vector3(0, 1.07, 105);

    // Canal stone/concrete retaining walls on North & South banks (leaving opening under bridge)
    [-160, 160].forEach(() => {}); // noop clarity
    [93.6, 116.4].forEach((wallZ) => {
      [-85, 85].forEach((wx) => {
        const wall = new THREE.Mesh(new THREE.BoxGeometry(148, 2.6, 1.2), materials.concrete);
        wall.position.set(wx, -0.8, wallZ);
        wall.receiveShadow = true;
        wall.castShadow = true;
        scene.add(wall);
      });
    });

    // Bridge Group (deck segments matching terrain.getHeightAt arch, piers, pylons, cables, railings)
    const bridgeGroup = new THREE.Group();
    const bridgeSegs = 12;
    const bridgeLen = 30;
    const segLen = bridgeLen / bridgeSegs;
    const pylonMat = new THREE.MeshStandardMaterial({ color: 0xe2e8f0, roughness: 0.45, metalness: 0.25 });
    const cableMat = new THREE.MeshStandardMaterial({ color: 0x94a3b8, roughness: 0.35, metalness: 0.7 });
    const bridgeBeaconMat = new THREE.MeshBasicMaterial({ color: 0x38bdf8 });

    for (let i = 0; i < bridgeSegs; i++) {
      const z0 = 90 + i * segLen;
      const z1 = z0 + segLen;
      const zMid = (z0 + z1) * 0.5;
      const t0 = (z0 - 90) / bridgeLen;
      const t1 = (z1 - 90) / bridgeLen;
      const y0 = 0.12 + Math.sin(t0 * Math.PI) * 0.95;
      const y1 = 0.12 + Math.sin(t1 * Math.PI) * 0.95;
      const yMid = (y0 + y1) * 0.5;
      const slope = Math.atan2(y1 - y0, segLen);

      const deck = new THREE.Mesh(new THREE.BoxGeometry(16, 0.36, segLen + 0.15), materials.asphalt);
      deck.position.set(0, yMid - 0.12, zMid);
      deck.rotation.x = -slope;
      deck.castShadow = true;
      deck.receiveShadow = true;
      bridgeGroup.add(deck);

      [-9.0, 9.0].forEach((rx) => {
        const curb = new THREE.Mesh(new THREE.BoxGeometry(2.0, 0.42, segLen + 0.15), materials.concrete);
        curb.position.set(rx, yMid - 0.08, zMid);
        curb.rotation.x = -slope;
        curb.castShadow = true;
        curb.receiveShadow = true;
        bridgeGroup.add(curb);

        const rail = new THREE.Mesh(new THREE.BoxGeometry(0.24, 0.95, segLen + 0.12), pylonMat);
        rail.position.set(rx * 1.08, yMid + 0.5, zMid);
        rail.rotation.x = -slope;
        rail.castShadow = true;
        bridgeGroup.add(rail);
      });
    }

    // Bridge Piers in riverbed
    [-6.5, 6.5].forEach((px) => {
      [97, 113].forEach((pz) => {
        const pier = new THREE.Mesh(new THREE.CylinderGeometry(0.75, 0.95, 3.6, 10), materials.concrete);
        pier.position.set(px, -1.1, pz);
        pier.castShadow = true;
        pier.receiveShadow = true;
        bridgeGroup.add(pier);
      });
    });

    // Twin Cable-Stayed Pylons at z = 105 + Stay Cables + Beacon Lights
    [-9.8, 9.8].forEach((px) => {
      const pylon = new THREE.Mesh(new THREE.BoxGeometry(1.1, 13.5, 1.4), pylonMat);
      pylon.position.set(px, 6.8, 105);
      pylon.castShadow = true;
      bridgeGroup.add(pylon);

      const beacon = new THREE.Mesh(new THREE.SphereGeometry(0.35, 8, 8), bridgeBeaconMat);
      beacon.position.set(px, 13.8, 105);
      bridgeGroup.add(beacon);

      [-11, -6, 6, 11].forEach((dz) => {
        const anchorZ = 105 + dz;
        const t = (anchorZ - 90) / bridgeLen;
        const anchorY = 0.25 + Math.sin(t * Math.PI) * 0.95;
        const topPos = new THREE.Vector3(px, 12.6, 105);
        const botPos = new THREE.Vector3(px, anchorY, anchorZ);
        const cableVec = new THREE.Vector3().subVectors(botPos, topPos);
        const cableLen = cableVec.length();
        const cable = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.05, cableLen, 6), cableMat);
        cable.position.copy(topPos).addScaledVector(cableVec, 0.5);
        cable.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), cableVec.normalize());
        bridgeGroup.add(cable);
      });
    });
    scene.add(bridgeGroup);

    // Dashed Yellow Center Lane Markings & Crosswalks
    const yellowLineMat = new THREE.MeshBasicMaterial({ color: 0xfacc15 });
    const whiteLineMat = new THREE.MeshBasicMaterial({ color: 0xf8fafc });
    for (let z = -148; z <= 268; z += 8) {
      if (z >= 90 && z <= 120) continue;
      const centerDash = new THREE.Mesh(new THREE.BoxGeometry(0.28, 0.02, 4.2), yellowLineMat);
      centerDash.position.set(0, 0.15, z);
      scene.add(centerDash);

      [-4, 4].forEach((lx) => {
        const laneDash = new THREE.Mesh(new THREE.BoxGeometry(0.18, 0.02, 3.0), whiteLineMat);
        laneDash.position.set(lx, 0.15, z);
        scene.add(laneDash);
      });
    }

    // Crosswalks at city intersections
    crossStreetZs.forEach((cz) => {
      for (let x = -6; x <= 6; x += 1.6) {
        const stripeN = new THREE.Mesh(new THREE.BoxGeometry(0.7, 0.02, 2.2), whiteLineMat);
        stripeN.position.set(x, 0.15, cz + 5.6);
        const stripeS = stripeN.clone();
        stripeS.position.z = cz - 5.6;
        scene.add(stripeN, stripeS);
      }
    });

    // Highway Guardrails on inter-city stretches
    const railMat = new THREE.MeshStandardMaterial({ color: 0xcbd5e1, metalness: 0.6, roughness: 0.35 });
    const railSegments = [
      [-140, -85],
      [-65, -8],
      [8, 45],
      [65, 112],
      [128, 147]
    ];
    railSegments.forEach(([zA, zB]) => {
      const len = zB - zA;
      const midZ = (zA + zB) * 0.5;
      [-8.15, 8.15].forEach((rx) => {
        const rail = new THREE.Mesh(new THREE.BoxGeometry(0.2, 0.55, len), railMat);
        rail.position.set(rx, 0.55, midZ);
        rail.castShadow = true;
        scene.add(rail);
      });
    });

    // Volumetric Streetlamps along the highway
    const streetLamps = [];
    const poleMat = new THREE.MeshStandardMaterial({ color: 0x1e293b, metalness: 0.7, roughness: 0.3 });
    const bulbMat = new THREE.MeshBasicMaterial({ color: 0xfef3c7 });
    for (let z = -120; z <= 250; z += 28) {
      [-10.2, 10.2].forEach((lx) => {
        const lampGroup = new THREE.Group();
        lampGroup.position.set(lx, 0, z);

        const pole = new THREE.Mesh(new THREE.CylinderGeometry(0.12, 0.16, 6.8, 8), poleMat);
        pole.position.y = 3.4;
        pole.castShadow = true;
        lampGroup.add(pole);

        const armDir = lx < 0 ? 1 : -1;
        const arm = new THREE.Mesh(new THREE.BoxGeometry(1.8, 0.14, 0.14), poleMat);
        arm.position.set(armDir * 0.85, 6.7, 0);
        lampGroup.add(arm);

        const bulb = new THREE.Mesh(new THREE.SphereGeometry(0.24, 8, 8), bulbMat);
        bulb.position.set(armDir * 1.65, 6.55, 0);
        lampGroup.add(bulb);

        const cone = makeVolumetricCone(volumetrics, 0xfef3c7, 2.4, 6.4, 0.85);
        cone.position.set(armDir * 1.65, 6.5, 0);
        lampGroup.add(cone);

        scene.add(lampGroup);
        streetLamps.push({ group: lampGroup, cone, bulb });
      });
    }

    // 2. 3 Detailed 3D Safehouses
    const safehouses = [
      createSafehouse(
        scene,
        {
          id: 'safehouse_gavn',
          name: 'Small Town Starter Home',
          city: 'SmallTown',
          x: -18,
          z: -75,
          width: 9.5,
          height: 4.8,
          depth: 8.5,
          wallColor: 0x15803d,
          roofColor: 0x7c2d12
        },
        materials,
        volumetrics
      ),
      createSafehouse(
        scene,
        {
          id: 'safehouse_midtier',
          name: 'Mid-Tier Apartment',
          city: 'MidTierCity',
          x: 20,
          z: 55,
          width: 11,
          height: 7.2,
          depth: 9.5,
          wallColor: 0x334155,
          roofColor: 0x0f172a
        },
        materials,
        volumetrics
      ),
      createSafehouse(
        scene,
        {
          id: 'safehouse_galaxy',
          name: 'Galaxy City Luxury Villa',
          city: 'GalaxyCity',
          x: -22,
          z: 195,
          width: 13,
          height: 6.4,
          depth: 11,
          wallColor: 0xf1f5f9,
          roofColor: 0x0284c7
        },
        materials,
        volumetrics
      )
    ];

    // 3. Landmarks
    // Small Town Market & Gas Station
    const gasGroup = new THREE.Group();
    gasGroup.position.set(20, 0, -62);
    const market = new THREE.Mesh(new THREE.BoxGeometry(9, 4.4, 7), materials.brick);
    market.position.set(3, 2.2, 0);
    market.castShadow = true;
    market.receiveShadow = true;
    const canopy = new THREE.Mesh(
      new THREE.BoxGeometry(7, 0.5, 9),
      new THREE.MeshStandardMaterial({ color: 0xdc2626, roughness: 0.45 })
    );
    canopy.position.set(-4.5, 4.2, 0);
    canopy.castShadow = true;
    gasGroup.add(market, canopy);
    [-2, 2].forEach((pz) => {
      const pump = new THREE.Mesh(
        new THREE.BoxGeometry(0.9, 1.8, 0.9),
        new THREE.MeshStandardMaterial({ color: 0xfacc15, roughness: 0.4 })
      );
      pump.position.set(-4.5, 0.9, pz);
      gasGroup.add(pump);
    });
    scene.add(gasGroup);

    // Mid-Tier Checkpoint Plaza
    const plaza = new THREE.Mesh(new THREE.BoxGeometry(28, 0.18, 18), materials.concrete);
    plaza.position.set(-22, 0.08, 35);
    plaza.receiveShadow = true;
    scene.add(plaza);

    // London Clock Tower in Galaxy City
    const clockTower = new THREE.Group();
    clockTower.position.set(-22, 0, 155);
    const towerBase = new THREE.Mesh(new THREE.BoxGeometry(6.5, 26, 6.5), materials.brick);
    towerBase.position.y = 13;
    towerBase.castShadow = true;
    towerBase.receiveShadow = true;
    const spire = new THREE.Mesh(
      new THREE.ConeGeometry(4.4, 9, 4),
      new THREE.MeshStandardMaterial({ color: 0x1e293b, metalness: 0.4, roughness: 0.4 })
    );
    spire.position.y = 30.5;
    spire.rotation.y = Math.PI * 0.25;
    const clockFaceMat = new THREE.MeshBasicMaterial({ color: 0xfef08a });
    const clockFace = new THREE.Mesh(new THREE.BoxGeometry(6.7, 3.6, 3.6), clockFaceMat);
    clockFace.position.y = 22.5;
    const clockFaceZ = new THREE.Mesh(new THREE.BoxGeometry(3.6, 3.6, 6.7), clockFaceMat);
    clockFaceZ.position.y = 22.5;
    clockTower.add(towerBase, spire, clockFace, clockFaceZ);
    scene.add(clockTower);

    // Police Station in Galaxy City
    const policeStation = new THREE.Group();
    policeStation.position.set(22, 0, 145);
    const psBody = new THREE.Mesh(new THREE.BoxGeometry(12, 7.5, 10), materials.concrete);
    psBody.position.y = 3.75;
    psBody.castShadow = true;
    psBody.receiveShadow = true;
    const psBanner = new THREE.Mesh(
      new THREE.BoxGeometry(0.4, 1.4, 7),
      new THREE.MeshStandardMaterial({ color: 0x2563eb, emissive: 0x1d4ed8, emissiveIntensity: 0.8 })
    );
    psBanner.position.set(-6.1, 6.2, 0);
    policeStation.add(psBody, psBanner);
    scene.add(policeStation);

    // Galaxy Jail
    const jailPos = new THREE.Vector3(-24, 0, 235);
    const jailGroup = new THREE.Group();
    jailGroup.position.copy(jailPos);
    const jailBuilding = new THREE.Mesh(new THREE.BoxGeometry(14, 8, 12), materials.concrete);
    jailBuilding.position.y = 4;
    jailBuilding.castShadow = true;
    jailBuilding.receiveShadow = true;
    const jailSign = new THREE.Mesh(
      new THREE.BoxGeometry(0.4, 1.4, 6),
      new THREE.MeshStandardMaterial({ color: 0xef4444, emissive: 0x991b1b, emissiveIntensity: 0.7 })
    );
    jailSign.position.set(7.1, 6.6, 0);
    jailGroup.add(jailBuilding, jailSign);
    scene.add(jailGroup);

    // Robin Mafia Mansion (Robin HQ)
    const robinHQ = new THREE.Vector3(20, 0, 215);
    const robinGroup = new THREE.Group();
    robinGroup.position.copy(robinHQ);
    const mansionBody = new THREE.Mesh(
      new THREE.BoxGeometry(15, 9, 13),
      new THREE.MeshStandardMaterial({ color: 0x311042, roughness: 0.55, metalness: 0.2 })
    );
    mansionBody.position.y = 4.5;
    mansionBody.castShadow = true;
    mansionBody.receiveShadow = true;
    const neonTrim = new THREE.Mesh(
      new THREE.BoxGeometry(15.4, 0.5, 13.4),
      new THREE.MeshStandardMaterial({ color: 0xa855f7, emissive: 0x7e22ce, emissiveIntensity: 1.1 })
    );
    neonTrim.position.y = 9.1;
    const robinBeacon = new THREE.Mesh(
      new THREE.CylinderGeometry(1.4, 1.4, 12, 12),
      new THREE.MeshStandardMaterial({ color: 0xc084fc, emissive: 0x6b21a8, emissiveIntensity: 0.9 })
    );
    robinBeacon.position.set(-8.5, 6, 0);
    robinGroup.add(mansionBody, neonTrim, robinBeacon);
    scene.add(robinGroup);

    // 4. City Buildings across Small Town, Mid-Tier City, and Galaxy City
    const addCityBuildings = (zStart, zEnd, count, minH, maxH, mat, accentHex) => {
      const accentMat = new THREE.MeshStandardMaterial({
        color: accentHex,
        emissive: accentHex,
        emissiveIntensity: 0.35,
        roughness: 0.3
      });
      for (let i = 0; i < count; i++) {
        const side = i % 2 === 0 ? -1 : 1;
        const laneOffset = 34 + (i % 3) * 14;
        const z = zStart + ((i + 0.5) / count) * (zEnd - zStart);
        // Avoid cross-streets and river canal
        if (crossStreetZs.some((cz) => Math.abs(z - cz) < 9)) continue;
        if (Math.abs(z - 105) < 16) continue;

        const w = 8 + (i % 4) * 2.5;
        const d = 8 + ((i + 2) % 3) * 2.5;
        const h = minH + ((i * 7) % Math.max(2, maxH - minH));

        const b = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), mat);
        b.position.set(side * laneOffset, h * 0.5, z);
        b.castShadow = true;
        b.receiveShadow = true;
        scene.add(b);

        if (h >= 18) {
          const crown = new THREE.Mesh(new THREE.BoxGeometry(w + 0.3, 0.6, d + 0.3), accentMat);
          crown.position.set(side * laneOffset, h - 0.5, z);
          scene.add(crown);
        }
      }
    };

    addCityBuildings(-115, -12, 16, 4.5, 9, materials.brick, 0xf59e0b);
    addCityBuildings(12, 108, 18, 8, 20, materials.concrete, 0x38bdf8);
    addCityBuildings(132, 248, 26, 16, 44, materials.metal, 0x22d3ee);

    // 5. 2 Toll Border Gates (z = 0 and z = 120)
    const tollGates = [];
    const gateOrangeMat = new THREE.MeshStandardMaterial({
      color: 0xf97316,
      emissive: 0x7c2d12,
      emissiveIntensity: 0.45,
      roughness: 0.4
    });
    const barrierMat = new THREE.MeshStandardMaterial({
      color: 0xef4444,
      emissive: 0x450a0a,
      roughness: 0.4
    });

    [0, 120].forEach((gz, idx) => {
      const gateGroup = new THREE.Group();
      gateGroup.position.set(0, 0, gz);

      [-9.8, 9.8].forEach((bx) => {
        const booth = new THREE.Mesh(new THREE.BoxGeometry(2.6, 3.6, 4.2), materials.concrete);
        booth.position.set(bx, 1.8, 0);
        booth.castShadow = true;
        booth.receiveShadow = true;
        gateGroup.add(booth);
      });

      const arch = new THREE.Mesh(new THREE.BoxGeometry(22, 1.4, 2.6), gateOrangeMat);
      arch.position.set(0, 5.8, 0);
      arch.castShadow = true;
      gateGroup.add(arch);

      const barrierArm = new THREE.Mesh(new THREE.BoxGeometry(15.2, 0.24, 0.24), barrierMat);
      barrierArm.position.set(0, 1.2, 0);
      gateGroup.add(barrierArm);

      scene.add(gateGroup);
      tollGates.push({
        id: 'toll_gate_' + (idx + 1),
        z: gz,
        position: new THREE.Vector3(0, 0, gz),
        tollCost: 50,
        barrierArm: barrierArm,
        group: gateGroup
      });
    });

    // 6. Traffic Signals in Galaxy City (z = 155 and z = 205)
    const trafficSignals = [];
    [155, 205].forEach((tz) => {
      const sigGroup = new THREE.Group();
      sigGroup.position.set(9.2, 0, tz);

      const pole = new THREE.Mesh(new THREE.BoxGeometry(0.42, 6.2, 0.42), poleMat);
      pole.position.y = 3.1;
      pole.castShadow = true;
      const box = new THREE.Mesh(
        new THREE.BoxGeometry(1.1, 2.2, 0.9),
        new THREE.MeshStandardMaterial({ color: 0x0f172a, roughness: 0.5 })
      );
      box.position.set(-0.6, 5.6, 0);

      const redLamp = new THREE.Mesh(
        new THREE.SphereGeometry(0.32, 10, 10),
        new THREE.MeshBasicMaterial({ color: 0x450a0a })
      );
      redLamp.position.set(-0.6, 6.1, -0.42);

      const greenLamp = new THREE.Mesh(
        new THREE.SphereGeometry(0.34, 10, 10),
        new THREE.MeshBasicMaterial({ color: 0x22c55e })
      );
      greenLamp.position.set(-0.6, 5.1, -0.42);

      sigGroup.add(pole, box, redLamp, greenLamp);
      scene.add(sigGroup);

      trafficSignals.push({
        z: tz,
        position: new THREE.Vector3(9.2, 0, tz),
        mesh: greenLamp,
        redLamp: redLamp,
        greenLamp: greenLamp,
        isRed: false,
        setRed: function (red) {
          this.isRed = !!red;
          this.redLamp.material.color.setHex(red ? 0xef4444 : 0x450a0a);
          this.greenLamp.material.color.setHex(red ? 0x052e16 : 0x22c55e);
        }
      });
    });

    // 7. 3 Drug Bag Pickups in Small Town
    const drugBags = [];
    const bagMat = new THREE.MeshStandardMaterial({
      color: 0xfacc15,
      emissive: 0x854d0e,
      emissiveIntensity: 0.75,
      roughness: 0.35
    });
    [
      [-12, -45],
      [14, -60],
      [-14, -95]
    ].forEach(([bx, bz], idx) => {
      const bagMesh = new THREE.Mesh(new THREE.BoxGeometry(1.35, 1.0, 1.35), bagMat);
      bagMesh.position.set(bx, 0.85, bz);
      bagMesh.castShadow = true;
      scene.add(bagMesh);
      drugBags.push({
        id: 'drug_bag_' + (idx + 1),
        position: bagMesh.position,
        mesh: bagMesh,
        collected: false
      });
    });

    // 8. Road & Sidewalk Waypoints for Traffic and Pedestrian AI
    const roadWaypoints = [];
    for (let z = -140; z <= 250; z += 30) {
      roadWaypoints.push({ x: 4.0, z: z, laneDir: 1 });
      roadWaypoints.push({ x: -4.0, z: z, laneDir: -1 });
    }

    const sidewalkWaypoints = [];
    for (let z = -130; z <= 245; z += 25) {
      sidewalkWaypoints.push({ x: 10.2, z: z });
      sidewalkWaypoints.push({ x: -10.2, z: z });
    }

    return {
      terrain,
      safehouses,
      drugBags,
      robinHQ,
      jailPos,
      trafficSignals,
      tollGates,
      roadWaypoints,
      sidewalkWaypoints,
      streetLamps,
      waterBounds,
      bridgeCenter
    };
  }

  HurricaneWeb.World = {
    TerrainDeformation,
    buildWorld
  };
})(window);
