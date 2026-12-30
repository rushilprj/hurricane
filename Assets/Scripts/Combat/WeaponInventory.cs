using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Manages player's owned weapons, ammo, switching, and firing.
/// Default Pistol is always owned. Machine Gun, Rocket Launcher, and Grenade are purchasable.
/// </summary>
public class WeaponInventory : MonoBehaviour
{
    [Header("Weapon Definitions")]
    [Tooltip("Optional ScriptableObject configs. Missing weapon types are auto-created with default stats.")]
    [SerializeField] private List<WeaponData> weaponConfigs = new List<WeaponData>();

    [Header("Mount & Raycast")]
    [SerializeField] private Transform weaponMuzzlePoint;
    [SerializeField] private Transform weaponHoldSocket;
    [SerializeField] private LayerMask hitMask = ~0;
    [SerializeField] private AudioSource audioSource;

    private readonly Dictionary<WeaponType, WeaponData> _dataByType = new Dictionary<WeaponType, WeaponData>();
    private readonly List<WeaponType> _ownedWeapons = new List<WeaponType>();
    private readonly Dictionary<WeaponType, int> _ammoByType = new Dictionary<WeaponType, int>();

    private WeaponType _currentWeapon = WeaponType.Pistol;
    private float _nextFireTime;
    private GameObject _activeWeaponModel;

    public WeaponType CurrentWeaponType => _currentWeapon;
    public WeaponData CurrentWeaponData => GetWeaponData(_currentWeapon);
    public IReadOnlyList<WeaponType> OwnedWeapons => _ownedWeapons;

    // Events
    public static event Action<Vector3, Vector3> OnAnyMuzzleFlash;
    public static event Action<Vector3, Vector3> OnAnyBulletHit;
    public event Action<WeaponType> OnWeaponEquipped;
    public event Action<WeaponType> OnWeaponUnlocked;
    public event Action<WeaponType, int> OnAmmoChanged;
    public event Action<WeaponType> OnWeaponFired;

    private void Awake()
    {
        InitializeWeapons();
    }

    private void InitializeWeapons()
    {
        _dataByType.Clear();
        foreach (WeaponData data in weaponConfigs)
        {
            if (data != null && !_dataByType.ContainsKey(data.weaponType))
                _dataByType[data.weaponType] = data;
        }

        // Ensure all 4 core weapon types exist
        foreach (WeaponType type in Enum.GetValues(typeof(WeaponType)))
        {
            if (!_dataByType.ContainsKey(type))
                _dataByType[type] = WeaponData.CreateDefault(type);
        }

        // Default Pistol is always owned
        if (!_ownedWeapons.Contains(WeaponType.Pistol))
            _ownedWeapons.Add(WeaponType.Pistol);

        foreach (var kvp in _dataByType)
        {
            if (kvp.Value.alwaysOwned && !_ownedWeapons.Contains(kvp.Key))
                _ownedWeapons.Add(kvp.Key);

            if (!_ammoByType.ContainsKey(kvp.Key))
                _ammoByType[kvp.Key] = kvp.Value.infiniteAmmo ? -1 : 0;
        }

        EquipWeapon(WeaponType.Pistol);
    }

    public WeaponData GetWeaponData(WeaponType type)
    {
        if (_dataByType.TryGetValue(type, out WeaponData data))
            return data;
        return null;
    }

    public bool IsWeaponOwned(WeaponType type)
    {
        if (type == WeaponType.Pistol) return true;
        return _ownedWeapons.Contains(type);
    }

    public int GetAmmo(WeaponType type)
    {
        if (_dataByType.TryGetValue(type, out WeaponData data) && data.infiniteAmmo)
            return -1;
        return _ammoByType.TryGetValue(type, out int ammo) ? ammo : 0;
    }

    /// <summary>
    /// Unlocks a weapon (or adds ammo if already owned) and optionally equips it.
    /// </summary>
    public bool UnlockWeapon(WeaponType type, bool autoEquip = true)
    {
        WeaponData data = GetWeaponData(type);
        if (data == null) return false;

        bool newlyUnlocked = false;
        if (!_ownedWeapons.Contains(type))
        {
            _ownedWeapons.Add(type);
            newlyUnlocked = true;
            OnWeaponUnlocked?.Invoke(type);
        }

        if (!data.infiniteAmmo && data.ammoOnPurchase > 0)
            AddAmmo(type, data.ammoOnPurchase);

        if (autoEquip && (newlyUnlocked || _currentWeapon != type))
            EquipWeapon(type);

        return true;
    }

