using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Handles Rockets (impact-detonated projectiles) and Grenades (physics fuse throwables),
/// plus reusable AoE explosion logic for weapons and exploding vehicles.
/// </summary>
public class ProjectileAndExplosion : MonoBehaviour
{
    public static event Action<Vector3, float> OnAnyExplosion;
    public enum ProjectileMode
    {
        Rocket,
        Grenade
    }

    [Header("Projectile Settings")]
    [SerializeField] private ProjectileMode mode = ProjectileMode.Rocket;
    [SerializeField] private float damage = 120f;
    [SerializeField] private float explosionRadius = 7f;
    [SerializeField] private float explosionForce = 800f;
    [SerializeField] private float fuseTime = 3f;
    [SerializeField] private LayerMask damageLayers = ~0;
    [SerializeField] private bool ignoreInstigatorOnImpact = true;
    [SerializeField] private GameObject explosionEffectPrefab;

    private GameObject _instigator;
    private Vector3 _velocity;
    private bool _hasExploded;
    private float _spawnTime;
    private Rigidbody _rb;

    public void InitializeRocket(
        Vector3 direction,
        float speed,
        float maxDamage,
        float radius,
        float force,
        float lifetime,
        GameObject instigator,
        GameObject explosionVfx = null)
    {
        mode = ProjectileMode.Rocket;
        damage = maxDamage;
        explosionRadius = radius;
        explosionForce = force;
        fuseTime = lifetime > 0f ? lifetime : 5f;
        _instigator = instigator;
        if (explosionVfx != null) explosionEffectPrefab = explosionVfx;

        _velocity = direction.normalized * speed;
        transform.forward = direction.normalized;
        _spawnTime = Time.time;

        _rb = GetComponent<Rigidbody>();
        if (_rb != null)
        {
            _rb.useGravity = false;
            _rb.linearVelocity = _velocity;
        }
    }

    public void InitializeGrenade(
        Vector3 throwVelocity,
        float maxDamage,
        float radius,
        float force,
        float fuse,
        GameObject instigator,
        GameObject explosionVfx = null)
    {
        mode = ProjectileMode.Grenade;
        damage = maxDamage;
        explosionRadius = radius;
        explosionForce = force;
        fuseTime = fuse > 0f ? fuse : 2.2f;
        _instigator = instigator;
        if (explosionVfx != null) explosionEffectPrefab = explosionVfx;

        _spawnTime = Time.time;
        _rb = GetComponent<Rigidbody>();
        if (_rb == null)
            _rb = gameObject.AddComponent<Rigidbody>();

        _rb.useGravity = true;
        _rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        _rb.linearVelocity = throwVelocity;
    }

    private void Start()
    {
        if (_spawnTime <= 0f)
            _spawnTime = Time.time;
    }

    private void Update()
    {
        if (_hasExploded) return;

        if (mode == ProjectileMode.Rocket && _rb == null)
        {
            Vector3 step = _velocity * Time.deltaTime;
            if (Physics.Raycast(transform.position, _velocity.normalized, out RaycastHit hit, step.magnitude + 0.1f, damageLayers, QueryTriggerInteraction.Ignore))
            {
                if (!IsInstigator(hit.collider.gameObject))
                {
                    transform.position = hit.point;
                    Detonate();
                    return;
                }
            }
            transform.position += step;
        }

        if (Time.time - _spawnTime >= fuseTime)
        {
            Detonate();
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (_hasExploded) return;

        if (mode == ProjectileMode.Rocket)
        {
            if (ignoreInstigatorOnImpact && IsInstigator(collision.gameObject))
                return;

            Detonate();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_hasExploded || other.isTrigger) return;

        if (mode == ProjectileMode.Rocket)
        {
            if (ignoreInstigatorOnImpact && IsInstigator(other.gameObject))
                return;

            Detonate();
        }
    }

    private bool IsInstigator(GameObject obj)
    {
        if (_instigator == null || obj == null) return false;
        return obj == _instigator || obj.transform.IsChildOf(_instigator.transform);
    }

    public void Detonate()
    {
        if (_hasExploded) return;
        _hasExploded = true;

        TriggerExplosion(
            transform.position,
            explosionRadius,
            damage,
            explosionForce,
            damageLayers,
            _instigator,
            explosionEffectPrefab
        );

        Destroy(gameObject);
    }

    /// <summary>
    /// Triggers an AoE explosion applying distance-falloff damage to HealthSystem targets
    /// and physics impulse to Rigidbodies.
    /// </summary>
    public static void TriggerExplosion(
        Vector3 position,
        float radius,
        float maxDamage,
        float force,
        LayerMask layers,
        GameObject instigator = null,
        GameObject vfxPrefab = null)
    {
        OnAnyExplosion?.Invoke(position, radius);

        if (vfxPrefab != null)
        {
            GameObject vfx = Instantiate(vfxPrefab, position, Quaternion.identity);
            Destroy(vfx, 4f);
        }

        Collider[] hits = Physics.OverlapSphere(position, radius, layers, QueryTriggerInteraction.Ignore);
        HashSet<HealthSystem> damagedSystems = new HashSet<HealthSystem>();
        HashSet<Hurricane.Police.PoliceAI> damagedPolice = new HashSet<Hurricane.Police.PoliceAI>();
        HashSet<Hurricane.Vehicles.VehicleController> damagedVehicles = new HashSet<Hurricane.Vehicles.VehicleController>();

        foreach (Collider col in hits)
        {
            if (col == null) continue;

            // Apply AoE physics force
            Rigidbody rb = col.attachedRigidbody;
            if (rb != null && !rb.isKinematic && force > 0f)
            {
                rb.AddExplosionForce(force, position, radius, 1.0f, ForceMode.Impulse);
            }

            float dist = Vector3.Distance(position, col.ClosestPoint(position));
            float falloff = Mathf.Clamp01(1f - (dist / Mathf.Max(0.01f, radius)));
            float finalDamage = maxDamage * Mathf.Lerp(0.25f, 1f, falloff);

            // Apply AoE damage once per HealthSystem
            HealthSystem health = col.GetComponentInParent<HealthSystem>();
            if (health != null && !damagedSystems.Contains(health))
            {
                damagedSystems.Add(health);
                health.TakeDamage(finalDamage, instigator);
            }

            // Apply AoE damage once per PoliceAI
            Hurricane.Police.PoliceAI police = col.GetComponentInParent<Hurricane.Police.PoliceAI>();
            if (police != null && !damagedPolice.Contains(police))
            {
                damagedPolice.Add(police);
                police.TakeDamage(finalDamage);
            }

            // Apply AoE damage once per VehicleController
            Hurricane.Vehicles.VehicleController vehicle = col.GetComponentInParent<Hurricane.Vehicles.VehicleController>();
            if (vehicle != null && !damagedVehicles.Contains(vehicle))
            {
                damagedVehicles.Add(vehicle);
                vehicle.TakeDamage(finalDamage, instigator);
            }
        }
    }
}
