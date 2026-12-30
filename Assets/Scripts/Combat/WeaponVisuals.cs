using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hurricane.Combat
{
    /// <summary>
    /// Builds and manages multi-part procedural 3D weapon meshes (Pistol, MachineGun, RocketLauncher, Grenade)
    /// attached to the player's right hand / weapon mount. Subscribes to WeaponInventory.OnWeaponEquipped
    /// and exposes CurrentMuzzlePoint for muzzle flash & projectile spawning.
    /// </summary>
    public class WeaponVisuals : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private WeaponInventory weaponInventory;
        [SerializeField] private Transform weaponMount;

        [Header("Default Mount Offset (used if no hand/socket found)")]
        [SerializeField] private Vector3 defaultMountLocalPosition = new Vector3(0.32f, 1.18f, 0.38f);
        [SerializeField] private Vector3 defaultMountLocalEuler = Vector3.zero;

        [Header("Recoil Feel")]
        [SerializeField] private float recoilKickBack = 0.06f;
        [SerializeField] private float recoilKickUpAngle = 6f;
        [SerializeField] private float recoilRecoverySpeed = 14f;

        private readonly Dictionary<WeaponType, GameObject> _weaponModels = new Dictionary<WeaponType, GameObject>();
        private readonly Dictionary<WeaponType, Transform> _muzzlePoints = new Dictionary<WeaponType, Transform>();

        private Material _gunmetalMat;
        private Material _darkPolymerMat;
        private Material _chromeMat;
        private Material _oliveDrabMat;
        private Material _brassMat;
        private Material _warheadRedMat;

        private Vector3 _recoilOffset;
        private float _recoilPitch;
        private bool _initialized;

        public Transform CurrentMuzzlePoint { get; private set; }
        public WeaponType CurrentWeaponType { get; private set; } = WeaponType.Pistol;
        public GameObject CurrentWeaponObject { get; private set; }
        public Transform WeaponMount => weaponMount;

        /// <summary>
        /// Fired whenever the visible 3D weapon model swaps: (weaponType, currentMuzzlePoint).
        /// </summary>
        public event Action<WeaponType, Transform> OnWeaponVisualSwapped;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            if (weaponInventory != null)
            {
                weaponInventory.OnWeaponEquipped += HandleWeaponEquipped;
                weaponInventory.OnWeaponFired += HandleWeaponFired;
            }
        }

        private void Start()
        {
            EnsureInitialized();
            WeaponType initialType = weaponInventory != null ? weaponInventory.CurrentWeaponType : WeaponType.Pistol;
            EquipVisual(initialType);
        }

        private void OnDisable()
        {
            if (weaponInventory != null)
            {
                weaponInventory.OnWeaponEquipped -= HandleWeaponEquipped;
                weaponInventory.OnWeaponFired -= HandleWeaponFired;
            }
        }

        private void Update()
        {
            if (CurrentWeaponObject == null) return;

            if (_recoilOffset.sqrMagnitude > 0.00001f || Mathf.Abs(_recoilPitch) > 0.01f)
            {
                _recoilOffset = Vector3.Lerp(_recoilOffset, Vector3.zero, recoilRecoverySpeed * Time.deltaTime);
                _recoilPitch = Mathf.Lerp(_recoilPitch, 0f, recoilRecoverySpeed * Time.deltaTime);
                CurrentWeaponObject.transform.localPosition = _recoilOffset;
                CurrentWeaponObject.transform.localRotation = Quaternion.Euler(-_recoilPitch, 0f, 0f);
            }
        }

        /// <summary>
        /// Assigns a new hand/weapon mount transform and re-parents built weapon models to it.
        /// </summary>
        public void SetWeaponMount(Transform mount)
        {
            if (mount == null) return;
            weaponMount = mount;
            foreach (var kvp in _weaponModels)
            {
                if (kvp.Value != null)
                {
                    kvp.Value.transform.SetParent(weaponMount, false);
                }
            }
        }

        /// <summary>
        /// Swaps the active visible 3D weapon model and updates CurrentMuzzlePoint.
        /// </summary>
        public void EquipVisual(WeaponType type)
        {
            EnsureInitialized();
            CurrentWeaponType = type;

            foreach (var kvp in _weaponModels)
            {
                if (kvp.Value != null)
                {
                    kvp.Value.SetActive(kvp.Key == type);
                }
            }

            _weaponModels.TryGetValue(type, out GameObject activeObj);
            _muzzlePoints.TryGetValue(type, out Transform muzzle);

            CurrentWeaponObject = activeObj;
            CurrentMuzzlePoint = muzzle != null ? muzzle : weaponMount;
            _recoilOffset = Vector3.zero;
            _recoilPitch = 0f;

            if (CurrentWeaponObject != null)
            {
                CurrentWeaponObject.transform.localPosition = Vector3.zero;
                CurrentWeaponObject.transform.localRotation = Quaternion.identity;
            }

            OnWeaponVisualSwapped?.Invoke(type, CurrentMuzzlePoint);
        }

        private void HandleWeaponEquipped(WeaponType type)
        {
            EquipVisual(type);
        }

        private void HandleWeaponFired(WeaponType type)
        {
            float scale = type == WeaponType.RocketLauncher ? 1.8f : (type == WeaponType.Grenade ? 0.4f : 1.0f);
            _recoilOffset = new Vector3(0f, 0f, -recoilKickBack * scale);
            _recoilPitch = recoilKickUpAngle * scale;
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            if (weaponInventory == null)
            {
                weaponInventory = GetComponent<WeaponInventory>() ?? GetComponentInParent<WeaponInventory>();
                if (weaponInventory == null)
                    weaponInventory = FindFirstObjectByType<WeaponInventory>();
            }

            ResolveOrCreateWeaponMount();
            CreateMaterials();
            BuildAllWeaponModels();
        }

        private void ResolveOrCreateWeaponMount()
        {
            if (weaponMount != null) return;

            string[] candidateNames = { "WeaponHoldSocket", "WeaponSocket", "RightHand", "Hand_R", "RightHandMount" };
            Transform[] children = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                Transform t = children[i];
                for (int c = 0; c < candidateNames.Length; c++)
                {
                    if (string.Equals(t.name, candidateNames[c], StringComparison.OrdinalIgnoreCase))
                    {
                        weaponMount = t;
                        return;
                    }
                }
            }

            GameObject mountObj = new GameObject("WeaponMount");
            mountObj.transform.SetParent(transform, false);
            mountObj.transform.localPosition = defaultMountLocalPosition;
            mountObj.transform.localEulerAngles = defaultMountLocalEuler;
            weaponMount = mountObj.transform;
        }

        private void CreateMaterials()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            _gunmetalMat = CreatePbrMaterial(shader, new Color(0.16f, 0.17f, 0.19f), 0.85f, 0.62f);
            _darkPolymerMat = CreatePbrMaterial(shader, new Color(0.08f, 0.08f, 0.09f), 0.12f, 0.35f);
            _chromeMat = CreatePbrMaterial(shader, new Color(0.68f, 0.70f, 0.73f), 0.95f, 0.82f);
            _oliveDrabMat = CreatePbrMaterial(shader, new Color(0.22f, 0.27f, 0.17f), 0.25f, 0.38f);
            _brassMat = CreatePbrMaterial(shader, new Color(0.76f, 0.58f, 0.22f), 0.88f, 0.70f);
            _warheadRedMat = CreatePbrMaterial(shader, new Color(0.62f, 0.14f, 0.12f), 0.35f, 0.45f);
        }

        private void BuildAllWeaponModels()
        {
            BuildPistol();
            BuildMachineGun();
            BuildRocketLauncher();
            BuildGrenade();
        }

        private void BuildPistol()
        {
            GameObject root = CreateWeaponRoot("Visual_Pistol");

            // Polymer grip
            AddPart(root.transform, "Grip", PrimitiveType.Cube, new Vector3(0f, -0.055f, -0.035f), new Vector3(0.034f, 0.115f, 0.048f), new Vector3(14f, 0f, 0f), _darkPolymerMat);
            // Frame
            AddPart(root.transform, "Frame", PrimitiveType.Cube, new Vector3(0f, 0.005f, 0.045f), new Vector3(0.034f, 0.030f, 0.19f), Vector3.zero, _darkPolymerMat);
            // Trigger guard
            AddPart(root.transform, "TriggerGuard", PrimitiveType.Cube, new Vector3(0f, -0.024f, 0.02f), new Vector3(0.020f, 0.028f, 0.055f), Vector3.zero, _darkPolymerMat);
            // Metallic slide
            AddPart(root.transform, "Slide", PrimitiveType.Cube, new Vector3(0f, 0.032f, 0.048f), new Vector3(0.036f, 0.034f, 0.205f), Vector3.zero, _gunmetalMat);
            // Barrel tip
            AddPart(root.transform, "Barrel", PrimitiveType.Cylinder, new Vector3(0f, 0.030f, 0.155f), new Vector3(0.018f, 0.035f, 0.018f), new Vector3(90f, 0f, 0f), _chromeMat);
            // Sights
            AddPart(root.transform, "RearSight", PrimitiveType.Cube, new Vector3(0f, 0.054f, -0.042f), new Vector3(0.024f, 0.012f, 0.012f), Vector3.zero, _gunmetalMat);
            AddPart(root.transform, "FrontSight", PrimitiveType.Cube, new Vector3(0f, 0.054f, 0.138f), new Vector3(0.008f, 0.012f, 0.010f), Vector3.zero, _chromeMat);

            RegisterWeapon(WeaponType.Pistol, root, new Vector3(0f, 0.030f, 0.195f));
        }

        private void BuildMachineGun()
        {
            GameObject root = CreateWeaponRoot("Visual_MachineGun");

            // Stock
            AddPart(root.transform, "Stock", PrimitiveType.Cube, new Vector3(0f, -0.005f, -0.22f), new Vector3(0.042f, 0.085f, 0.20f), Vector3.zero, _darkPolymerMat);
            // Receiver
            AddPart(root.transform, "Receiver", PrimitiveType.Cube, new Vector3(0f, 0.025f, 0.02f), new Vector3(0.052f, 0.075f, 0.30f), Vector3.zero, _gunmetalMat);
            // Pistol grip
            AddPart(root.transform, "Grip", PrimitiveType.Cube, new Vector3(0f, -0.065f, -0.055f), new Vector3(0.036f, 0.11f, 0.048f), new Vector3(16f, 0f, 0f), _darkPolymerMat);
            // Magazine
            AddPart(root.transform, "Magazine", PrimitiveType.Cube, new Vector3(0f, -0.105f, 0.075f), new Vector3(0.032f, 0.16f, 0.058f), new Vector3(-12f, 0f, 0f), _gunmetalMat);
            // Handguard / Shroud
            AddPart(root.transform, "Handguard", PrimitiveType.Cube, new Vector3(0f, 0.025f, 0.25f), new Vector3(0.046f, 0.056f, 0.20f), Vector3.zero, _darkPolymerMat);
            // Barrel
            AddPart(root.transform, "Barrel", PrimitiveType.Cylinder, new Vector3(0f, 0.030f, 0.43f), new Vector3(0.022f, 0.12f, 0.022f), new Vector3(90f, 0f, 0f), _chromeMat);
            // Muzzle brake
            AddPart(root.transform, "MuzzleBrake", PrimitiveType.Cylinder, new Vector3(0f, 0.030f, 0.55f), new Vector3(0.030f, 0.028f, 0.030f), new Vector3(90f, 0f, 0f), _gunmetalMat);
            // Top optic rail & sight
            AddPart(root.transform, "OpticRail", PrimitiveType.Cube, new Vector3(0f, 0.072f, 0.03f), new Vector3(0.026f, 0.016f, 0.18f), Vector3.zero, _darkPolymerMat);
            AddPart(root.transform, "OpticHousing", PrimitiveType.Cube, new Vector3(0f, 0.095f, 0.03f), new Vector3(0.032f, 0.034f, 0.065f), Vector3.zero, _gunmetalMat);

            RegisterWeapon(WeaponType.MachineGun, root, new Vector3(0f, 0.030f, 0.585f));
        }

        private void BuildRocketLauncher()
        {
            GameObject root = CreateWeaponRoot("Visual_RocketLauncher");

            // Main launch tube
            AddPart(root.transform, "LaunchTube", PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0.05f), new Vector3(0.11f, 0.48f, 0.11f), new Vector3(90f, 0f, 0f), _oliveDrabMat);
            // Rear exhaust bell
            AddPart(root.transform, "RearBell", PrimitiveType.Cylinder, new Vector3(0f, 0.06f, -0.45f), new Vector3(0.135f, 0.05f, 0.135f), new Vector3(90f, 0f, 0f), _gunmetalMat);
            // Front collar
            AddPart(root.transform, "FrontCollar", PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0.51f), new Vector3(0.13f, 0.045f, 0.13f), new Vector3(90f, 0f, 0f), _gunmetalMat);
            // Grips
            AddPart(root.transform, "TriggerGrip", PrimitiveType.Cube, new Vector3(0f, -0.045f, -0.02f), new Vector3(0.040f, 0.12f, 0.055f), new Vector3(10f, 0f, 0f), _darkPolymerMat);
            AddPart(root.transform, "ForeGrip", PrimitiveType.Cube, new Vector3(0f, -0.045f, 0.22f), new Vector3(0.040f, 0.11f, 0.048f), Vector3.zero, _darkPolymerMat);
            // Side optical sight
            AddPart(root.transform, "SideSight", PrimitiveType.Cylinder, new Vector3(-0.085f, 0.095f, 0.08f), new Vector3(0.038f, 0.09f, 0.038f), new Vector3(90f, 0f, 0f), _gunmetalMat);
            // Loaded warhead tip
            AddPart(root.transform, "WarheadBody", PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0.58f), new Vector3(0.075f, 0.055f, 0.075f), new Vector3(90f, 0f, 0f), _warheadRedMat);
            AddPart(root.transform, "WarheadTip", PrimitiveType.Sphere, new Vector3(0f, 0.06f, 0.64f), new Vector3(0.075f, 0.075f, 0.09f), Vector3.zero, _chromeMat);

            RegisterWeapon(WeaponType.RocketLauncher, root, new Vector3(0f, 0.06f, 0.69f));
        }

        private void BuildGrenade()
        {
            GameObject root = CreateWeaponRoot("Visual_Grenade");

            // Main body
            AddPart(root.transform, "Body", PrimitiveType.Sphere, Vector3.zero, new Vector3(0.085f, 0.105f, 0.085f), Vector3.zero, _oliveDrabMat);
            // Fuse collar
            AddPart(root.transform, "FuseCollar", PrimitiveType.Cylinder, new Vector3(0f, 0.058f, 0f), new Vector3(0.034f, 0.020f, 0.034f), Vector3.zero, _gunmetalMat);
            // Safety spoon
            AddPart(root.transform, "SafetySpoon", PrimitiveType.Cube, new Vector3(0.032f, 0.025f, 0f), new Vector3(0.012f, 0.075f, 0.024f), new Vector3(0f, 0f, -15f), _chromeMat);
            // Pull ring
            AddPart(root.transform, "PullRing", PrimitiveType.Cylinder, new Vector3(-0.026f, 0.066f, 0f), new Vector3(0.028f, 0.004f, 0.028f), new Vector3(90f, 0f, 0f), _brassMat);

            RegisterWeapon(WeaponType.Grenade, root, new Vector3(0f, 0.02f, 0.08f));
        }

        private GameObject CreateWeaponRoot(string objName)
        {
            GameObject root = new GameObject(objName);
            root.transform.SetParent(weaponMount, false);
            root.SetActive(false);
            return root;
        }

        private void RegisterWeapon(WeaponType type, GameObject root, Vector3 muzzleLocalPos)
        {
            GameObject muzzleObj = new GameObject("MuzzlePoint");
            muzzleObj.transform.SetParent(root.transform, false);
            muzzleObj.transform.localPosition = muzzleLocalPos;
            muzzleObj.transform.localRotation = Quaternion.identity;

            _weaponModels[type] = root;
            _muzzlePoints[type] = muzzleObj.transform;
        }

        private static GameObject AddPart(
            Transform parent,
            string partName,
            PrimitiveType primitive,
            Vector3 localPos,
            Vector3 localScale,
            Vector3 localEuler,
            Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(primitive);
            go.name = partName;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.transform.localEulerAngles = localEuler;

            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                Destroy(col);
            }

            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            return go;
        }

        private static Material CreatePbrMaterial(Shader shader, Color color, float metallic, float smoothness)
        {
            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
            return mat;
        }
    }
}
