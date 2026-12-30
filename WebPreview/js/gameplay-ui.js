(function (window) {
  'use strict';

  const THREE = window.THREE;
  const HW = window.HurricaneWeb || {};
  const {
    ProceduralPBR,
    ProceduralHDRISky,
    CinematicPostAndVolumetrics,
    EnvironmentMap,
    PlanarReflection,
    WaterShader
  } = HW.Graphics || {};
  const { TerrainDeformation, buildWorld } = HW.World || {};
  const {
    createHumanoidCharacter,
    animateHumanoid,
    attachWeaponVisuals,
    createVehicle,
    updateVehicleSuspension,
    updateTrafficCar,
    getWeatherGrip,
    createPedestrian,
    updatePedestrians,
    alertPedestriansToDanger,
    damagePedestrian
  } = HW.Entities || {};
  const { ParticleSimulation, ProceduralAudio } = HW.VfxAudio || {};

  const SAVE_KEY = 'hurricane_webgl_v2_save';
  const WEAPON_CATALOG = {
    Pistol: { price: 0, damage: 34, cooldown: 0.24, range: 65, isExplosive: false },
    'Machine Gun': { price: 1200, damage: 22, cooldown: 0.09, range: 72, isExplosive: false },
    Grenade: { price: 600, damage: 110, cooldown: 0.65, range: 26, isExplosive: true, radius: 6.5 },
    'Rocket Launcher': { price: 4500, damage: 160, cooldown: 0.95, range: 95, isExplosive: true, radius: 9.0 }
  };

  const SAFEHOUSE_PRICES = {
    safehouse_gavn: 0,
    safehouse_midtier: 8000,
    safehouse_galaxy: 25000
  };

  let state = {
    name: 'GUEST_4836',
    cash: 2000,
    health: 100,
    hasPhone: false,
    phoneNumber: '',
    hasPassport: false,
    hasVpn: false,
    weapons: ['Pistol'],
    currentWeaponIdx: 0,
    wanted: 0,
    city: 'Small Town (Gavn)',
    weather: 'summer',
    autoWeather: false,
    ultraPt: false,
    bagsCollected: 0,
    bagsDelivered: 0,
    inCar: false,
    jailedUntil: 0,
    ownedSafehouses: ['safehouse_gavn'],
    muted: false,
    gps: null // { x, z, label }
  };

  function saveState() {
    try { localStorage.setItem(SAVE_KEY, JSON.stringify(state)); } catch (e) {}
  }

  function loadState() {
    try {
      const raw = localStorage.getItem(SAVE_KEY);
      if (raw) state = { ...state, ...JSON.parse(raw) };
    } catch (e) {}
  }

  loadState();

  let toastTimer = null;
  function showToast(msg) {
    const el = document.getElementById('toast');
    if (!el) return;
    el.textContent = msg;
    el.classList.add('show');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => el.classList.remove('show'), 2600);
  }

  // --- RUNTIME REFERENCES ---
  let scene, camera, renderer, sunLight;
  let pbr, sky, volumetrics, world, vfx, audio;
  let planarRef = null, waterMesh = null;
  let playerRig, weaponVisuals;
  let activeCar = null;
  let cars = [], police = [], pedestrians = [], projectiles = [];
  let keys = {}, joyVec = { x: 0, y: 0 }, touchFiring = false;
  let touchMode = ('ontouchstart' in window) || navigator.maxTouchPoints > 0;
  let worldMapOpen = false;
  let initialized = false;
  let lastTime = performance.now();
  let fireCooldown = 0;
  let signalTimer = 0;
  let signalRed = false;
  let autoWeatherTimer = 0;
  let lightningTimer = 9;
  let lightningFlash = 0;
  let currentWetness = 0;
  let currentSnow = 0;
  let currentFogDensity = 0.0022;
  let targetWetness = 0;
  let targetSnow = 0;
  let targetFogDensity = 0.0022;
  let trackTimer = 0;
  let sprayTimer = 0;
  let tollPaidCooldown = 0;
  let redLightCooldown = 0;

  function cityNameFromZ(z) {
    if (z < 0) return 'Small Town (Gavn)';
    if (z < 120) return 'Mid-Tier City';
    return 'Galaxy City';
  }

  function initThreeWorld() {
    if (initialized) return;
    initialized = true;

    scene = new THREE.Scene();
    scene.fog = new THREE.FogExp2(0xc8dcf0, 0.0022);

    camera = new THREE.PerspectiveCamera(62, window.innerWidth / window.innerHeight, 0.1, 650);
    renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' });
    renderer.setSize(window.innerWidth, window.innerHeight);
    renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
    renderer.shadowMap.enabled = true;
    document.body.appendChild(renderer.domElement);

    const hemi = new THREE.HemisphereLight(0xbfe0ff, 0x3b382f, 0.55);
    scene.add(hemi);

    sunLight = new THREE.DirectionalLight(0xfff5e0, 1.4);
    sunLight.position.set(55, 85, -40);
    sunLight.castShadow = true;
    sunLight.shadow.mapSize.set(2048, 2048);
    sunLight.shadow.camera.near = 10;
    sunLight.shadow.camera.far = 260;
    sunLight.shadow.camera.left = -95;
    sunLight.shadow.camera.right = 95;
    sunLight.shadow.camera.top = 95;
    sunLight.shadow.camera.bottom = -95;
    sunLight.shadow.bias = -0.0005;
    scene.add(sunLight);

    // 1. Graphics: PBR, HDRI Sky, Post-Processing & Volumetrics
    pbr = ProceduralPBR.generateAll();
    sky = ProceduralHDRISky.create(scene, sunLight);
    volumetrics = CinematicPostAndVolumetrics.create(renderer, scene);

    // Add 3 atmospheric sun shafts
    [[-28, -40], [32, 45], [-26, 170]].forEach(([sx, sz]) => {
      const shaft = volumetrics.createVolumetricBeam(0xfff3d1, 14, 52, 0.12);
      shaft.position.set(sx, 26, sz);
      shaft.rotation.z = -0.25;
      scene.add(shaft);
    });

    // 2. World & Deformable Terrain
    world = buildWorld(scene, pbr.materials, volumetrics);

    // 2b. Planar Reflection & Animated Water Canal
    if (world && world.waterBounds && PlanarReflection && WaterShader) {
      planarRef = PlanarReflection.createPlanarReflection(512, 512, world.waterBounds.y);
      waterMesh = WaterShader.createWaterMesh(world.waterBounds.width, world.waterBounds.depth, world.waterBounds.y, planarRef);
      waterMesh.position.set(world.waterBounds.x, world.waterBounds.y, world.waterBounds.z);
      scene.add(waterMesh);
    }

    // 3. VFX & Procedural Audio
    vfx = new ParticleSimulation(scene);
    audio = new ProceduralAudio();
    audio.setMuted(!!state.muted);

    // 4. Articulated Player Rig & 3D Weapon Visuals
    playerRig = createHumanoidCharacter({ shirtColor: 0x0284c7, pantsColor: 0x1e293b, skinColor: 0xf1c27d });
    playerRig.root.position.set(-14, 0, -70);
    scene.add(playerRig.root);
    weaponVisuals = attachWeaponVisuals(playerRig.rightHand);
    weaponVisuals.equipWeapon(state.weapons[state.currentWeaponIdx] || 'Pistol');

    // 5. Vehicles (Parked + NPC Traffic + Police)
    const carConfigs = [
      { type: 'sedan', x: -12, z: -66, hasNpcDriver: false },
      { type: 'sports', x: 14, z: -55, hasNpcDriver: false },
      { type: 'suv', x: 14, z: 55, hasNpcDriver: false },
      { type: 'sedan', x: 4, z: -90, hasNpcDriver: true, laneDir: 1 },
      { type: 'sports', x: -4, z: 30, hasNpcDriver: true, laneDir: -1 },
      { type: 'suv', x: 4, z: 95, hasNpcDriver: true, laneDir: 1 },
      { type: 'sedan', x: -4, z: 185, hasNpcDriver: true, laneDir: -1 },
      { type: 'police', x: 16, z: -30, hasNpcDriver: false, isPolice: true },
      { type: 'police', x: 16, z: 65, hasNpcDriver: false, isPolice: true },
      { type: 'police', x: 16, z: 155, hasNpcDriver: false, isPolice: true }
    ];

    carConfigs.forEach((cfg) => {
      const wps = cfg.hasNpcDriver
        ? world.roadWaypoints.filter((w) => w.laneDir === cfg.laneDir)
        : null;
      if (wps && cfg.laneDir < 0) wps.reverse();

      const car = createVehicle({
        type: cfg.type,
        hasNpcDriver: cfg.hasNpcDriver,
        waypoints: wps,
        volumetrics: volumetrics
      });
      car.root.position.set(cfg.x, 0, cfg.z);
      if (cfg.laneDir && cfg.laneDir < 0) car.root.rotation.y = Math.PI;
      car.isPolice = !!cfg.isPolice;
      scene.add(car.root);
      cars.push(car);
      if (car.isPolice) {
        police.push({ mesh: car.root, car: car });
      }
    });

    // 6. Articulated NPC Pedestrians
    const pedColors = [0xe11d48, 0x16a34a, 0xd97706, 0x7c3aed, 0x0891b2];
    for (let i = 0; i < 14; i++) {
      const wp = world.sidewalkWaypoints[i % world.sidewalkWaypoints.length];
      const ped = createPedestrian({
        shirtColor: pedColors[i % pedColors.length],
        position: new THREE.Vector3(wp.x + (Math.random() - 0.5) * 1.5, 0, wp.z + (Math.random() - 0.5) * 8)
      });
      scene.add(ped.rig.root);
      pedestrians.push(ped);
    }

    // Apply saved weather
    applyWeather(state.weather || 'summer', true);
    setupControls();
    updateHUD();
    window.addEventListener('resize', onResize);
    requestAnimationFrame(animate);
  }

  function onResize() {
    if (!camera || !renderer) return;
    camera.aspect = window.innerWidth / window.innerHeight;
    camera.updateProjectionMatrix();
    renderer.setSize(window.innerWidth, window.innerHeight);
  }

  // --- WEATHER & SEASONS ---
  function applyWeather(season, instant) {
    state.weather = season;
    saveState();

    if (season === 'winter') {
      targetWetness = 0.25; targetSnow = 1.0; targetFogDensity = 0.0085;
    } else if (season === 'monsoon') {
      targetWetness = 1.0; targetSnow = 0.0; targetFogDensity = 0.0155;
    } else {
      targetWetness = 0.0; targetSnow = 0.0; targetFogDensity = 0.0022;
    }

    if (instant) {
      currentWetness = targetWetness;
      currentSnow = targetSnow;
      currentFogDensity = targetFogDensity;
      if (pbr) pbr.applyWeatherToMaterials(currentWetness, currentSnow);
      if (world && world.terrain) world.terrain.setWeatherTint(currentWetness, currentSnow);
    }

    if (sky) sky.setSeason(season, sunLight);
    if (volumetrics) volumetrics.updateSeasonVolumetrics(season, targetFogDensity, 0);
    if (vfx) vfx.setWeather(season);
    if (EnvironmentMap && renderer && scene) {
      EnvironmentMap.updateEnvironmentMap(renderer, scene, scene);
    }

    // Highlight active weather button
    ['summer', 'winter', 'monsoon'].forEach((s) => {
      const btn = document.getElementById('btnWeather_' + s);
      if (btn) btn.classList.toggle('active-weather', s === season);
    });
    const autoBtn = document.getElementById('btnWeather_auto');
    if (autoBtn) autoBtn.classList.toggle('active-weather', !!state.autoWeather);
    const ptBtn = document.getElementById('btnUltraPT');
    if (ptBtn) ptBtn.classList.toggle('active-weather', !!state.ultraPt);
    if (volumetrics && typeof volumetrics.setPathTracingMode === 'function') {
      volumetrics.setPathTracingMode(!!state.ultraPt);
    }

    showToast('Weather: ' + season.toUpperCase() + (state.autoWeather ? ' (AUTO)' : ''));
    updateHUD();
  }

  window.setWeather = function (season) {
    if (audio) audio.playUiClick();
    state.autoWeather = false;
    applyWeather(season, false);
  };

  window.toggleAutoWeather = function () {
    if (audio) audio.playUiClick();
    state.autoWeather = !state.autoWeather;
    autoWeatherTimer = 0;
    const autoBtn = document.getElementById('btnWeather_auto');
    if (autoBtn) autoBtn.classList.toggle('active-weather', state.autoWeather);
    saveState();
    showToast('Auto Weather Cycle: ' + (state.autoWeather ? 'ON' : 'OFF'));
  };

  window.toggleUltraPT = function () {
    if (audio) audio.playUiClick();
    state.ultraPt = !state.ultraPt;
    if (volumetrics && typeof volumetrics.setPathTracingMode === 'function') {
      volumetrics.setPathTracingMode(state.ultraPt);
    }
    const ptBtn = document.getElementById('btnUltraPT');
    if (ptBtn) ptBtn.classList.toggle('active-weather', state.ultraPt);
    saveState();
    showToast('Ultra Path-Tracing GI: ' + (state.ultraPt ? 'ON' : 'OFF'));
  };

  function triggerMonsoonLightning() {
    lightningFlash = 1.0;
    if (sky) sky.triggerLightning(2.8);
    if (volumetrics) volumetrics.updateSeasonVolumetrics('monsoon', currentFogDensity, 1.0);
    setTimeout(() => {
      if (state.weather === 'monsoon' && audio) audio.playThunder();
    }, 900 + Math.random() * 1400);
  }

  // --- CONTROLS ---
  function setupControls() {
    window.addEventListener('keydown', (e) => {
      keys[e.code] = true;
      if (!document.getElementById('loginOverlay').style.display || document.getElementById('loginOverlay').style.display !== 'none') return;
      if (e.code === 'KeyE') window.interactCar();
      if (e.code === 'KeyQ') window.switchWeapon();
      if (e.code === 'KeyM') window.toggleWorldMap();
      if (e.code === 'KeyB') window.openShop();
      if (e.code === 'KeyF') window.interactContext();
      if (e.code === 'Escape') {
        window.closeModal();
        if (worldMapOpen) window.toggleWorldMap(false);
      }
    });
    window.addEventListener('keyup', (e) => { keys[e.code] = false; });

    const joyBase = document.getElementById('joyBase');
    const joyKnob = document.getElementById('joyKnob');
    if (joyBase && joyKnob) {
      const handleJoy = (cx, cy) => {
        const r = joyBase.getBoundingClientRect();
        const dx = cx - (r.left + r.width / 2);
        const dy = cy - (r.top + r.height / 2);
        const dist = Math.min(38, Math.hypot(dx, dy));
        const ang = Math.atan2(dy, dx);
        const kx = Math.cos(ang) * dist;
        const ky = Math.sin(ang) * dist;
        joyKnob.style.transform = `translate(${kx}px, ${ky}px)`;
        joyVec.x = kx / 38;
        joyVec.y = -ky / 38;
      };
      joyBase.addEventListener('touchstart', (e) => { e.preventDefault(); handleJoy(e.touches[0].clientX, e.touches[0].clientY); }, { passive: false });
      joyBase.addEventListener('touchmove', (e) => { e.preventDefault(); handleJoy(e.touches[0].clientX, e.touches[0].clientY); }, { passive: false });
      joyBase.addEventListener('touchend', () => { joyKnob.style.transform = 'translate(0,0)'; joyVec = { x: 0, y: 0 }; });
    }

    const worldMapCanvas = document.getElementById('worldMapCanvas');
    if (worldMapCanvas) {
      worldMapCanvas.addEventListener('click', (e) => {
        const rect = worldMapCanvas.getBoundingClientRect();
        const nx = (e.clientX - rect.left) / rect.width;
        const ny = (e.clientY - rect.top) / rect.height;
        // Map X: [-90, 90], Map Z: [-160, 270]
        const wx = (nx - 0.5) * 180;
        const wz = 270 - ny * 430;
        state.gps = { x: Math.round(wx), z: Math.round(wz), label: 'Custom GPS' };
        saveState();
        showToast(`GPS Waypoint set (${state.gps.x}, ${state.gps.z})`);
        drawWorldMap();
      });
    }

    applyTouchLayout();
  }

  function applyTouchLayout() {
    const tc = document.getElementById('touchControls');
    const hint = document.getElementById('controlsHint');
    const dock = document.getElementById('actionDock');
    if (tc) tc.style.display = touchMode ? 'block' : 'none';
    if (hint) hint.style.display = touchMode ? 'none' : 'block';
    if (dock) dock.style.bottom = touchMode ? '12px' : '16px';
  }

  window.toggleTouchMode = function () {
    if (audio) audio.playUiClick();
    touchMode = !touchMode;
    applyTouchLayout();
    showToast(touchMode ? 'Touch Controls Enabled' : 'PC Keyboard Mode');
  };

  window.touchShoot = function (v) { touchFiring = v; };
  window.toggleAudioMute = function () {
    state.muted = !state.muted;
    if (audio) audio.setMuted(state.muted);
    const btn = document.getElementById('btnMute');
    if (btn) btn.textContent = state.muted ? 'Muted' : 'Audio';
    saveState();
  };

  // --- LOGIN ---
  window.startGame = function () {
    const inp = (document.getElementById('playerNameInput').value || '').trim().slice(0, 10);
    if (inp) state.name = inp;
    saveState();
    document.getElementById('loginOverlay').style.display = 'none';
    document.getElementById('hud').style.display = 'block';
    initThreeWorld();
    if (audio) audio.unlock();
    showToast(`Welcome to Hurricane, ${state.name}!`);
  };

  // --- COMBAT & WEAPONS ---
  window.switchWeapon = function () {
    if (audio) audio.playUiClick();
    state.currentWeaponIdx = (state.currentWeaponIdx + 1) % state.weapons.length;
    const w = state.weapons[state.currentWeaponIdx];
    if (weaponVisuals) weaponVisuals.equipWeapon(w);
    updateHUD();
    showToast('Equipped: ' + w);
  };

  function fireWeapon() {
    if (fireCooldown > 0 || state.jailedUntil > Date.now()) return;
    const wName = state.weapons[state.currentWeaponIdx] || 'Pistol';
    const spec = WEAPON_CATALOG[wName] || WEAPON_CATALOG.Pistol;
    fireCooldown = spec.cooldown;

    const actor = state.inCar && activeCar ? activeCar.root : playerRig.root;
    const dir = new THREE.Vector3(0, 0, 1).applyQuaternion(actor.quaternion).normalize();
    const muzzlePos = new THREE.Vector3();
    if (!state.inCar && weaponVisuals) {
      weaponVisuals.muzzleWorldPos(muzzlePos);
      weaponVisuals.triggerRecoil(spec.isExplosive ? 1.4 : 1.0);
    } else {
      muzzlePos.copy(actor.position).add(new THREE.Vector3(0, 1.35, 0)).addScaledVector(dir, 1.2);
    }

    if (vfx) vfx.playMuzzleFlash(muzzlePos);
    if (audio) {
      if (wName === 'Machine Gun') audio.playMachineGun();
      else if (wName === 'Rocket Launcher' || wName === 'Grenade') audio.playRocket();
      else audio.playPistol();
    }
    if (alertPedestriansToDanger) alertPedestriansToDanger(pedestrians, muzzlePos, 30);

    const mesh = new THREE.Mesh(
      new THREE.SphereGeometry(spec.isExplosive ? 0.28 : 0.12, 8, 8),
      new THREE.MeshBasicMaterial({ color: spec.isExplosive ? 0xf97316 : 0xfacc15 })
    );
    mesh.position.copy(muzzlePos);
    scene.add(mesh);

    projectiles.push({
      mesh,
      vel: dir.clone().multiplyScalar(spec.isExplosive ? 1.15 : 2.1),
      life: Math.round(spec.range / (spec.isExplosive ? 1.15 : 2.1)),
      spec
    });
  }

  function triggerExplosion(pos, radius) {
    if (vfx) vfx.playExplosion(pos, radius / 6.5);
    if (audio) audio.playExplosion();
    if (world && world.terrain) world.terrain.deformCrater(pos.x, pos.z, radius, Math.min(1.6, radius * 0.18));
    if (alertPedestriansToDanger) alertPedestriansToDanger(pedestrians, pos, radius * 3.5);

    pedestrians.forEach((ped) => {
      if (!ped.isDead && ped.rig.root.position.distanceTo(pos) <= radius) {
        const res = damagePedestrian(ped, 120);
        if (res.killed) {
          state.cash += res.cashReward;
          if (audio) audio.playCash();
          state.wanted = Math.min(5, state.wanted + 1);
        }
      }
    });
    updateHUD();
  }

  // --- VEHICLE STEALING & SAFEHOUSE / ROBIN INTERACTIONS ---
  window.interactCar = function () {
    if (state.jailedUntil > Date.now()) return;
    if (state.inCar && activeCar) {
      state.inCar = false;
      playerRig.root.visible = true;
      playerRig.root.position.copy(activeCar.root.position).add(new THREE.Vector3(-2.4, 0, 0));
      activeCar = null;
      if (audio) audio.updateEngine(false, 0);
      showToast('Exited vehicle');
      updateHUD();
      return;
    }

    let best = null, bestD = 5.2;
    cars.forEach((c) => {
      const d = c.root.position.distanceTo(playerRig.root.position);
      if (d < bestD) { bestD = d; best = c; }
    });

    if (best) {
      const wasNpc = best.hasNpcDriver && !best.isStolen;
      best.hasNpcDriver = false;
      best.isStolen = true;
      activeCar = best;
      state.inCar = true;
      playerRig.root.visible = false;
      if (wasNpc || best.isPolice) {
        state.wanted = Math.min(5, state.wanted + (best.isPolice ? 2 : 1));
        showToast(best.isPolice ? 'Police Cruiser Stolen! (+2 Wanted)' : 'Carjacked! (+1 Wanted)');
      } else {
        showToast('Entered ' + best.label);
      }
      saveState();
      updateHUD();
    } else {
      showToast('No vehicle nearby (walk closer to a car)');
    }
  };

  window.interactContext = function () {
    if (!world || state.jailedUntil > Date.now()) return;
    const pos = (state.inCar && activeCar ? activeCar.root.position : playerRig.root.position);

    // 1. Check Robin HQ delivery
    if (pos.distanceTo(world.robinHQ) < 12) {
      if (state.bagsCollected > 0) {
        const reward = state.bagsCollected * 25000;
        state.cash += reward;
        state.bagsDelivered += state.bagsCollected;
        state.bagsCollected = 0;
        if (audio) audio.playCash();
        saveState();
        updateHUD();
        showToast(`Delivered to Robin HQ! +$${reward.toLocaleString()}`);
      } else {
        showToast('Robin HQ: Collect yellow Drug Bags in Gavn first!');
      }
      return;
    }

    // 2. Check nearby Safehouse
    const nearHouse = world.safehouses.find((sh) => sh.position.distanceTo(pos) < 14);
    if (nearHouse) {
      openSafehouseModal(nearHouse);
      return;
    }

    showToast('Approach a Safehouse or Robin HQ to interact!');
  };

  function openSafehouseModal(sh) {
    const owned = state.ownedSafehouses.includes(sh.id);
    const price = SAFEHOUSE_PRICES[sh.id] || 10000;
    document.getElementById('modalTitle').textContent = `SAFEHOUSE — ${sh.name.toUpperCase()}`;
    document.getElementById('modalContent').innerHTML = `
      <div class="shop-row">
        <div><strong>${sh.name}</strong><br><small style="color:#94a3b8">${sh.city} · ${owned ? 'Owned Property' : 'For Sale: $' + price.toLocaleString()}</small></div>
        ${owned ? '<span class="badge ok">OWNED</span>' : `<button class="btn btn-green" onclick="buySafehouse('${sh.id}', ${price})">Buy $${price.toLocaleString()}</button>`}
      </div>
      ${owned ? `
        <div class="shop-row">
          <div><strong>Rest &amp; Save Game</strong><br><small style="color:#94a3b8">Restore 100% HP &amp; save progress</small></div>
          <button class="btn btn-primary" style="width:auto;" onclick="restAtSafehouse()">Rest &amp; Save</button>
        </div>
        <div class="shop-row">
          <div><strong>Lay Low (Clear 1-Star Heat)</strong><br><small style="color:#94a3b8">Hide inside to drop 1 Wanted Star</small></div>
          <button class="btn btn-amber" onclick="layLowSafehouse()">Lay Low</button>
        </div>
        <div class="shop-row">
          <div><strong>Spawn Garage Car</strong><br><small style="color:#94a3b8">Pull a fresh Sports Car from garage</small></div>
          <button class="btn btn-slate" onclick="spawnGarageCar('${sh.id}')">Spawn Car</button>
        </div>
      ` : ''}
    `;
    document.getElementById('modal').classList.add('open');
  }

  window.buySafehouse = function (id, price) {
    if (state.cash < price) return showToast('Not enough cash!');
    state.cash -= price;
    if (!state.ownedSafehouses.includes(id)) state.ownedSafehouses.push(id);
    if (audio) audio.playCash();
    saveState(); updateHUD();
    const sh = world.safehouses.find((h) => h.id === id);
    if (sh) openSafehouseModal(sh);
    showToast('Safehouse Purchased!');
  };

  window.restAtSafehouse = function () {
    state.health = 100;
    saveState(); updateHUD();
    showToast('Rested! Health 100% & Game Saved.');
  };

  window.layLowSafehouse = function () {
    if (state.wanted <= 0) return showToast('No active Wanted heat.');
    if (state.wanted > 1) return showToast('Heat too high! Only 1-star heat can be cleared here.');
    state.wanted = 0;
    saveState(); updateHUD();
    showToast('Laid low — Wanted level cleared!');
  };

  window.spawnGarageCar = function (id) {
    const sh = world.safehouses.find((h) => h.id === id);
    if (!sh) return;
    const car = createVehicle({ type: 'sports', hasNpcDriver: false, volumetrics: volumetrics });
    car.root.position.set(sh.garagePos.x, 0, sh.garagePos.z);
    scene.add(car.root);
    cars.push(car);
    window.closeModal();
    showToast('Garage Sports Car ready outside!');
  };

  // --- SHOP, PHONE, PASSPORT, VPN ---
  window.openShop = function () {
    if (audio) audio.playUiClick();
    document.getElementById('modalTitle').textContent = 'HURRICANE SHOP & PROGRESSION';
    const c = document.getElementById('modalContent');
    c.innerHTML = `
      <div class="shop-row">
        <div><strong>Mobile Phone</strong><br><small style="color:#94a3b8">${state.hasPhone ? 'Number: ' + state.phoneNumber : 'Required for Passport ($400)'}</small></div>
        ${state.hasPhone ? '<span class="badge ok">OWNED</span>' : '<button class="btn btn-primary" style="width:auto;" onclick="buyPhone()">Buy $400</button>'}
      </div>
      ${state.hasPhone && !state.phoneNumber ? `
      <div class="shop-row">
        <input id="phoneNumInput" type="text" maxlength="6" placeholder="Enter 6-digit number" style="margin:0;width:60%;" />
        <button class="btn btn-green" onclick="registerPhone()">Register</button>
      </div>` : ''}
      <div class="shop-row">
        <div><strong>Passport</strong><br><small style="color:#94a3b8">Unlocks $50 Toll Borders between cities</small></div>
        ${state.hasPassport ? '<span class="badge ok">OWNED</span>' : '<button class="btn btn-primary" style="width:auto;" onclick="buyPassport()">Buy $1,500</button>'}
      </div>
      <div class="shop-row">
        <div><strong>Border VPN (5-Star Escape)</strong><br><small style="color:#94a3b8">Masks location &amp; clears Wanted at borders</small></div>
        ${state.hasVpn ? '<span class="badge ok">ACTIVE</span>' : '<button class="btn btn-amber" onclick="buyVpn()">Buy $300</button>'}
      </div>
      <div class="shop-row">
        <div><strong>Machine Gun</strong><br><small style="color:#94a3b8">Rapid-fire automatic rifle</small></div>
        ${state.weapons.includes('Machine Gun') ? '<span class="badge ok">OWNED</span>' : '<button class="btn btn-slate" onclick="buyWeapon(\'Machine Gun\', 1200)">$1,200</button>'}
      </div>
      <div class="shop-row">
        <div><strong>Grenade</strong><br><small style="color:#94a3b8">Explosive crater &amp; area blast</small></div>
        ${state.weapons.includes('Grenade') ? '<span class="badge ok">OWNED</span>' : '<button class="btn btn-slate" onclick="buyWeapon(\'Grenade\', 600)">$600</button>'}
      </div>
      <div class="shop-row">
        <div><strong>Rocket Launcher</strong><br><small style="color:#94a3b8">Heavy anti-vehicle &amp; terrain crater blast</small></div>
        ${state.weapons.includes('Rocket Launcher') ? '<span class="badge ok">OWNED</span>' : '<button class="btn btn-slate" onclick="buyWeapon(\'Rocket Launcher\', 4500)">$4,500</button>'}
      </div>
    `;
    document.getElementById('modal').classList.add('open');
  };

  window.closeModal = function () { document.getElementById('modal').classList.remove('open'); };
  window.buyPhone = function () {
    if (state.cash < 400) return showToast('Need $400!');
    state.cash -= 400; state.hasPhone = true; saveState(); updateHUD(); window.openShop();
    showToast('Phone purchased! Register a 6-digit number.');
  };
  window.registerPhone = function () {
    const num = (document.getElementById('phoneNumInput').value || '').replace(/\D/g, '');
    if (num.length !== 6) return showToast('Enter exactly 6 digits!');
    state.phoneNumber = num; saveState(); updateHUD(); window.openShop();
    showToast('Phone registered: ' + num);
  };
  window.buyPassport = function () {
    if (!state.hasPhone || !state.phoneNumber) return showToast('Buy Phone & register 6-digit number first!');
    if (state.cash < 1500) return showToast('Need $1,500!');
    state.cash -= 1500; state.hasPassport = true; saveState(); updateHUD(); window.openShop();
    showToast('Passport unlocked! Toll Borders open.');
  };
  window.buyVpn = function () {
    if (state.cash < 300) return showToast('Need $300!');
    state.cash -= 300; state.hasVpn = true; saveState(); updateHUD(); window.openShop();
    showToast('VPN Activated! Police cannot track you.');
  };
  window.buyWeapon = function (name, price) {
    if (state.cash < price) return showToast('Need $' + price.toLocaleString() + '!');
    state.cash -= price;
    if (!state.weapons.includes(name)) state.weapons.push(name);
    state.currentWeaponIdx = state.weapons.indexOf(name);
    if (weaponVisuals) weaponVisuals.equipWeapon(name);
    saveState(); updateHUD(); window.openShop();
    showToast('Unlocked & Equipped: ' + name);
  };

  // --- WORLD MAP & GPS ---
  window.toggleWorldMap = function (forceState) {
    if (audio) audio.playUiClick();
    worldMapOpen = forceState !== undefined ? forceState : !worldMapOpen;
    const el = document.getElementById('worldMapOverlay');
    if (el) el.style.display = worldMapOpen ? 'flex' : 'none';
    if (worldMapOpen) drawWorldMap();
  };

  window.clearGpsWaypoint = function () {
    state.gps = null;
    saveState();
    drawWorldMap();
    updateHUD();
    showToast('GPS Waypoint cleared');
  };

  function drawWorldMap() {
    const canvas = document.getElementById('worldMapCanvas');
    if (!canvas || !world) return;
    const ctx = canvas.getContext('2d');
    const w = canvas.width, h = canvas.height;
    const toX = (x) => ((x / 180) + 0.5) * w;
    const toY = (z) => ((270 - z) / 430) * h;

    ctx.fillStyle = '#0b1220';
    ctx.fillRect(0, 0, w, h);

    // City zones
    ctx.fillStyle = 'rgba(34, 197, 94, 0.12)';
    ctx.fillRect(0, toY(0), w, h - toY(0));
    ctx.fillStyle = 'rgba(234, 179, 8, 0.10)';
    ctx.fillRect(0, toY(120), w, toY(0) - toY(120));
    ctx.fillStyle = 'rgba(56, 189, 248, 0.12)';
    ctx.fillRect(0, 0, w, toY(120));

    // Highway
    ctx.fillStyle = '#334155';
    ctx.fillRect(toX(-8), 0, toX(8) - toX(-8), h);

    // Toll borders
    ctx.strokeStyle = '#f97316';
    ctx.lineWidth = 2;
    [0, 120].forEach((bz) => {
      ctx.beginPath(); ctx.moveTo(0, toY(bz)); ctx.lineTo(w, toY(bz)); ctx.stroke();
    });

    // Safehouses (green)
    ctx.fillStyle = '#22c55e';
    world.safehouses.forEach((sh) => {
      ctx.fillRect(toX(sh.position.x) - 5, toY(sh.position.z) - 5, 10, 10);
    });

    // Drug bags & Robin HQ (magenta)
    ctx.fillStyle = '#e879f9';
    world.drugBags.forEach((b) => {
      if (!b.collected) ctx.fillRect(toX(b.position.x) - 4, toY(b.position.z) - 4, 8, 8);
    });
    ctx.beginPath(); ctx.arc(toX(world.robinHQ.x), toY(world.robinHQ.z), 7, 0, Math.PI * 2); ctx.fill();

    // Police (blue) & Vehicles (yellow)
    ctx.fillStyle = '#3b82f6';
    police.forEach((p) => ctx.fillRect(toX(p.mesh.position.x) - 3, toY(p.mesh.position.z) - 3, 6, 6));
    ctx.fillStyle = '#facc15';
    cars.forEach((c) => { if (!c.isPolice) ctx.fillRect(toX(c.root.position.x) - 2.5, toY(c.root.position.z) - 2.5, 5, 5); });

    // GPS Waypoint
    if (state.gps) {
      ctx.strokeStyle = '#38bdf8'; ctx.lineWidth = 2.5;
      ctx.beginPath(); ctx.arc(toX(state.gps.x), toY(state.gps.z), 9, 0, Math.PI * 2); ctx.stroke();
    }

    // Player
    const target = state.inCar && activeCar ? activeCar.root : playerRig.root;
    ctx.fillStyle = '#38bdf8';
    ctx.beginPath(); ctx.arc(toX(target.position.x), toY(target.position.z), 6, 0, Math.PI * 2); ctx.fill();
  }

  // --- HUD ---
  function updateHUD() {
    document.getElementById('hudName').textContent = state.name;
    document.getElementById('hudCash').textContent = '$' + state.cash.toLocaleString();
    document.getElementById('hudCity').textContent = state.city;
    document.getElementById('hudStars').textContent = '★'.repeat(state.wanted) + '☆'.repeat(5 - state.wanted);
    document.getElementById('hudHealth').textContent = `HP ${Math.round(state.health)}%`;

    const bp = document.getElementById('badgePhone');
    bp.textContent = state.hasPhone ? (state.phoneNumber || 'Phone Ready') : 'No Phone';
    bp.className = 'badge ' + (state.hasPhone && state.phoneNumber ? 'ok' : 'warn');

    const bpass = document.getElementById('badgePass');
    bpass.textContent = state.hasPassport ? 'Passport OK' : 'No Passport';
    bpass.className = 'badge ' + (state.hasPassport ? 'ok' : 'warn');

    const bvpn = document.getElementById('badgeVpn');
    bvpn.textContent = state.hasVpn ? 'VPN Active' : 'VPN Off';
    bvpn.className = 'badge ' + (state.hasVpn ? 'ok' : '');

    document.getElementById('hudWeapon').textContent = state.weapons[state.currentWeaponIdx] || 'Pistol';
    document.getElementById('missionText').innerHTML =
      `Bags Carried: <b>${state.bagsCollected}</b> · Delivered: <b>${state.bagsDelivered}</b><br>` +
      `Weather: <b>${state.weather.toUpperCase()}</b> (Grip ${Math.round((getWeatherGrip ? getWeatherGrip(state.weather) : 1) * 100)}%)<br>` +
      (!state.hasPhone ? 'Next: Buy Phone ($400) &amp; 6-digit # [B]' :
       !state.hasPassport ? 'Next: Buy Passport ($1,500) [B]' :
       state.bagsCollected > 0 ? 'Next: Deliver to Robin HQ in Galaxy City ($25k)!' :
       'Next: Collect yellow Drug Bags in Gavn!');
  }

  // --- MAIN LOOP ---
  function animate(now) {
    requestAnimationFrame(animate);
    const dt = Math.min(0.05, Math.max(0.001, (now - lastTime) / 1000));
    lastTime = now;
    if (!world || !playerRig) return;

    fireCooldown = Math.max(0, fireCooldown - dt);
    tollPaidCooldown = Math.max(0, tollPaidCooldown - dt);
    redLightCooldown = Math.max(0, redLightCooldown - dt);

    // Smooth weather interpolation
    const wLerp = Math.min(1, dt * 1.4);
    currentWetness += (targetWetness - currentWetness) * wLerp;
    currentSnow += (targetSnow - currentSnow) * wLerp;
    currentFogDensity += (targetFogDensity - currentFogDensity) * wLerp;
    if (pbr) pbr.applyWeatherToMaterials(currentWetness, currentSnow);
    if (world.terrain) world.terrain.setWeatherTint(currentWetness, currentSnow);

    if (state.autoWeather) {
      autoWeatherTimer += dt;
      if (autoWeatherTimer >= 45) {
        autoWeatherTimer = 0;
        const order = ['summer', 'winter', 'monsoon'];
        applyWeather(order[(order.indexOf(state.weather) + 1) % order.length], false);
      }
    }

    if (state.weather === 'monsoon') {
      lightningTimer -= dt;
      if (lightningTimer <= 0) {
        lightningTimer = 8 + Math.random() * 11;
        triggerMonsoonLightning();
      }
    }
    if (lightningFlash > 0) {
      lightningFlash = Math.max(0, lightningFlash - dt * 3.5);
      if (volumetrics) volumetrics.updateSeasonVolumetrics(state.weather, currentFogDensity, lightningFlash);
    }

    // Traffic signal cycle (10s green / 7s red)
    signalTimer += dt;
    if ((!signalRed && signalTimer > 10) || (signalRed && signalTimer > 7)) {
      signalTimer = 0;
      signalRed = !signalRed;
      world.trafficSignals.forEach((s) => s.setRed(signalRed));
    }

    const jailed = state.jailedUntil > Date.now();
    const target = state.inCar && activeCar ? activeCar.root : playerRig.root;
    const prevZ = target.position.z;

    let moveX = (keys['KeyD'] || keys['ArrowRight'] ? 1 : 0) - (keys['KeyA'] || keys['ArrowLeft'] ? 1 : 0) + joyVec.x;
    let moveZ = (keys['KeyW'] || keys['ArrowUp'] ? 1 : 0) - (keys['KeyS'] || keys['ArrowDown'] ? 1 : 0) + joyVec.y;
    moveX = Math.max(-1, Math.min(1, moveX));
    moveZ = Math.max(-1, Math.min(1, moveZ));

    let currentSpeedNorm = 0;
    if (!jailed) {
      if (state.inCar && activeCar) {
        const grip = getWeatherGrip ? getWeatherGrip(state.weather) : 1.0;
        const maxSpd = (activeCar.preset.maxSpeed || 28) * (0.75 + 0.25 * grip);
        const accelInput = moveZ;
        const targetSpd = accelInput * maxSpd;
        activeCar.speed += (targetSpd - activeCar.speed) * Math.min(1, dt * 3.2 * grip);

        if (Math.abs(activeCar.speed) > 0.4) {
          const steerDir = activeCar.speed >= 0 ? 1 : -1;
          activeCar.root.rotation.y -= moveX * 2.1 * grip * dt * steerDir;
        }
        activeCar.root.translateZ(activeCar.speed * dt);
        activeCar.root.position.y = world.terrain.getHeightAt(activeCar.root.position.x, activeCar.root.position.z);

        currentSpeedNorm = Math.min(1, Math.abs(activeCar.speed) / maxSpd);
        updateVehicleSuspension(activeCar, {
          speed: activeCar.speed,
          accel: accelInput * 14,
          steer: -moveX,
          weather: state.weather,
          dt
        });

        // Off-road tire tracks & weather tire spray
        trackTimer += dt;
        if (Math.abs(activeCar.root.position.x) > 8.5 && Math.abs(activeCar.speed) > 3 && trackTimer > 0.08) {
          trackTimer = 0;
          const fx = Math.sin(activeCar.root.rotation.y);
          const fz = Math.cos(activeCar.root.rotation.y);
          world.terrain.impressTireTrack(activeCar.root.position.x, activeCar.root.position.z, fx, fz, 0.14);
        }
        sprayTimer += dt;
        if ((Math.abs(moveX) > 0.5 || state.weather !== 'summer') && Math.abs(activeCar.speed) > 9 && sprayTimer > 0.07) {
          sprayTimer = 0;
          vfx.playTireSpray(activeCar.root.position, state.weather, currentSpeedNorm);
        }
        if (audio) audio.updateEngine(true, currentSpeedNorm);
      } else {
        const len = Math.hypot(moveX, moveZ);
        if (len > 0.08) {
          const walkSpeed = 10.5;
          const nx = moveX / Math.max(1, len);
          const nz = moveZ / Math.max(1, len);
          playerRig.root.position.x += nx * walkSpeed * dt;
          playerRig.root.position.z += nz * walkSpeed * dt;
          playerRig.root.rotation.y = Math.atan2(nx, nz);
          currentSpeedNorm = Math.min(1, len);
        }
        playerRig.root.position.y = world.terrain.getHeightAt(playerRig.root.position.x, playerRig.root.position.z);
        if (audio) audio.updateEngine(false, 0);
      }

      if (keys['Space'] || touchFiring) fireWeapon();
    }

    const isAiming = !!(keys['Space'] || touchFiring);
    animateHumanoid(playerRig, currentSpeedNorm, isAiming, state.inCar, dt);
    if (weaponVisuals) weaponVisuals.update(dt);
    if (volumetrics) {
      volumetrics.setMotionBlur(state.inCar ? currentSpeedNorm : 0);
      volumetrics.update(dt);
    }

    // Clamp world bounds
    target.position.x = Math.max(-85, Math.min(85, target.position.x));
    target.position.z = Math.max(-155, Math.min(265, target.position.z));

    // Toll Border Gate checks (z = 0 and z = 120)
    if (tollPaidCooldown <= 0) {
      for (let i = 0; i < world.tollGates.length; i++) {
        const gate = world.tollGates[i];
        const crossed = (prevZ < gate.z && target.position.z >= gate.z) || (prevZ > gate.z && target.position.z <= gate.z);
        if (crossed) {
          if (!state.hasPassport) {
            target.position.z = prevZ;
            state.wanted = Math.min(5, state.wanted + 1);
            showToast('Passport ($1,500) required at Toll Border! (+1 Wanted)');
            tollPaidCooldown = 1.5;
          } else if (state.wanted >= 5 && state.hasVpn) {
            state.hasVpn = false;
            state.wanted = 0;
            tollPaidCooldown = 2.0;
            showToast('Border VPN Masked Location! 5-Star Wanted Cleared.');
          } else if (state.cash >= gate.tollCost) {
            state.cash -= gate.tollCost;
            tollPaidCooldown = 2.0;
            showToast(`Toll Border Paid (-$${gate.tollCost})`);
          } else {
            state.wanted = Math.min(5, state.wanted + 2);
            tollPaidCooldown = 2.0;
            showToast('Border Evasion! (+2 Wanted)');
          }
          saveState(); updateHUD();
        }
        // Animate toll barrier arm open when nearby with passport
        if (gate.barrierArm) {
          const nearGate = Math.abs(target.position.z - gate.z) < 10 && state.hasPassport;
          gate.barrierArm.rotation.z += ((nearGate ? 1.15 : 0) - gate.barrierArm.rotation.z) * Math.min(1, dt * 6);
        }
      }
    }

    // Galaxy City red light violation
    if (state.inCar && signalRed && redLightCooldown <= 0) {
      world.trafficSignals.forEach((sig) => {
        if (Math.abs(target.position.z - sig.z) < 2.2 && Math.abs(target.position.x) < 8.5 && Math.abs(activeCar.speed) > 4) {
          redLightCooldown = 4.0;
          state.wanted = Math.min(5, state.wanted + 1);
          showToast('Red Light Violation in Galaxy City! (+1 Wanted)');
          updateHUD();
        }
      });
    }

    // City transition
    const newCity = cityNameFromZ(target.position.z);
    if (newCity !== state.city) {
      state.city = newCity;
      showToast('Entered ' + newCity);
      updateHUD();
    }

    // Drug bag pickups
    world.drugBags.forEach((bag) => {
      if (!bag.collected && target.position.distanceTo(bag.position) < 3.4) {
        bag.collected = true;
        bag.mesh.visible = false;
        state.bagsCollected += 1;
        if (audio) audio.playCash();
        saveState(); updateHUD();
        showToast(`Drug Bag Collected (${state.bagsCollected})! Deliver to Robin HQ!`);
      }
    });

    // NPC Traffic & Pedestrians
    cars.forEach((car) => {
      if (car.hasNpcDriver && !car.isStolen) {
        updateTrafficCar(car, dt, {
          trafficSignals: world.trafficSignals,
          playerPos: target.position,
          allVehicles: cars
        });
      }
      if (car.isPolice) {
        updateVehicleSuspension(car, { speed: car.speed || 0, accel: 0, steer: 0, weather: state.weather, dt });
      }
    });

    updatePedestrians(pedestrians, dt, { sidewalkWaypoints: world.sidewalkWaypoints });

    // Projectiles
    for (let i = projectiles.length - 1; i >= 0; i--) {
      const p = projectiles[i];
      p.mesh.position.addScaledVector(p.vel, dt * 30);
      p.life -= dt * 30;

      let hit = false;
      for (let j = 0; j < pedestrians.length; j++) {
        const ped = pedestrians[j];
        if (!ped.isDead && ped.rig.root.position.distanceTo(p.mesh.position) < 1.3) {
          hit = true;
          if (!p.spec.isExplosive) {
            vfx.playBulletSpark(p.mesh.position);
            const res = damagePedestrian(ped, p.spec.damage);
            if (res.killed) {
              state.cash += res.cashReward;
              if (audio) audio.playCash();
              state.wanted = Math.min(5, state.wanted + 1);
              updateHUD();
            }
          }
          break;
        }
      }

      if (hit || p.life <= 0 || p.mesh.position.y <= world.terrain.getHeightAt(p.mesh.position.x, p.mesh.position.z)) {
        if (p.spec.isExplosive) {
          triggerExplosion(p.mesh.position.clone(), p.spec.radius || 7);
        } else if (!hit) {
          vfx.playBulletSpark(p.mesh.position);
        }
        scene.remove(p.mesh);
        projectiles.splice(i, 1);
      }
    }

    // Police Chase & Siren
    const sirenActive = state.wanted > 0 && !state.hasVpn && !jailed;
    if (audio) audio.setPoliceSiren(sirenActive);

    if (sirenActive) {
      police.forEach((p) => {
        const d = target.position.distanceTo(p.mesh.position);
        if (d < 110 && d > 3.6) {
          const dir = target.position.clone().sub(p.mesh.position);
          dir.y = 0;
          dir.normalize();
          p.mesh.position.addScaledVector(dir, (8 + state.wanted * 1.4) * dt);
          p.mesh.position.y = world.terrain.getHeightAt(p.mesh.position.x, p.mesh.position.z);
          p.mesh.rotation.y = Math.atan2(dir.x, dir.z);
        } else if (d <= 3.6) {
          if (state.bagsCollected > 0 && state.cash >= 50000) {
            state.cash -= 50000; state.wanted = 0;
            target.position.set(16, 0, 210);
            showToast('Robin Helicopter Rescue! -$50,000');
          } else if (state.city === 'Galaxy City') {
            state.jailedUntil = Date.now() + 5000; state.wanted = 0;
            target.position.copy(world.jailPos);
            showToast('BUSTED! Galaxy City Jail (5s)');
          } else {
            state.cash = Math.max(0, state.cash - 300); state.wanted = 0;
            showToast('Small Town Police Bribed (-$300)');
          }
          saveState(); updateHUD();
        }
      });
    }

    // Sky, VFX & Camera
    if (sky) sky.update(dt, target.position, sunLight);
    if (vfx) vfx.update(dt, target.position);

    const camOffset = new THREE.Vector3(0, state.inCar ? 6.2 : 4.2, state.inCar ? -12.5 : -7.5).applyQuaternion(target.quaternion);
    camera.position.lerp(target.position.clone().add(camOffset), Math.min(1, dt * 7));
    camera.lookAt(target.position.clone().add(new THREE.Vector3(0, 1.5, 0)));

    // Minimap & GPS Distance
    drawMinimap(target);

    if (waterMesh && waterMesh.userData && typeof waterMesh.userData.updateWater === 'function') {
      waterMesh.userData.updateWater(
        dt,
        sunLight ? sunLight.position : null,
        sunLight ? sunLight.color : null,
        scene.fog ? scene.fog.color : null,
        scene.fog ? scene.fog.color : null,
        currentFogDensity
      );
    }
    if (planarRef && typeof planarRef.render === 'function') {
      planarRef.render(renderer, scene, camera, waterMesh);
    }

    renderer.render(scene, camera);
  }

  function drawMinimap(target) {
    const canvas = document.getElementById('minimapCanvas');
    if (!canvas || !world) return;
    const ctx = canvas.getContext('2d');
    ctx.fillStyle = '#0b1120';
    ctx.fillRect(0, 0, 136, 136);
    const mapX = (x) => 68 + (x - target.position.x) * 0.9;
    const mapY = (z) => 68 - (z - target.position.z) * 0.55;

    ctx.fillStyle = '#334155';
    ctx.fillRect(mapX(-8), 0, 14, 136);
    ctx.fillStyle = '#16a34a';
    world.safehouses.forEach((sh) => ctx.fillRect(mapX(sh.position.x) - 3, mapY(sh.position.z) - 3, 6, 6));
    ctx.fillStyle = '#e879f9';
    ctx.fillRect(mapX(world.robinHQ.x) - 4, mapY(world.robinHQ.z) - 4, 8, 8);
    ctx.fillStyle = '#3b82f6';
    police.forEach((p) => ctx.fillRect(mapX(p.mesh.position.x) - 2, mapY(p.mesh.position.z) - 2, 5, 5));
    ctx.fillStyle = '#facc15';
    cars.forEach((c) => { if (!c.isPolice) ctx.fillRect(mapX(c.root.position.x) - 2, mapY(c.root.position.z) - 2, 4, 4); });

    const gpsBadge = document.getElementById('gpsBadge');
    if (state.gps) {
      const dx = state.gps.x - target.position.x;
      const dz = state.gps.z - target.position.z;
      const dist = Math.round(Math.hypot(dx, dz));
      const ang = Math.atan2(dx, dz);
      ctx.strokeStyle = '#38bdf8'; ctx.lineWidth = 2;
      ctx.beginPath(); ctx.arc(mapX(state.gps.x), mapY(state.gps.z), 5, 0, Math.PI * 2); ctx.stroke();
      // Directional indicator on minimap rim
      ctx.fillStyle = '#38bdf8';
      ctx.beginPath();
      ctx.arc(68 + Math.sin(ang) * 58, 68 - Math.cos(ang) * 58, 3.5, 0, Math.PI * 2);
      ctx.fill();
      if (gpsBadge) gpsBadge.textContent = `GPS: ${dist}m`;
      if (dist < 6) { state.gps = null; saveState(); showToast('Arrived at GPS Waypoint!'); }
    } else if (gpsBadge) {
      gpsBadge.textContent = 'MAP [M]';
    }

    ctx.fillStyle = '#38bdf8';
    ctx.beginPath(); ctx.arc(68, 68, 4, 0, Math.PI * 2); ctx.fill();
  }

  // Restore saved player name on load
  const nameInp = document.getElementById('playerNameInput');
  if (nameInp && state.name && state.name !== 'GUEST_4836') nameInp.value = state.name;
})(window);