    public void AddAmmo(WeaponType type, int amount)
    {
        if (amount <= 0) return;
        WeaponData data = GetWeaponData(type);
        if (data == null || data.infiniteAmmo) return;

        int current = GetAmmo(type);
        int max = data.maxAmmo > 0 ? data.maxAmmo : int.MaxValue;
        int updated = Mathf.Min(max, current + amount);
        _ammoByType[type] = updated;
        OnAmmoChanged?.Invoke(type, updated);
    }

    public bool EquipWeapon(WeaponType type)
    {
        if (!IsWeaponOwned(type))
            return false;

        _currentWeapon = type;
        UpdateEquippedModel();
        OnWeaponEquipped?.Invoke(type);
        return true;
    }

    public void SwitchToNextWeapon()
    {
        if (_ownedWeapons.Count <= 1) return;
        int idx = _ownedWeapons.IndexOf(_currentWeapon);
        int nextIdx = (idx + 1) % _ownedWeapons.Count;
        EquipWeapon(_ownedWeapons[nextIdx]);
    }

    public void SwitchToPreviousWeapon()
    {
        if (_ownedWeapons.Count <= 1) return;
        int idx = _ownedWeapons.IndexOf(_currentWeapon);
        int prevIdx = (idx - 1 + _ownedWeapons.Count) % _ownedWeapons.Count;
        EquipWeapon(_ownedWeapons[prevIdx]);
    }

    public bool TryFire(Vector3 aimOrigin, Vector3 aimDirection, GameObject instigator = null)
    {
        WeaponData data = CurrentWeaponData;
        if (data == null || Time.time < _nextFireTime)
            return false;

        if (!data.infiniteAmmo && GetAmmo(_currentWeapon) <= 0)
            return false;

        _nextFireTime = Time.time + data.FireCooldown;

        if (!data.infiniteAmmo)
        {
            _ammoByType[_currentWeapon] = Mathf.Max(0, GetAmmo(_currentWeapon) - 1);
            OnAmmoChanged?.Invoke(_currentWeapon, _ammoByType[_currentWeapon]);
        }

        Vector3 spawnOrigin = weaponMuzzlePoint != null ? weaponMuzzlePoint.position : aimOrigin;
        Vector3 dir = aimDirection.sqrMagnitude > 0.0001f ? aimDirection.normalized : transform.forward;

        switch (data.fireMode)
        {
            case WeaponFireMode.SemiAuto:
            case WeaponFireMode.FullAuto:
                FireRaycast(data, aimOrigin, dir, spawnOrigin, instigator);
                break;

            case WeaponFireMode.Projectile:
                FireRocket(data, spawnOrigin, dir, instigator);
                break;

            case WeaponFireMode.Throwable:
                ThrowGrenade(data, spawnOrigin, dir, instigator);
                break;
        }

        OnAnyMuzzleFlash?.Invoke(spawnOrigin, weaponMuzzlePoint != null ? weaponMuzzlePoint.forward : dir);

        if (data.muzzleFlashPrefab != null && weaponMuzzlePoint != null)
        {
            GameObject flash = Instantiate(data.muzzleFlashPrefab, weaponMuzzlePoint.position, weaponMuzzlePoint.rotation);
            Destroy(flash, 0.5f);
        }

        if (audioSource != null && data.fireSound != null)
            audioSource.PlayOneShot(data.fireSound);

        OnWeaponFired?.Invoke(_currentWeapon);
        return true;
    }

    private void FireRaycast(WeaponData data, Vector3 origin, Vector3 direction, Vector3 muzzlePos, GameObject instigator)
    {
        Vector3 spreadDir = ApplySpread(direction, data.spreadAngle);

        if (Physics.Raycast(origin, spreadDir, out RaycastHit hit, data.range, hitMask, QueryTriggerInteraction.Ignore))
        {
            if (instigator != null && hit.transform.IsChildOf(instigator.transform))
            {
                // Retry slightly ahead if ray clipped instigator collider
                if (!Physics.Raycast(hit.point + spreadDir * 0.05f, spreadDir, out hit, data.range, hitMask, QueryTriggerInteraction.Ignore))
                    return;
            }

            OnAnyBulletHit?.Invoke(hit.point, hit.normal);

            HealthSystem targetHealth = hit.collider.GetComponentInParent<HealthSystem>();
            if (targetHealth != null)
                targetHealth.TakeDamage(data.damage, instigator);

            Hurricane.Police.PoliceAI police = hit.collider.GetComponentInParent<Hurricane.Police.PoliceAI>();
            if (police != null)
                police.TakeDamage(data.damage);

            Hurricane.Vehicles.VehicleController vehicle = hit.collider.GetComponentInParent<Hurricane.Vehicles.VehicleController>();
            if (vehicle != null)
                vehicle.TakeDamage(data.damage, instigator);

            if (data.impactEffectPrefab != null)
            {
                GameObject fx = Instantiate(data.impactEffectPrefab, hit.point, Quaternion.LookRotation(hit.normal));
                Destroy(fx, 2f);
            }
        }
    }

