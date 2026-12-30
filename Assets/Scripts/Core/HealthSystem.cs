using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Reusable health component for Player, NPCs, Police, and Vehicles.
/// Supports damage, healing, death events, optional respawn, and optional auto-destroy.
/// </summary>
public class HealthSystem : MonoBehaviour
{
    [Header("Health Settings")]
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private bool isInvulnerable = false;

    [Header("Respawn & Death Behavior")]
    [SerializeField] private bool canRespawn = false;
    [SerializeField] private float respawnDelay = 3f;
    [SerializeField] private Transform respawnPoint;
    [SerializeField] private bool destroyOnDeath = false;
    [SerializeField] private float destroyDelay = 2f;

    [Header("Unity Events (Optional Inspector Wiring)")]
    public UnityEvent onDeathUnityEvent;
    public UnityEvent onRespawnUnityEvent;

    private float _currentHealth;
    private Vector3 _initialPosition;
    private Quaternion _initialRotation;
    private Coroutine _respawnCoroutine;

    public float CurrentHealth => _currentHealth;
    public float MaxHealth => maxHealth;
    public float HealthNormalized => maxHealth > 0f ? Mathf.Clamp01(_currentHealth / maxHealth) : 0f;
    public bool IsDead { get; private set; }
    public bool IsInvulnerable
    {
        get => isInvulnerable;
        set => isInvulnerable = value;
    }

    // C# Events
    public event Action<float, float> OnHealthChanged;   // (currentHealth, maxHealth)
    public event Action<float, GameObject> OnDamaged;    // (amount, source)
    public event Action<float> OnHealed;                 // (amount)
    public event Action<GameObject> OnDeath;             // (source)
    public event Action OnRespawn;

    private void Awake()
    {
        _initialPosition = transform.position;
        _initialRotation = transform.rotation;
        ResetHealth();
    }

    public void TakeDamage(float amount, GameObject source = null)
    {
        if (IsDead || isInvulnerable || amount <= 0f)
            return;

        _currentHealth = Mathf.Max(0f, _currentHealth - amount);
        OnDamaged?.Invoke(amount, source);
        OnHealthChanged?.Invoke(_currentHealth, maxHealth);

        if (_currentHealth <= 0f)
        {
            Die(source);
        }
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f)
            return;

        float previous = _currentHealth;
        _currentHealth = Mathf.Min(maxHealth, _currentHealth + amount);
        float actualHealed = _currentHealth - previous;

        if (actualHealed > 0f)
        {
            OnHealed?.Invoke(actualHealed);
            OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        }
    }

    public void SetMaxHealth(float newMax, bool healToFull = false)
    {
        maxHealth = Mathf.Max(1f, newMax);
        if (healToFull)
            _currentHealth = maxHealth;
        else
            _currentHealth = Mathf.Min(_currentHealth, maxHealth);

        OnHealthChanged?.Invoke(_currentHealth, maxHealth);
    }

    public void Kill(GameObject source = null)
    {
        if (IsDead) return;
        _currentHealth = 0f;
        OnHealthChanged?.Invoke(_currentHealth, maxHealth);
        Die(source);
    }

    private void Die(GameObject source)
    {
        if (IsDead) return;
        IsDead = true;

        OnDeath?.Invoke(source);
        onDeathUnityEvent?.Invoke();

        if (canRespawn && gameObject.activeInHierarchy)
        {
            if (_respawnCoroutine != null)
                StopCoroutine(_respawnCoroutine);
            _respawnCoroutine = StartCoroutine(RespawnRoutine());
        }
        else if (destroyOnDeath)
        {
            Destroy(gameObject, destroyDelay);
        }
    }

    private IEnumerator RespawnRoutine()
    {
        yield return new WaitForSeconds(respawnDelay);
        Respawn();
    }

    public void Respawn()
    {
        Vector3 targetPos = respawnPoint != null ? respawnPoint.position : _initialPosition;
        Quaternion targetRot = respawnPoint != null ? respawnPoint.rotation : _initialRotation;

        // Safely move CharacterController if present
        CharacterController cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        transform.SetPositionAndRotation(targetPos, targetRot);
        if (cc != null) cc.enabled = true;

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        ResetHealth();
        OnRespawn?.Invoke();
        onRespawnUnityEvent?.Invoke();
    }

    public void ResetHealth()
    {
        IsDead = false;
        _currentHealth = maxHealth;
        OnHealthChanged?.Invoke(_currentHealth, maxHealth);
    }

    public void SetRespawnPoint(Transform point)
    {
        respawnPoint = point;
    }
}
