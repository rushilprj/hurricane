using UnityEngine;

public enum WeaponType
{
    Pistol = 0,
    MachineGun = 1,
    RocketLauncher = 2,
    Grenade = 3
}

public enum WeaponFireMode
{
    SemiAuto,
    FullAuto,
    Projectile,
    Throwable
}

/// <summary>
/// ScriptableObject defining weapon stats, pricing, and visual/audio prefabs.
/// Also provides CreateDefault(...) factory for runtime fallback when assets aren't wired yet.
/// </summary>
[CreateAssetMenu(fileName = "WeaponData", menuName = "Hurricane/Combat/Weapon Data")]
public class WeaponData : ScriptableObject
{
    [Header("Identity & Shop")]
    public WeaponType weaponType = WeaponType.Pistol;
    public string weaponName = "Pistol";
    public int price = 0;
    public bool alwaysOwned = false;
    public int ammoOnPurchase = 60;

    [Header("Combat Stats")]
    public WeaponFireMode fireMode = WeaponFireMode.SemiAuto;
    public float damage = 25f;
    public float fireRate = 4f;         // Shots per second
    public float range = 80f;
    public float spreadAngle = 1.0f;
    public bool infiniteAmmo = false;
    public int maxAmmo = 120;

    [Header("Projectile / Explosive")]
    public bool isExplosive = false;
    public float projectileSpeed = 45f;
    public float throwUpwardForce = 4f;
    public float explosionRadius = 6f;
    public float explosionForce = 700f;
    public float fuseTime = 2.5f;

    [Header("Prefabs & Audio (Optional)")]
    public GameObject weaponModelPrefab;
    public GameObject projectilePrefab;
    public GameObject muzzleFlashPrefab;
    public GameObject impactEffectPrefab;
    public GameObject explosionEffectPrefab;
    public AudioClip fireSound;

    public float FireCooldown => fireRate > 0f ? 1f / fireRate : 0.25f;

    /// <summary>
    /// Creates a sensible default WeaponData instance in memory if no asset is assigned in Inspector.
    /// </summary>
    public static WeaponData CreateDefault(WeaponType type)
    {
        WeaponData data = CreateInstance<WeaponData>();
        data.weaponType = type;

        switch (type)
        {
            case WeaponType.Pistol:
                data.weaponName = "Pistol";
                data.price = 0;
                data.alwaysOwned = true;
                data.fireMode = WeaponFireMode.SemiAuto;
                data.damage = 25f;
                data.fireRate = 4f;
                data.range = 75f;
                data.spreadAngle = 1.2f;
                data.infiniteAmmo = true;
                data.maxAmmo = -1;
                data.ammoOnPurchase = 0;
                break;

            case WeaponType.MachineGun:
                data.weaponName = "Machine Gun";
                data.price = 1500;
                data.alwaysOwned = false;
                data.fireMode = WeaponFireMode.FullAuto;
                data.damage = 18f;
                data.fireRate = 10f;
                data.range = 90f;
                data.spreadAngle = 2.8f;
                data.infiniteAmmo = false;
                data.maxAmmo = 240;
                data.ammoOnPurchase = 120;
                break;

            case WeaponType.RocketLauncher:
                data.weaponName = "Rocket Launcher";
                data.price = 5000;
                data.alwaysOwned = false;
                data.fireMode = WeaponFireMode.Projectile;
                data.damage = 140f;
                data.fireRate = 0.75f;
                data.range = 150f;
                data.spreadAngle = 0f;
                data.infiniteAmmo = false;
                data.maxAmmo = 12;
                data.ammoOnPurchase = 5;
                data.isExplosive = true;
                data.projectileSpeed = 38f;
                data.explosionRadius = 7.5f;
                data.explosionForce = 900f;
                data.fuseTime = 5f;
                break;

            case WeaponType.Grenade:
                data.weaponName = "Grenade";
                data.price = 300;
                data.alwaysOwned = false;
                data.fireMode = WeaponFireMode.Throwable;
                data.damage = 110f;
                data.fireRate = 1.2f;
                data.range = 35f;
                data.spreadAngle = 0f;
                data.infiniteAmmo = false;
                data.maxAmmo = 10;
                data.ammoOnPurchase = 3;
                data.isExplosive = true;
                data.projectileSpeed = 16f;
                data.throwUpwardForce = 5f;
                data.explosionRadius = 6.5f;
                data.explosionForce = 750f;
                data.fuseTime = 2.2f;
                break;
        }

        return data;
    }
}
