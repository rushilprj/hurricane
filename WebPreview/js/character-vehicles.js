(function (global) {
  'use strict';

  var HurricaneWeb = (global.HurricaneWeb = global.HurricaneWeb || {});

  function getThree() {
    var THREE = global.THREE;
    if (!THREE) {
      throw new Error('HurricaneWeb.Entities requires window.THREE (Three.js r128) to be loaded first.');
    }
    return THREE;
  }

  function clamp(val, min, max) {
    return val < min ? min : val > max ? max : val;
  }

  function lerp(a, b, t) {
    return a + (b - a) * clamp(t, 0, 1);
  }

  function makeMat(THREE, opts) {
    return new THREE.MeshStandardMaterial({
      color: opts.color !== undefined ? opts.color : 0xffffff,
      roughness: opts.roughness !== undefined ? opts.roughness : 0.65,
      metalness: opts.metalness !== undefined ? opts.metalness : 0.1,
      emissive: opts.emissive !== undefined ? opts.emissive : 0x000000,
      emissiveIntensity: opts.emissiveIntensity !== undefined ? opts.emissiveIntensity : 0,
      transparent: !!opts.transparent,
      opacity: opts.opacity !== undefined ? opts.opacity : 1.0,
      side: opts.side !== undefined ? opts.side : THREE.FrontSide
    });
  }

  function addMesh(THREE, parent, geo, mat, pos, rot, name) {
    var mesh = new THREE.Mesh(geo, mat);
    if (name) mesh.name = name;
    if (pos) mesh.position.set(pos[0], pos[1], pos[2]);
    if (rot) mesh.rotation.set(rot[0], rot[1], rot[2]);
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    parent.add(mesh);
    return mesh;
  }

  // =========================================================================
  // 1. REAL ARTICULATED 3D HUMANOID CHARACTER
  // =========================================================================

  function createHumanoidCharacter(options) {
    var THREE = getThree();
    options = options || {};

    var scale = options.scale !== undefined ? options.scale : 1.0;
    var skinColor = options.skinColor !== undefined ? options.skinColor : 0xe0ac8b;
    var shirtColor = options.shirtColor !== undefined ? options.shirtColor : 0x2563eb;
    var pantsColor = options.pantsColor !== undefined ? options.pantsColor : 0x1e293b;
    var shoeColor = options.shoeColor !== undefined ? options.shoeColor : 0x0f172a;
    var hairColor = options.hairColor !== undefined ? options.hairColor : 0x1e1610;
    var accentColor = options.accentColor !== undefined ? options.accentColor : 0x38bdf8;

    var skinMat = makeMat(THREE, { color: skinColor, roughness: 0.72, metalness: 0.02 });
    var shirtMat = makeMat(THREE, { color: shirtColor, roughness: 0.78, metalness: 0.05 });
    var pantsMat = makeMat(THREE, { color: pantsColor, roughness: 0.85, metalness: 0.04 });
    var shoeMat = makeMat(THREE, { color: shoeColor, roughness: 0.55, metalness: 0.15 });
    var hairMat = makeMat(THREE, { color: hairColor, roughness: 0.88, metalness: 0.02 });
    var eyeMat = makeMat(THREE, { color: 0x0b0f19, roughness: 0.2, metalness: 0.1 });
    var beltMat = makeMat(THREE, { color: 0x111827, roughness: 0.45, metalness: 0.35 });
    var buckleMat = makeMat(THREE, { color: accentColor, roughness: 0.25, metalness: 0.85 });

    var root = new THREE.Group();
    root.name = options.name || 'HumanoidCharacter';
    root.scale.setScalar(scale);

    // Hips (pelvis pivot at ~0.92m)
    var hips = new THREE.Group();
    hips.name = 'hips';
    hips.position.set(0, 0.92, 0);
    root.add(hips);

    addMesh(THREE, hips, new THREE.BoxGeometry(0.36, 0.14, 0.22), pantsMat, [0, 0, 0], null, 'pelvisMesh');
    addMesh(THREE, hips, new THREE.BoxGeometry(0.37, 0.045, 0.23), beltMat, [0, 0.06, 0], null, 'beltMesh');
    addMesh(THREE, hips, new THREE.BoxGeometry(0.08, 0.055, 0.02), buckleMat, [0, 0.06, 0.115], null, 'buckleMesh');

    // Torso (waist -> lower chest)
    var torso = new THREE.Group();
    torso.name = 'torso';
    torso.position.set(0, 0.08, 0);
    hips.add(torso);

    addMesh(THREE, torso, new THREE.BoxGeometry(0.34, 0.24, 0.20), shirtMat, [0, 0.12, 0], null, 'abdomenMesh');

    // Chest (ribcage & shoulders)
    var chest = new THREE.Group();
    chest.name = 'chest';
    chest.position.set(0, 0.24, 0);
    torso.add(chest);

    addMesh(THREE, chest, new THREE.BoxGeometry(0.42, 0.28, 0.24), shirtMat, [0, 0.14, 0], null, 'chestMesh');
    // Collar / jacket lapel detail
    addMesh(THREE, chest, new THREE.BoxGeometry(0.18, 0.06, 0.25), beltMat, [0, 0.27, 0], null, 'collarMesh');

    // Neck & Head
    var neck = new THREE.Group();
    neck.name = 'neck';
    neck.position.set(0, 0.29, 0);
    chest.add(neck);

    addMesh(THREE, neck, new THREE.CylinderGeometry(0.065, 0.075, 0.09, 10), skinMat, [0, 0.045, 0], null, 'neckMesh');

    var head = new THREE.Group();
    head.name = 'head';
    head.position.set(0, 0.10, 0);
    neck.add(head);

    // Cranium
    addMesh(THREE, head, new THREE.BoxGeometry(0.22, 0.23, 0.22), skinMat, [0, 0.115, 0], null, 'craniumMesh');
    // Jaw / chin
    var jaw = addMesh(THREE, head, new THREE.BoxGeometry(0.18, 0.07, 0.19), skinMat, [0, 0.025, 0.02], null, 'jaw');
    // Nose
    addMesh(THREE, head, new THREE.BoxGeometry(0.035, 0.055, 0.04), skinMat, [0, 0.11, 0.12], null, 'noseMesh');
    // Eyes
    var leftEye = addMesh(THREE, head, new THREE.BoxGeometry(0.038, 0.024, 0.02), eyeMat, [-0.05, 0.14, 0.108], null, 'leftEye');
    var rightEye = addMesh(THREE, head, new THREE.BoxGeometry(0.038, 0.024, 0.02), eyeMat, [0.05, 0.14, 0.108], null, 'rightEye');
    // Hair cap + back hair
    var hair = new THREE.Group();
    hair.name = 'hair';
    addMesh(THREE, hair, new THREE.BoxGeometry(0.235, 0.075, 0.235), hairMat, [0, 0.215, -0.005], null, 'hairTop');
    addMesh(THREE, hair, new THREE.BoxGeometry(0.23, 0.14, 0.06), hairMat, [0, 0.15, -0.10], null, 'hairBack');
    head.add(hair);

    // Arms
    function buildArm(sideSign, prefix) {
      var upperArm = new THREE.Group();
      upperArm.name = prefix + 'UpperArm';
      upperArm.position.set(sideSign * 0.26, 0.25, 0);
      chest.add(upperArm);

      // Shoulder cap + upper arm sleeve
      addMesh(THREE, upperArm, new THREE.SphereGeometry(0.068, 10, 8), shirtMat, [0, 0, 0], null, prefix + 'Shoulder');
      addMesh(THREE, upperArm, new THREE.CylinderGeometry(0.056, 0.048, 0.26, 10), shirtMat, [0, -0.14, 0], null, prefix + 'UpperArmMesh');

      var forearm = new THREE.Group();
      forearm.name = prefix + 'Forearm';
      forearm.position.set(0, -0.27, 0);
      upperArm.add(forearm);

      addMesh(THREE, forearm, new THREE.CylinderGeometry(0.046, 0.038, 0.24, 10), skinMat, [0, -0.12, 0], null, prefix + 'ForearmMesh');

      var hand = new THREE.Group();
      hand.name = prefix + 'Hand';
      hand.position.set(0, -0.25, 0);
      forearm.add(hand);

      addMesh(THREE, hand, new THREE.BoxGeometry(0.07, 0.09, 0.055), skinMat, [0, -0.04, 0], null, prefix + 'HandMesh');

      return { upperArm: upperArm, forearm: forearm, hand: hand };
    }

    var leftArm = buildArm(-1, 'left');
    var rightArm = buildArm(1, 'right');

    // Legs
    function buildLeg(sideSign, prefix) {
      var thigh = new THREE.Group();
      thigh.name = prefix + 'Thigh';
      thigh.position.set(sideSign * 0.105, -0.04, 0);
      hips.add(thigh);

      addMesh(THREE, thigh, new THREE.CylinderGeometry(0.078, 0.064, 0.42, 10), pantsMat, [0, -0.21, 0], null, prefix + 'ThighMesh');

      var shin = new THREE.Group();
      shin.name = prefix + 'Shin';
      shin.position.set(0, -0.43, 0);
      thigh.add(shin);

      addMesh(THREE, shin, new THREE.CylinderGeometry(0.062, 0.048, 0.40, 10), pantsMat, [0, -0.20, 0], null, prefix + 'ShinMesh');
      // Shoe
      addMesh(THREE, shin, new THREE.BoxGeometry(0.105, 0.075, 0.21), shoeMat, [0, -0.42, 0.04], null, prefix + 'ShoeMesh');

      return { thigh: thigh, shin: shin };
    }

    var leftLeg = buildLeg(-1, 'left');
    var rightLeg = buildLeg(1, 'right');

    var rig = {
      root: root,
      hips: hips,
      torso: torso,
      chest: chest,
      neck: neck,
      head: head,
      jaw: jaw,
      leftEye: leftEye,
      rightEye: rightEye,
      hair: hair,
      leftUpperArm: leftArm.upperArm,
      leftForearm: leftArm.forearm,
      leftHand: leftArm.hand,
      rightUpperArm: rightArm.upperArm,
      rightForearm: rightArm.forearm,
      rightHand: rightArm.hand,
      leftThigh: leftLeg.thigh,
      leftShin: leftLeg.shin,
      rightThigh: rightLeg.thigh,
      rightShin: rightLeg.shin,
      _animPhase: Math.random() * Math.PI * 2,
      _breathPhase: Math.random() * Math.PI * 2,
      _baseHipsY: 0.92
    };

    return rig;
  }

  function animateHumanoid(rig, speedNorm, isAiming, isDriving, dt) {
    if (!rig || !rig.hips) return;
    dt = dt !== undefined ? clamp(dt, 0, 0.1) : 0.016;
    speedNorm = clamp(speedNorm || 0, 0, 1.5);
    var blend = clamp(dt * 12, 0, 1);

    if (isDriving) {
      // Seated driving pose
      rig.hips.position.y = lerp(rig.hips.position.y, 0.56, blend);
      rig.hips.rotation.x = lerp(rig.hips.rotation.x, -0.12, blend);
      rig.torso.rotation.x = lerp(rig.torso.rotation.x, 0.08, blend);
      rig.chest.rotation.x = lerp(rig.chest.rotation.x, 0.05, blend);
      rig.chest.rotation.y = lerp(rig.chest.rotation.y, 0, blend);
      rig.head.rotation.x = lerp(rig.head.rotation.x, 0.04, blend);

      rig.leftThigh.rotation.x = lerp(rig.leftThigh.rotation.x, -1.35, blend);
      rig.leftShin.rotation.x = lerp(rig.leftShin.rotation.x, 1.25, blend);
      rig.rightThigh.rotation.x = lerp(rig.rightThigh.rotation.x, -1.35, blend);
      rig.rightShin.rotation.x = lerp(rig.rightShin.rotation.x, 1.25, blend);

      rig.leftUpperArm.rotation.set(
        lerp(rig.leftUpperArm.rotation.x, -0.95, blend),
        0,
        lerp(rig.leftUpperArm.rotation.z, 0.18, blend)
      );
      rig.leftForearm.rotation.x = lerp(rig.leftForearm.rotation.x, -0.55, blend);
      rig.rightUpperArm.rotation.set(
        lerp(rig.rightUpperArm.rotation.x, -0.95, blend),
        0,
        lerp(rig.rightUpperArm.rotation.z, -0.18, blend)
      );
      rig.rightForearm.rotation.x = lerp(rig.rightForearm.rotation.x, -0.55, blend);
      return;
    }

    rig.hips.rotation.x = lerp(rig.hips.rotation.x, 0, blend);
    rig._breathPhase += dt * 2.4;

    if (speedNorm > 0.05) {
      // Walk / Sprint cycle
      var freq = lerp(6.5, 12.5, clamp(speedNorm, 0, 1));
      rig._animPhase += dt * freq;
      var stride = lerp(0.45, 0.92, clamp(speedNorm, 0, 1));
      var swing = Math.sin(rig._animPhase) * stride;
      var oppSwing = Math.sin(rig._animPhase + Math.PI) * stride;
      var bob = Math.abs(Math.cos(rig._animPhase)) * lerp(0.025, 0.065, clamp(speedNorm, 0, 1));

      rig.hips.position.y = lerp(rig.hips.position.y, rig._baseHipsY + bob, blend);
      rig.torso.rotation.x = lerp(rig.torso.rotation.x, lerp(0.04, 0.16, clamp(speedNorm, 0, 1)), blend);
      rig.chest.rotation.y = lerp(rig.chest.rotation.y, Math.sin(rig._animPhase) * 0.08, blend);

      rig.leftThigh.rotation.x = swing;
      rig.rightThigh.rotation.x = oppSwing;
      rig.leftShin.rotation.x = Math.max(0, -Math.cos(rig._animPhase)) * 0.75;
      rig.rightShin.rotation.x = Math.max(0, -Math.cos(rig._animPhase + Math.PI)) * 0.75;

      rig.leftUpperArm.rotation.set(oppSwing * 0.75, 0, 0.08);
      rig.leftForearm.rotation.x = -0.28 - Math.max(0, -oppSwing) * 0.35;

      if (isAiming) {
        rig.rightUpperArm.rotation.set(lerp(rig.rightUpperArm.rotation.x, -1.42, blend), 0, -0.05);
        rig.rightForearm.rotation.x = lerp(rig.rightForearm.rotation.x, -0.15, blend);
      } else {
        rig.rightUpperArm.rotation.set(swing * 0.75, 0, -0.08);
        rig.rightForearm.rotation.x = -0.28 - Math.max(0, -swing) * 0.35;
      }
    } else {
      // Idle breathing
      var breath = Math.sin(rig._breathPhase);
      rig.hips.position.y = lerp(rig.hips.position.y, rig._baseHipsY + breath * 0.008, blend);
      rig.torso.rotation.x = lerp(rig.torso.rotation.x, breath * 0.015, blend);
      rig.chest.rotation.x = lerp(rig.chest.rotation.x, breath * 0.02, blend);
      rig.chest.rotation.y = lerp(rig.chest.rotation.y, 0, blend);
      rig.head.rotation.x = lerp(rig.head.rotation.x, -breath * 0.015, blend);

      rig.leftThigh.rotation.x = lerp(rig.leftThigh.rotation.x, 0, blend);
      rig.rightThigh.rotation.x = lerp(rig.rightThigh.rotation.x, 0, blend);
      rig.leftShin.rotation.x = lerp(rig.leftShin.rotation.x, 0, blend);
      rig.rightShin.rotation.x = lerp(rig.rightShin.rotation.x, 0, blend);

      rig.leftUpperArm.rotation.set(lerp(rig.leftUpperArm.rotation.x, 0.04, blend), 0, lerp(rig.leftUpperArm.rotation.z, 0.09, blend));
      rig.leftForearm.rotation.x = lerp(rig.leftForearm.rotation.x, -0.18, blend);

      if (isAiming) {
        rig.rightUpperArm.rotation.set(lerp(rig.rightUpperArm.rotation.x, -1.48, blend), 0, -0.04);
        rig.rightForearm.rotation.x = lerp(rig.rightForearm.rotation.x, -0.12, blend);
      } else {
        rig.rightUpperArm.rotation.set(lerp(rig.rightUpperArm.rotation.x, 0.04, blend), 0, lerp(rig.rightUpperArm.rotation.z, -0.09, blend));
        rig.rightForearm.rotation.x = lerp(rig.rightForearm.rotation.x, -0.22, blend);
      }
    }
  }

  // =========================================================================
  // 1B. 3D WEAPON VISUALS (attached to rightHand)
  // =========================================================================

  function normalizeWeaponKey(typeOrName) {
    if (typeof typeOrName === 'number') {
      if (typeOrName === 1) return 'MachineGun';
      if (typeOrName === 2) return 'RocketLauncher';
      if (typeOrName === 3) return 'Grenade';
      return 'Pistol';
    }
    var s = String(typeOrName || 'Pistol').toLowerCase().replace(/[\s_-]+/g, '');
    if (s.indexOf('machine') >= 0 || s === 'mg' || s === 'rifle' || s === 'smg') return 'MachineGun';
    if (s.indexOf('rocket') >= 0 || s === 'rpg' || s === 'launcher') return 'RocketLauncher';
    if (s.indexOf('grenade') >= 0) return 'Grenade';
    return 'Pistol';
  }

  function attachWeaponVisuals(rightHand) {
    var THREE = getThree();
    if (!rightHand) {
      throw new Error('attachWeaponVisuals requires a valid rightHand Object3D.');
    }

    var gunmetal = makeMat(THREE, { color: 0x2a2e35, roughness: 0.36, metalness: 0.86 });
    var polymer = makeMat(THREE, { color: 0x13161b, roughness: 0.72, metalness: 0.14 });
    var chrome = makeMat(THREE, { color: 0xb4bac4, roughness: 0.22, metalness: 0.94 });
    var olive = makeMat(THREE, { color: 0x3b482d, roughness: 0.65, metalness: 0.22 });
    var brass = makeMat(THREE, { color: 0xc29338, roughness: 0.32, metalness: 0.88 });
    var warheadRed = makeMat(THREE, { color: 0x9f231e, roughness: 0.45, metalness: 0.35 });

    var mount = new THREE.Group();
    mount.name = 'WeaponMount';
    // Orient weapon forward (+Z) when right arm aims forward
    mount.position.set(0, -0.04, 0.04);
    rightHand.add(mount);

    var models = {};
    var muzzles = {};

    function register(key, group, muzzlePos) {
      var muzzle = new THREE.Object3D();
      muzzle.name = key + '_MuzzlePoint';
      muzzle.position.set(muzzlePos[0], muzzlePos[1], muzzlePos[2]);
      group.add(muzzle);
      group.visible = false;
      mount.add(group);
      models[key] = group;
      muzzles[key] = muzzle;
    }

    // Pistol
    var pistol = new THREE.Group();
    pistol.name = 'Visual_Pistol';
    addMesh(THREE, pistol, new THREE.BoxGeometry(0.036, 0.11, 0.048), polymer, [0, -0.05, -0.03], [0.24, 0, 0], 'grip');
    addMesh(THREE, pistol, new THREE.BoxGeometry(0.034, 0.03, 0.19), polymer, [0, 0.005, 0.045], null, 'frame');
    addMesh(THREE, pistol, new THREE.BoxGeometry(0.038, 0.036, 0.21), gunmetal, [0, 0.032, 0.048], null, 'slide');
    addMesh(THREE, pistol, new THREE.CylinderGeometry(0.009, 0.009, 0.06, 10), chrome, [0, 0.030, 0.155], [Math.PI / 2, 0, 0], 'barrel');
    addMesh(THREE, pistol, new THREE.BoxGeometry(0.008, 0.012, 0.01), chrome, [0, 0.054, 0.138], null, 'frontSight');
    register('Pistol', pistol, [0, 0.030, 0.195]);

    // Machine Gun
    var mg = new THREE.Group();
    mg.name = 'Visual_MachineGun';
    addMesh(THREE, mg, new THREE.BoxGeometry(0.042, 0.085, 0.20), polymer, [0, -0.005, -0.22], null, 'stock');
    addMesh(THREE, mg, new THREE.BoxGeometry(0.052, 0.075, 0.30), gunmetal, [0, 0.025, 0.02], null, 'receiver');
    addMesh(THREE, mg, new THREE.BoxGeometry(0.036, 0.11, 0.048), polymer, [0, -0.065, -0.055], [0.28, 0, 0], 'grip');
    addMesh(THREE, mg, new THREE.BoxGeometry(0.032, 0.16, 0.058), gunmetal, [0, -0.105, 0.075], [-0.21, 0, 0], 'magazine');
    addMesh(THREE, mg, new THREE.BoxGeometry(0.046, 0.056, 0.20), polymer, [0, 0.025, 0.25], null, 'handguard');
    addMesh(THREE, mg, new THREE.CylinderGeometry(0.011, 0.011, 0.24, 10), chrome, [0, 0.030, 0.43], [Math.PI / 2, 0, 0], 'barrel');
    addMesh(THREE, mg, new THREE.CylinderGeometry(0.015, 0.015, 0.05, 10), gunmetal, [0, 0.030, 0.55], [Math.PI / 2, 0, 0], 'muzzleBrake');
    addMesh(THREE, mg, new THREE.BoxGeometry(0.032, 0.034, 0.065), gunmetal, [0, 0.095, 0.03], null, 'optic');
    register('MachineGun', mg, [0, 0.030, 0.585]);

    // Rocket Launcher
    var rpg = new THREE.Group();
    rpg.name = 'Visual_RocketLauncher';
    addMesh(THREE, rpg, new THREE.CylinderGeometry(0.055, 0.055, 0.96, 14), olive, [0, 0.06, 0.05], [Math.PI / 2, 0, 0], 'launchTube');
    addMesh(THREE, rpg, new THREE.CylinderGeometry(0.068, 0.056, 0.10, 14), gunmetal, [0, 0.06, -0.45], [Math.PI / 2, 0, 0], 'rearBell');
    addMesh(THREE, rpg, new THREE.CylinderGeometry(0.065, 0.065, 0.09, 14), gunmetal, [0, 0.06, 0.51], [Math.PI / 2, 0, 0], 'frontCollar');
    addMesh(THREE, rpg, new THREE.BoxGeometry(0.04, 0.12, 0.055), polymer, [0, -0.045, -0.02], [0.18, 0, 0], 'triggerGrip');
    addMesh(THREE, rpg, new THREE.BoxGeometry(0.04, 0.11, 0.048), polymer, [0, -0.045, 0.22], null, 'foreGrip');
    addMesh(THREE, rpg, new THREE.CylinderGeometry(0.019, 0.019, 0.18, 10), gunmetal, [-0.085, 0.095, 0.08], [Math.PI / 2, 0, 0], 'sideSight');
    addMesh(THREE, rpg, new THREE.CylinderGeometry(0.038, 0.038, 0.11, 12), warheadRed, [0, 0.06, 0.58], [Math.PI / 2, 0, 0], 'warheadBody');
    addMesh(THREE, rpg, new THREE.ConeGeometry(0.038, 0.10, 12), chrome, [0, 0.06, 0.68], [Math.PI / 2, 0, 0], 'warheadTip');
    register('RocketLauncher', rpg, [0, 0.06, 0.74]);

    // Grenade
    var grenade = new THREE.Group();
    grenade.name = 'Visual_Grenade';
    addMesh(THREE, grenade, new THREE.SphereGeometry(0.046, 12, 10), olive, [0, 0, 0], null, 'body');
    addMesh(THREE, grenade, new THREE.CylinderGeometry(0.017, 0.017, 0.04, 10), gunmetal, [0, 0.056, 0], null, 'fuse');
    addMesh(THREE, grenade, new THREE.BoxGeometry(0.012, 0.075, 0.024), chrome, [0.032, 0.025, 0], [0, 0, -0.26], 'spoon');
    addMesh(THREE, grenade, new THREE.TorusGeometry(0.016, 0.003, 6, 14), brass, [-0.026, 0.066, 0], null, 'pullRing');
    register('Grenade', grenade, [0, 0.02, 0.08]);

    var controller = {
      mount: mount,
      models: models,
      muzzles: muzzles,
      currentWeapon: 'Pistol',
      recoilZ: 0,
      recoilPitch: 0,

      equipWeapon: function (typeOrName) {
        var key = normalizeWeaponKey(typeOrName);
        this.currentWeapon = key;
        var keys = Object.keys(models);
        for (var i = 0; i < keys.length; i++) {
          models[keys[i]].visible = keys[i] === key;
        }
        this.recoilZ = 0;
        this.recoilPitch = 0;
        mount.position.set(0, -0.04, 0.04);
        mount.rotation.set(0, 0, 0);
        return models[key];
      },

      triggerRecoil: function (scale) {
        var s = scale !== undefined ? scale : (this.currentWeapon === 'RocketLauncher' ? 1.8 : 1.0);
        this.recoilZ = -0.055 * s;
        this.recoilPitch = 0.14 * s;
      },

      update: function (dt) {
        dt = dt !== undefined ? clamp(dt, 0, 0.1) : 0.016;
        var t = clamp(dt * 14, 0, 1);
        this.recoilZ = lerp(this.recoilZ, 0, t);
        this.recoilPitch = lerp(this.recoilPitch, 0, t);
        mount.position.set(0, -0.04, 0.04 + this.recoilZ);
        mount.rotation.set(-this.recoilPitch, 0, 0);
      },

      muzzleWorldPos: function (targetVec) {
        var out = targetVec || new THREE.Vector3();
        var muzzle = muzzles[this.currentWeapon] || mount;
        muzzle.updateMatrixWorld(true);
        muzzle.getWorldPosition(out);
        return out;
      }
    };

    controller.equipWeapon('Pistol');
    return controller;
  }

  // =========================================================================
  // 2. MULTI-PART 3D CARS + SUSPENSION PHYSICS + TRAFFIC AI
  // =========================================================================

  var VEHICLE_PRESETS = {
    sedan: {
      label: 'Sedan',
      bodyColor: 0x2563eb,
      length: 4.3,
      width: 1.86,
      chassisHeight: 0.62,
      cabinLength: 2.15,
      cabinHeight: 0.56,
      cabinOffsetZ: -0.15,
      wheelRadius: 0.36,
      wheelWidth: 0.24,
      wheelBaseHalfZ: 1.38,
      trackHalfX: 0.88,
      maxSpeed: 28,
      grip: 1.0,
      hasLightbar: false
    },
    sports: {
      label: 'Sports Car',
      bodyColor: 0xef4444,
      length: 4.4,
      width: 1.94,
      chassisHeight: 0.48,
      cabinLength: 1.85,
      cabinHeight: 0.44,
      cabinOffsetZ: -0.22,
      wheelRadius: 0.35,
      wheelWidth: 0.28,
      wheelBaseHalfZ: 1.42,
      trackHalfX: 0.92,
      maxSpeed: 38,
      grip: 1.15,
      hasLightbar: false
    },
    police: {
      label: 'Police Cruiser',
      bodyColor: 0x0f172a,
      length: 4.45,
      width: 1.90,
      chassisHeight: 0.62,
      cabinLength: 2.20,
      cabinHeight: 0.56,
      cabinOffsetZ: -0.15,
      wheelRadius: 0.37,
      wheelWidth: 0.25,
      wheelBaseHalfZ: 1.42,
      trackHalfX: 0.90,
      maxSpeed: 34,
      grip: 1.08,
      hasLightbar: true
    },
    suv: {
      label: 'Mafia SUV',
      bodyColor: 0x18181b,
      length: 4.65,
      width: 2.02,
      chassisHeight: 0.78,
      cabinLength: 2.75,
      cabinHeight: 0.66,
      cabinOffsetZ: -0.25,
      wheelRadius: 0.43,
      wheelWidth: 0.29,
      wheelBaseHalfZ: 1.48,
      trackHalfX: 0.95,
      maxSpeed: 30,
      grip: 0.98,
      hasLightbar: false
    }
  };

  function getWeatherGrip(weather) {
    var w = String(weather || 'summer').toLowerCase();
    if (w === 'monsoon' || w === 'rain') return 0.65;
    if (w === 'winter' || w === 'snow') return 0.50;
    return 1.0;
  }

  function createVehicle(options) {
    var THREE = getThree();
    options = options || {};

    var rawType = String(options.type || 'sedan').toLowerCase();
    var preset = VEHICLE_PRESETS[rawType] || VEHICLE_PRESETS.sedan;
    var bodyColor = options.color !== undefined ? options.color : preset.bodyColor;

    var paintMat = makeMat(THREE, { color: bodyColor, roughness: 0.28, metalness: 0.65 });
    var darkTrimMat = makeMat(THREE, { color: 0x111827, roughness: 0.72, metalness: 0.25 });
    var glassMat = makeMat(THREE, {
      color: 0x0f172a,
      roughness: 0.12,
      metalness: 0.85,
      transparent: true,
      opacity: 0.78
    });
    var tireMat = makeMat(THREE, { color: 0x090b10, roughness: 0.9, metalness: 0.05 });
    var rimMat = makeMat(THREE, { color: 0xcbd5e1, roughness: 0.24, metalness: 0.92 });
    var headlightMat = makeMat(THREE, {
      color: 0xfef08a,
      emissive: 0xfef08a,
      emissiveIntensity: 1.6,
      roughness: 0.2
    });
    var taillightMat = makeMat(THREE, {
      color: 0xef4444,
      emissive: 0xdc2626,
      emissiveIntensity: 1.4,
      roughness: 0.25
    });
    var coneMat = new THREE.MeshBasicMaterial({
      color: 0xfef3c7,
      transparent: true,
      opacity: 0.14,
      depthWrite: false,
      blending: THREE.AdditiveBlending,
      side: THREE.DoubleSide
    });

    var root = new THREE.Group();
    root.name = 'Vehicle_' + (options.name || rawType);
    if (options.position) {
      root.position.set(options.position[0] || 0, options.position[1] || 0, options.position[2] || 0);
    }

    // Chassis group (pitches & rolls independently of wheels)
    var chassis = new THREE.Group();
    chassis.name = 'chassis';
    var baseClearance = preset.wheelRadius + 0.14;
    chassis.position.set(0, baseClearance, 0);
    root.add(chassis);

    // Lower body
    addMesh(THREE, chassis, new THREE.BoxGeometry(preset.width, preset.chassisHeight, preset.length), paintMat, [0, preset.chassisHeight * 0.5, 0], null, 'body');

    // Police white doors / stripe
    if (rawType === 'police') {
      var whiteMat = makeMat(THREE, { color: 0xf8fafc, roughness: 0.35, metalness: 0.25 });
      addMesh(THREE, chassis, new THREE.BoxGeometry(preset.width + 0.02, preset.chassisHeight * 0.85, preset.cabinLength * 0.85), whiteMat, [0, preset.chassisHeight * 0.5, preset.cabinOffsetZ], null, 'policeDoors');
    }

    // Front & rear bumpers
    addMesh(THREE, chassis, new THREE.BoxGeometry(preset.width + 0.04, 0.20, 0.18), darkTrimMat, [0, 0.14, preset.length * 0.5 - 0.04], null, 'frontBumper');
    addMesh(THREE, chassis, new THREE.BoxGeometry(preset.width + 0.04, 0.20, 0.18), darkTrimMat, [0, 0.14, -preset.length * 0.5 + 0.04], null, 'rearBumper');
    // Grille
    addMesh(THREE, chassis, new THREE.BoxGeometry(preset.width * 0.52, 0.22, 0.05), darkTrimMat, [0, preset.chassisHeight * 0.45, preset.length * 0.5 + 0.01], null, 'grille');

    // Cabin
    var cabinY = preset.chassisHeight + preset.cabinHeight * 0.5 - 0.04;
    addMesh(THREE, chassis, new THREE.BoxGeometry(preset.width * 0.84, preset.cabinHeight, preset.cabinLength), paintMat, [0, cabinY, preset.cabinOffsetZ], null, 'cabin');

    // Tinted windshield (angled front) & rear glass & side windows
    addMesh(THREE, chassis, new THREE.BoxGeometry(preset.width * 0.78, preset.cabinHeight * 0.76, 0.06), glassMat, [0, cabinY + 0.02, preset.cabinOffsetZ + preset.cabinLength * 0.5 + 0.01], [-0.28, 0, 0], 'windshield');
    addMesh(THREE, chassis, new THREE.BoxGeometry(preset.width * 0.78, preset.cabinHeight * 0.72, 0.06), glassMat, [0, cabinY + 0.02, preset.cabinOffsetZ - preset.cabinLength * 0.5 - 0.01], [0.24, 0, 0], 'rearGlass');
    addMesh(THREE, chassis, new THREE.BoxGeometry(preset.width * 0.86, preset.cabinHeight * 0.68, preset.cabinLength * 0.76), glassMat, [0, cabinY + 0.02, preset.cabinOffsetZ], null, 'sideWindows');

    // Sports spoiler
    if (rawType === 'sports') {
      addMesh(THREE, chassis, new THREE.BoxGeometry(preset.width * 0.88, 0.06, 0.26), darkTrimMat, [0, preset.chassisHeight + 0.20, -preset.length * 0.5 + 0.20], null, 'spoilerWing');
      addMesh(THREE, chassis, new THREE.BoxGeometry(0.08, 0.18, 0.12), darkTrimMat, [-0.55, preset.chassisHeight + 0.10, -preset.length * 0.5 + 0.20], null, 'spoilerStrutL');
      addMesh(THREE, chassis, new THREE.BoxGeometry(0.08, 0.18, 0.12), darkTrimMat, [0.55, preset.chassisHeight + 0.10, -preset.length * 0.5 + 0.20], null, 'spoilerStrutR');
    }

    // Headlights + volumetric cones
    var hlY = preset.chassisHeight * 0.56;
    var hlZ = preset.length * 0.5 + 0.01;
    var hlX = preset.width * 0.34;
    addMesh(THREE, chassis, new THREE.BoxGeometry(0.28, 0.12, 0.05), headlightMat, [-hlX, hlY, hlZ], null, 'headlightL');
    addMesh(THREE, chassis, new THREE.BoxGeometry(0.28, 0.12, 0.05), headlightMat, [hlX, hlY, hlZ], null, 'headlightR');

    var coneGeo = new THREE.ConeGeometry(0.95, 5.2, 12, 1, true);
    var coneL = new THREE.Mesh(coneGeo, coneMat);
    coneL.position.set(-hlX, hlY - 0.15, hlZ + 2.6);
    coneL.rotation.x = -Math.PI / 2 - 0.06;
    chassis.add(coneL);

    var coneR = new THREE.Mesh(coneGeo, coneMat);
    coneR.position.set(hlX, hlY - 0.15, hlZ + 2.6);
    coneR.rotation.x = -Math.PI / 2 - 0.06;
    chassis.add(coneR);

    // Taillights
    var tlZ = -preset.length * 0.5 - 0.01;
    addMesh(THREE, chassis, new THREE.BoxGeometry(0.32, 0.12, 0.05), taillightMat, [-hlX, hlY, tlZ], null, 'taillightL');
    addMesh(THREE, chassis, new THREE.BoxGeometry(0.32, 0.12, 0.05), taillightMat, [hlX, hlY, tlZ], null, 'taillightR');

    // Police lightbar
    var lightbarRed = null;
    var lightbarBlue = null;
    if (preset.hasLightbar) {
      var barY = preset.chassisHeight + preset.cabinHeight + 0.02;
      addMesh(THREE, chassis, new THREE.BoxGeometry(0.88, 0.06, 0.20), darkTrimMat, [0, barY, preset.cabinOffsetZ + 0.12], null, 'lightbarBase');
      var redMat = makeMat(THREE, { color: 0xff2222, emissive: 0xff1111, emissiveIntensity: 2.0, roughness: 0.2 });
      var blueMat = makeMat(THREE, { color: 0x3b82f6, emissive: 0x2563eb, emissiveIntensity: 2.0, roughness: 0.2 });
      lightbarRed = addMesh(THREE, chassis, new THREE.BoxGeometry(0.36, 0.08, 0.18), redMat, [-0.22, barY + 0.05, preset.cabinOffsetZ + 0.12], null, 'lightbarRed');
      lightbarBlue = addMesh(THREE, chassis, new THREE.BoxGeometry(0.36, 0.08, 0.18), blueMat, [0.22, barY + 0.05, preset.cabinOffsetZ + 0.12], null, 'lightbarBlue');
    }

    // 4 Separate Wheels (with rim + hub)
    var wheels = [];
    var wheelPositions = [
      { name: 'FL', x: -preset.trackHalfX, z: preset.wheelBaseHalfZ, front: true },
      { name: 'FR', x: preset.trackHalfX, z: preset.wheelBaseHalfZ, front: true },
      { name: 'RL', x: -preset.trackHalfX, z: -preset.wheelBaseHalfZ, front: false },
      { name: 'RR', x: preset.trackHalfX, z: -preset.wheelBaseHalfZ, front: false }
    ];

    for (var i = 0; i < wheelPositions.length; i++) {
      var wp = wheelPositions[i];
      var steerPivot = new THREE.Group();
      steerPivot.name = 'wheelPivot_' + wp.name;
      steerPivot.position.set(wp.x, preset.wheelRadius, wp.z);
      root.add(steerPivot);

      var spinGroup = new THREE.Group();
      spinGroup.name = 'wheelSpin_' + wp.name;
      steerPivot.add(spinGroup);

      addMesh(THREE, spinGroup, new THREE.CylinderGeometry(preset.wheelRadius, preset.wheelRadius, preset.wheelWidth, 16), tireMat, [0, 0, 0], [0, 0, Math.PI / 2], 'tire');
      addMesh(THREE, spinGroup, new THREE.CylinderGeometry(preset.wheelRadius * 0.62, preset.wheelRadius * 0.62, preset.wheelWidth + 0.02, 12), rimMat, [0, 0, 0], [0, 0, Math.PI / 2], 'rim');
      addMesh(THREE, spinGroup, new THREE.BoxGeometry(preset.wheelWidth + 0.03, preset.wheelRadius * 0.9, 0.06), darkTrimMat, [0, 0, 0], null, 'spokeA');
      addMesh(THREE, spinGroup, new THREE.BoxGeometry(preset.wheelWidth + 0.03, 0.06, preset.wheelRadius * 0.9), darkTrimMat, [0, 0, 0], null, 'spokeB');

      wheels.push({
        name: wp.name,
        isFront: wp.front,
        pivot: steerPivot,
        spinGroup: spinGroup,
        baseY: preset.wheelRadius,
        offsetY: 0,
        velY: 0
      });
    }

    return {
      type: rawType,
      label: preset.label,
      root: root,
      chassis: chassis,
      wheels: wheels,
      preset: preset,
      baseClearance: baseClearance,
      lightbarRed: lightbarRed,
      lightbarBlue: lightbarBlue,
      hasNpcDriver: !!options.hasNpcDriver,
      isStolen: false,
      speed: 0,
      steerAngle: 0,
      pitch: 0,
      roll: 0,
      sirenPhase: 0,
      waypoints: options.waypoints || null,
      waypointIndex: 0
    };
  }

  function updateVehicleSuspension(vehicle, params) {
    if (!vehicle || !vehicle.chassis) return;
    params = params || {};

    var dt = params.dt !== undefined ? clamp(params.dt, 0.001, 0.1) : 0.016;
    var speed = params.speed !== undefined ? params.speed : vehicle.speed;
    var accel = params.accel !== undefined ? params.accel : 0;
    var steer = params.steer !== undefined ? clamp(params.steer, -1, 1) : 0;
    var grip = getWeatherGrip(params.weather);

    // Target chassis pitch (dive under braking, squat under accel) & roll (cornering G)
    var targetPitch = clamp(-accel * 0.018, -0.075, 0.075);
    var lateralG = (speed / Math.max(10, vehicle.preset.maxSpeed)) * steer * grip;
    var targetRoll = clamp(lateralG * 0.11, -0.10, 0.10);

    var springRate = clamp(dt * 10, 0, 1);
    vehicle.pitch = lerp(vehicle.pitch, targetPitch, springRate);
    vehicle.roll = lerp(vehicle.roll, targetRoll, springRate);

    // Subtle engine/road vibration bounce
    var roadRipple = Math.sin(Date.now() * 0.018) * clamp(Math.abs(speed) / 35, 0, 1) * 0.015;
    vehicle.chassis.rotation.x = vehicle.pitch;
    vehicle.chassis.rotation.z = vehicle.roll;
    vehicle.chassis.position.y = vehicle.baseClearance + roadRipple;

    // Wheel spin, steering & per-wheel vertical bounce
    var wheelCircumference = Math.max(0.5, 2 * Math.PI * vehicle.preset.wheelRadius);
    var spinDelta = (speed / wheelCircumference) * Math.PI * 2 * dt;
    var targetSteerAngle = steer * 0.48;
    vehicle.steerAngle = lerp(vehicle.steerAngle, targetSteerAngle, clamp(dt * 12, 0, 1));

    for (var i = 0; i < vehicle.wheels.length; i++) {
      var w = vehicle.wheels[i];
      if (w.isFront) {
        w.pivot.rotation.y = vehicle.steerAngle;
      }
      w.spinGroup.rotation.x += spinDelta;

      // Spring-damper vertical bounce per wheel
      var targetWheelBounce = Math.sin(Date.now() * 0.024 + i * 1.7) * clamp(Math.abs(speed) / 40, 0, 1) * 0.022;
      var springForce = (targetWheelBounce - w.offsetY) * 120 - w.velY * 14;
      w.velY += springForce * dt;
      w.offsetY = clamp(w.offsetY + w.velY * dt, -0.09, 0.09);
      w.pivot.position.y = w.baseY + w.offsetY;
    }

    // Police lightbar flash
    if (vehicle.lightbarRed && vehicle.lightbarBlue) {
      vehicle.sirenPhase += dt * 10;
      var flashRed = Math.sin(vehicle.sirenPhase) > 0;
      vehicle.lightbarRed.material.emissiveIntensity = flashRed ? 2.6 : 0.2;
      vehicle.lightbarBlue.material.emissiveIntensity = flashRed ? 0.2 : 2.6;
    }

    return {
      grip: grip * vehicle.preset.grip,
      pitch: vehicle.pitch,
      roll: vehicle.roll
    };
  }

  function updateTrafficCar(vehicle, dt, context) {
    if (!vehicle || !vehicle.root || !vehicle.hasNpcDriver || vehicle.isStolen) {
      return { stopped: true, reason: 'no_driver' };
    }

    dt = clamp(dt || 0.016, 0.001, 0.1);
    context = context || {};

    var cruiseSpeed = context.cruiseSpeed !== undefined ? context.cruiseSpeed : 11.5;
    var shouldStop = false;
    var stopReason = '';

    var pos = vehicle.root.position;
    var forwardX = Math.sin(vehicle.root.rotation.y);
    var forwardZ = Math.cos(vehicle.root.rotation.y);

    // Check traffic signals (Red light in Galaxy City)
    var signals = context.trafficSignals;
    if (signals && signals.length) {
      for (var s = 0; s < signals.length; s++) {
        var sig = signals[s];
        if (!sig) continue;
        var isRed = sig.state === 'red' || sig.isRed === true;
        if (!isRed) continue;
        var sigPos = sig.position || (sig.mesh && sig.mesh.position);
        if (!sigPos) continue;
        var dx = sigPos.x - pos.x;
        var dz = sigPos.z - pos.z;
        var dist = Math.sqrt(dx * dx + dz * dz);
        var dot = dx * forwardX + dz * forwardZ;
        if (dist < 14 && dot > 1.5) {
          shouldStop = true;
          stopReason = 'red_signal';
          break;
        }
      }
    }

    // Check player or other vehicles ahead
    if (!shouldStop && context.playerPos) {
      var pdx = context.playerPos.x - pos.x;
      var pdz = context.playerPos.z - pos.z;
      var pDist = Math.sqrt(pdx * pdx + pdz * pdz);
      var pDot = pdx * forwardX + pdz * forwardZ;
      if (pDist < 9.5 && pDot > 2.0) {
        shouldStop = true;
        stopReason = 'player_ahead';
      }
    }

    if (!shouldStop && context.allVehicles) {
      for (var v = 0; v < context.allVehicles.length; v++) {
        var other = context.allVehicles[v];
        if (!other || other === vehicle || !other.root) continue;
        var vdx = other.root.position.x - pos.x;
        var vdz = other.root.position.z - pos.z;
        var vDist = Math.sqrt(vdx * vdx + vdz * vdz);
        var vDot = vdx * forwardX + vdz * forwardZ;
        if (vDist < 10.0 && vDot > 2.5) {
          shouldStop = true;
          stopReason = 'vehicle_ahead';
          break;
        }
      }
    }

    var targetSpeed = shouldStop ? 0 : cruiseSpeed;
    var prevSpeed = vehicle.speed;
    vehicle.speed = lerp(vehicle.speed, targetSpeed, clamp(dt * (shouldStop ? 6 : 2.5), 0, 1));
    var accel = (vehicle.speed - prevSpeed) / dt;

    var steerInput = 0;
    var waypoints = vehicle.waypoints || context.roadWaypoints;
    if (waypoints && waypoints.length > 0) {
      var wp = waypoints[vehicle.waypointIndex % waypoints.length];
      var wx = wp.x !== undefined ? wp.x : wp[0];
      var wz = wp.z !== undefined ? wp.z : wp[2];
      var tx = wx - pos.x;
      var tz = wz - pos.z;
      var distWp = Math.sqrt(tx * tx + tz * tz);
      if (distWp < 4.5) {
        vehicle.waypointIndex = (vehicle.waypointIndex + 1) % waypoints.length;
      } else {
        var desiredYaw = Math.atan2(tx, tz);
        var yawDiff = desiredYaw - vehicle.root.rotation.y;
        while (yawDiff > Math.PI) yawDiff -= Math.PI * 2;
        while (yawDiff < -Math.PI) yawDiff += Math.PI * 2;
        steerInput = clamp(yawDiff * 1.4, -1, 1);
        vehicle.root.rotation.y += clamp(yawDiff, -2.2 * dt, 2.2 * dt);
      }
    }

    var fx = Math.sin(vehicle.root.rotation.y);
    var fz = Math.cos(vehicle.root.rotation.y);
    pos.x += fx * vehicle.speed * dt;
    pos.z += fz * vehicle.speed * dt;

    updateVehicleSuspension(vehicle, {
      speed: vehicle.speed,
      accel: accel,
      steer: steerInput,
      weather: context.weather,
      dt: dt
    });

    return {
      stopped: shouldStop,
      reason: stopReason,
      speed: vehicle.speed
    };
  }

  // =========================================================================
  // 3. NPC PEDESTRIANS
  // =========================================================================

  var PED_SHIRTS = [0x2563eb, 0xdc2626, 0x16a34a, 0xd97706, 0x7c3aed, 0xe2e8f0, 0x0d9488];
  var PED_PANTS = [0x1e293b, 0x292524, 0x0f172a, 0x3f3f46];
  var PED_SKINS = [0xe0ac8b, 0xc6865c, 0x8d5524, 0xf1c27d];

  function createPedestrian(options) {
    options = options || {};
    var idx = Math.floor(Math.random() * 1000);
    var rig = createHumanoidCharacter({
      name: options.name || 'Pedestrian_' + idx,
      scale: options.scale !== undefined ? options.scale : 0.94,
      shirtColor: options.shirtColor !== undefined ? options.shirtColor : PED_SHIRTS[idx % PED_SHIRTS.length],
      pantsColor: options.pantsColor !== undefined ? options.pantsColor : PED_PANTS[idx % PED_PANTS.length],
      skinColor: options.skinColor !== undefined ? options.skinColor : PED_SKINS[idx % PED_SKINS.length],
      hairColor: options.hairColor !== undefined ? options.hairColor : 0x18120e
    });

    var spawnX = options.x !== undefined ? options.x : (options.position ? options.position[0] : 0);
    var spawnY = options.y !== undefined ? options.y : (options.position ? options.position[1] : 0);
    var spawnZ = options.z !== undefined ? options.z : (options.position ? options.position[2] : 0);
    rig.root.position.set(spawnX, spawnY, spawnZ);

    var ped = {
      rig: rig,
      root: rig.root,
      spawnPos: { x: spawnX, y: spawnY, z: spawnZ },
      waypoints: options.waypoints || null,
      waypointIndex: 0,
      targetPos: { x: spawnX + (Math.random() - 0.5) * 14, z: spawnZ + (Math.random() - 0.5) * 14 },
      wanderRadius: options.wanderRadius !== undefined ? options.wanderRadius : 16,
      walkSpeed: options.walkSpeed !== undefined ? options.walkSpeed : 2.1,
      panicSpeed: options.panicSpeed !== undefined ? options.panicSpeed : 6.4,
      health: options.health !== undefined ? options.health : 50,
      maxHealth: options.health !== undefined ? options.health : 50,
      cashDrop: options.cashDrop !== undefined ? options.cashDrop : (20 + Math.floor(Math.random() * 45)),
      state: 'walking',
      panicTimer: 0,
      isDead: false,
      deathTimer: 0
    };

    return ped;
  }

  function alertPedestriansToDanger(pedestrians, dangerPos, radius) {
    if (!pedestrians || !dangerPos) return;
    var r = radius !== undefined ? radius : 32;
    var rSq = r * r;
    for (var i = 0; i < pedestrians.length; i++) {
      var ped = pedestrians[i];
      if (!ped || ped.isDead || !ped.root) continue;
      var dx = ped.root.position.x - dangerPos.x;
      var dz = ped.root.position.z - dangerPos.z;
      if (dx * dx + dz * dz <= rSq) {
        ped.state = 'panicking';
        ped.panicTimer = 6.5;
        var len = Math.sqrt(dx * dx + dz * dz) || 1;
        var jitter = (Math.random() - 0.5) * 0.6;
        var dirX = dx / len + jitter;
        var dirZ = dz / len - jitter;
        var dLen = Math.sqrt(dirX * dirX + dirZ * dirZ) || 1;
        ped.targetPos = {
          x: ped.root.position.x + (dirX / dLen) * 24,
          z: ped.root.position.z + (dirZ / dLen) * 24
        };
      }
    }
  }

  function damagePedestrian(ped, amount) {
    if (!ped || ped.isDead || amount <= 0) {
      return { killed: false, cashReward: 0 };
    }
    ped.health = Math.max(0, ped.health - amount);
    ped.state = 'panicking';
    ped.panicTimer = 7.0;

    if (ped.health <= 0) {
      ped.isDead = true;
      ped.state = 'dead';
      ped.deathTimer = 0;
      return {
        killed: true,
        cashReward: ped.cashDrop,
        position: ped.root ? ped.root.position.clone() : null
      };
    }
    return { killed: false, cashReward: 0 };
  }

  function updatePedestrians(pedestrians, dt, context) {
    if (!pedestrians) return;
    dt = clamp(dt || 0.016, 0.001, 0.1);
    context = context || {};

    for (var i = 0; i < pedestrians.length; i++) {
      var ped = pedestrians[i];
      if (!ped || !ped.root) continue;

      if (ped.isDead) {
        ped.deathTimer += dt;
        // Smooth fall-over onto the sidewalk
        ped.root.rotation.x = lerp(ped.root.rotation.x, Math.PI * 0.5, clamp(dt * 8, 0, 1));
        ped.root.position.y = lerp(ped.root.position.y, ped.spawnPos.y + 0.16, clamp(dt * 8, 0, 1));
        continue;
      }

      if (ped.state === 'panicking') {
        ped.panicTimer -= dt;
        if (ped.panicTimer <= 0) {
          ped.state = 'walking';
        }
      }

      var speed = ped.state === 'panicking' ? ped.panicSpeed : ped.walkSpeed;
      var pos = ped.root.position;
      var tx = ped.targetPos.x - pos.x;
      var tz = ped.targetPos.z - pos.z;
      var dist = Math.sqrt(tx * tx + tz * tz);

      if (dist < 1.2) {
        if (ped.waypoints && ped.waypoints.length > 0 && ped.state !== 'panicking') {
          var wp = ped.waypoints[ped.waypointIndex % ped.waypoints.length];
          ped.waypointIndex = (ped.waypointIndex + 1) % ped.waypoints.length;
          ped.targetPos = {
            x: wp.x !== undefined ? wp.x : wp[0],
            z: wp.z !== undefined ? wp.z : wp[2]
          };
        } else if (ped.state === 'panicking') {
          var fx = Math.sin(ped.root.rotation.y);
          var fz = Math.cos(ped.root.rotation.y);
          ped.targetPos = { x: pos.x + fx * 18, z: pos.z + fz * 18 };
        } else {
          var ang = Math.random() * Math.PI * 2;
          var r = Math.random() * ped.wanderRadius;
          ped.targetPos = {
            x: ped.spawnPos.x + Math.cos(ang) * r,
            z: ped.spawnPos.z + Math.sin(ang) * r
          };
        }
      } else {
        var nx = tx / dist;
        var nz = tz / dist;
        var targetYaw = Math.atan2(nx, nz);
        var diff = targetYaw - ped.root.rotation.y;
        while (diff > Math.PI) diff -= Math.PI * 2;
        while (diff < -Math.PI) diff += Math.PI * 2;
        ped.root.rotation.y += clamp(diff, -8 * dt, 8 * dt);

        pos.x += nx * speed * dt;
        pos.z += nz * speed * dt;
      }

      animateHumanoid(ped.rig, speed / ped.panicSpeed, false, false, dt);
    }
  }

  // Export onto window.HurricaneWeb.Entities
  HurricaneWeb.Entities = {
    createHumanoidCharacter: createHumanoidCharacter,
    animateHumanoid: animateHumanoid,
    attachWeaponVisuals: attachWeaponVisuals,
    createVehicle: createVehicle,
    updateVehicleSuspension: updateVehicleSuspension,
    updateTrafficCar: updateTrafficCar,
    getWeatherGrip: getWeatherGrip,
    createPedestrian: createPedestrian,
    updatePedestrians: updatePedestrians,
    alertPedestriansToDanger: alertPedestriansToDanger,
    damagePedestrian: damagePedestrian
  };
})(typeof window !== 'undefined' ? window : globalThis);