    private void FireRocket(WeaponData data, Vector3 spawnPos, Vector3 direction, GameObject instigator)
    {
        GameObject rocketObj = data.projectilePrefab != null
            ? Instantiate(data.projectilePrefab, spawnPos, Quaternion.LookRotation(direction))
            : CreateFallbackProjectile("RocketProjectile", spawnPos, new Vector3(0.18f, 0.18f, 0.5f), Color.red);

        ProjectileAndExplosion proj = rocketObj.GetComponent<ProjectileAndExplosion>() ?? rocketObj.AddComponent<ProjectileAndExplosion>();
        proj.InitializeRocket(
            direction,
            data.projectileSpeed,
            data.damage,
            data.explosionRadius,
            data.explosionForce,
            data.fuseTime,
            instigator,
            data.explosionEffectPrefab
        );
    }

    private void ThrowGrenade(WeaponData data, Vector3 spawnPos, Vector3 direction, GameObject instigator)
    {
        GameObject grenadeObj = data.projectilePrefab != null
            ? Instantiate(data.projectilePrefab, spawnPos, Quaternion.identity)
            : CreateFallbackProjectile("GrenadeProjectile", spawnPos, Vector3.one * 0.25f, Color.green);

        ProjectileAndExplosion proj = grenadeObj.GetComponent<ProjectileAndExplosion>() ?? grenadeObj.AddComponent<ProjectileAndExplosion>();
        Vector3 throwVel = direction.normalized * data.projectileSpeed + Vector3.up * data.throwUpwardForce;
        proj.InitializeGrenade(
            throwVel,
            data.damage,
            data.explosionRadius,
            data.explosionForce,
            data.fuseTime,
            instigator,
            data.explosionEffectPrefab
        );
    }

    private GameObject CreateFallbackProjectile(string objName, Vector3 pos, Vector3 scale, Color color)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = objName;
        go.transform.position = pos;
        go.transform.localScale = scale;
        Renderer r = go.GetComponent<Renderer>();
        if (r != null) r.material.color = color;
        return go;
    }

    private Vector3 ApplySpread(Vector3 dir, float spreadAngle)
    {
        if (spreadAngle <= 0.001f) return dir;
        float yaw = UnityEngine.Random.Range(-spreadAngle, spreadAngle);
        float pitch = UnityEngine.Random.Range(-spreadAngle, spreadAngle);
        return (Quaternion.Euler(pitch, yaw, 0f) * dir).normalized;
    }

    private void UpdateEquippedModel()
    {
        if (_activeWeaponModel != null)
            Destroy(_activeWeaponModel);

        WeaponData data = CurrentWeaponData;
        if (data != null && data.weaponModelPrefab != null && weaponHoldSocket != null)
        {
            _activeWeaponModel = Instantiate(data.weaponModelPrefab, weaponHoldSocket);
            _activeWeaponModel.transform.localPosition = Vector3.zero;
            _activeWeaponModel.transform.localRotation = Quaternion.identity;
        }
    }

    public List<string> GetOwnedWeaponIds()
    {
        var ids = new List<string>(_ownedWeapons.Count);
        foreach (WeaponType wt in _ownedWeapons)
            ids.Add(wt.ToString());
        return ids;
    }

    public void LoadOwnedWeapons(IEnumerable<string> weaponIds)
    {
        _ownedWeapons.Clear();
        _ownedWeapons.Add(WeaponType.Pistol); // Always owned

        if (weaponIds != null)
        {
            foreach (string id in weaponIds)
            {
                if (Enum.TryParse(id, true, out WeaponType parsed) && !_ownedWeapons.Contains(parsed))
                    _ownedWeapons.Add(parsed);
            }
        }

        if (!_ownedWeapons.Contains(_currentWeapon))
            EquipWeapon(WeaponType.Pistol);
    }
}
