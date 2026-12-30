using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Central singleton service coordinating save/load, economy (AddCash/TrySpendCash),
/// city state, progression (Phone, 6-digit Number, Passport, VPN, Weapons), and wanted/jail state.
/// </summary>
[DefaultExecutionOrder(-100)]
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Lifecycle & Defaults")]
    [Tooltip("Keep GameManager alive across scene loads.")]
    [SerializeField] private bool persistAcrossScenes = true;

    [Tooltip("Automatically save whenever economy or progression state changes.")]
    [SerializeField] private bool autoSaveOnChange = true;

    [SerializeField] private string defaultPlayerName = "Guest";
    [SerializeField] private int defaultStartingCash = 2000;

    /// <summary>Active save data model.</summary>
    public GameSaveData CurrentSave { get; private set; }

    /// <summary>Persistence service handling JSON + PlayerPrefs.</summary>
    public LocalSaveService SaveService { get; private set; }

    /// <summary>Registry service for unique player names and 6-digit phone numbers.</summary>
    public IRegistryService RegistryService { get; private set; }

    // Economy Events
    /// <summary>Fired whenever cash changes: (newCash, delta, reason).</summary>
    public event Action<int, int, string> OnCashChanged;
    /// <summary>Fired when cash is added: (amountAdded, reason).</summary>
    public event Action<int, string> OnCashAdded;
    /// <summary>Fired when cash is spent: (amountSpent, reason).</summary>
    public event Action<int, string> OnCashSpent;
    /// <summary>Fired when TrySpendCash fails due to insufficient funds: (attemptedAmount, reason).</summary>
    public event Action<int, string> OnInsufficientFunds;

    // Profile & Progression Events
    public event Action<string> OnPlayerNameChanged;
    public event Action OnPhonePurchased;
    public event Action<string> OnPhoneNumberAssigned;
    public event Action OnPassportObtained;
    public event Action<bool> OnVpnStateChanged;
    public event Action<string> OnWeaponUnlocked;

    // World & Police Events
    public event Action<string> OnCityChanged;
    public event Action<int> OnWantedStarsChanged;
    public event Action<bool> OnJailStateChanged;

    // Save/Load Events
    public event Action<GameSaveData> OnGameSaved;
    public event Action<GameSaveData> OnGameLoaded;

    // Convenience Properties
    public string PlayerName => CurrentSave.playerName;
    public int Cash => CurrentSave.cash;
    public bool HasPhone => CurrentSave.hasPhone;
    public string PhoneNumber => CurrentSave.phoneNumber;
    public bool HasPassport => CurrentSave.hasPassport;
    public bool ActiveVpn => CurrentSave.activeVpn;
    public string CurrentCity => CurrentSave.currentCity;
    public int WantedStars => CurrentSave.wantedStars;
    public bool IsJailed => CurrentSave.isJailed;
    public IReadOnlyList<string> OwnedWeapons => CurrentSave.ownedWeapons;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (persistAcrossScenes)
        {
            DontDestroyOnLoad(gameObject);
        }

        InitializeServices();
        LoadGame();
    }

    private void InitializeServices()
    {
        if (SaveService == null)
        {
            SaveService = new LocalSaveService();
        }

        if (RegistryService == null)
        {
            RegistryService = SaveService;
        }
    }

    /// <summary>
    /// Allows swapping the local registry for a remote backend implementation at startup.
    /// </summary>
    public void SetRegistryService(IRegistryService customRegistry)
    {
        if (customRegistry != null)
        {
            RegistryService = customRegistry;
        }
    }

    #region Save & Load

    /// <summary>
    /// Loads save data from LocalSaveService and notifies listeners.
    /// </summary>
    public void LoadGame()
    {
        InitializeServices();
        CurrentSave = SaveService.Load(defaultPlayerName, defaultStartingCash);
        CurrentSave.EnsureDefaults();
        OnGameLoaded?.Invoke(CurrentSave);
    }

    /// <summary>
    /// Persists CurrentSave to JSON + PlayerPrefs and notifies listeners.
    /// </summary>
    public void SaveGame()
    {
        if (CurrentSave == null) return;
        InitializeServices();
        SaveService.Save(CurrentSave);
        OnGameSaved?.Invoke(CurrentSave);
    }

    /// <summary>
    /// Syncs playerName from PlayerPrefs in case LoginManager updated it after GameManager Awake.
    /// </summary>
    public void SyncPlayerNameFromPrefs()
    {
        if (CurrentSave == null) return;
        if (!PlayerPrefs.HasKey(LocalSaveService.PrefPlayerName)) return;

        string prefsName = PlayerPrefs.GetString(LocalSaveService.PrefPlayerName, "").Trim();
        if (!string.IsNullOrEmpty(prefsName) && !string.Equals(prefsName, CurrentSave.playerName, StringComparison.Ordinal))
        {
            CurrentSave.playerName = prefsName;
            if (autoSaveOnChange) SaveGame();
            OnPlayerNameChanged?.Invoke(CurrentSave.playerName);
        }
    }

    /// <summary>
    /// Resets save data back to defaults and deletes persisted save files.
    /// </summary>
    public void ResetSaveData()
    {
        InitializeServices();
        SaveService.DeleteSave();
        CurrentSave = new GameSaveData
        {
            playerName = PlayerPrefs.GetString(LocalSaveService.PrefPlayerName, defaultPlayerName),
            cash = defaultStartingCash
        };
        CurrentSave.EnsureDefaults();
        SaveGame();
        OnGameLoaded?.Invoke(CurrentSave);
        OnCashChanged?.Invoke(CurrentSave.cash, 0, "Reset");
        OnPlayerNameChanged?.Invoke(CurrentSave.playerName);
    }

    #endregion

    #region Economy

    /// <summary>
    /// Returns true if the player has at least the specified amount of cash.
    /// </summary>
    public bool CanAfford(int amount)
    {
        if (amount <= 0) return true;
        return CurrentSave != null && CurrentSave.cash >= amount;
    }

    /// <summary>
    /// Adds cash to the player's balance and fires economy events.
    /// </summary>
    public void AddCash(int amount, string reason = "")
    {
        if (amount <= 0 || CurrentSave == null) return;

        CurrentSave.cash += amount;
        if (autoSaveOnChange) SaveGame();

        OnCashAdded?.Invoke(amount, reason);
        OnCashChanged?.Invoke(CurrentSave.cash, amount, reason);
    }

    /// <summary>
    /// Attempts to deduct cash. Returns false and fires OnInsufficientFunds if balance is too low.
    /// </summary>
    public bool TrySpendCash(int amount, string reason = "")
    {
        if (CurrentSave == null) return false;
        if (amount < 0) return false;
        if (amount == 0) return true;

        if (CurrentSave.cash < amount)
        {
            OnInsufficientFunds?.Invoke(amount, reason);
            return false;
        }

        CurrentSave.cash -= amount;
        if (autoSaveOnChange) SaveGame();

        OnCashSpent?.Invoke(amount, reason);
        OnCashChanged?.Invoke(CurrentSave.cash, -amount, reason);
        return true;
    }

    /// <summary>
    /// Sets cash directly (e.g., initialization or debug/admin).
    /// </summary>
    public void SetCash(int newAmount, string reason = "")
    {
        if (CurrentSave == null) return;
        int clamped = Mathf.Max(0, newAmount);
        int delta = clamped - CurrentSave.cash;
        CurrentSave.cash = clamped;
        if (autoSaveOnChange) SaveGame();

        OnCashChanged?.Invoke(CurrentSave.cash, delta, reason);
    }

    #endregion

    #region Profile & Identity

    /// <summary>
    /// Validates uniqueness, charges optional cost, and updates the player's name.
    /// </summary>
    public bool TryChangePlayerName(string newName, int cost, out string error)
    {
        error = "";
        if (CurrentSave == null)
        {
            error = "Save data not loaded.";
            return false;
        }

        InitializeServices();
        string trimmed = (newName ?? "").Trim();

        if (!RegistryService.IsPlayerNameValidFormat(trimmed, out error))
        {
            return false;
        }

        if (string.Equals(trimmed, CurrentSave.playerName, StringComparison.Ordinal))
        {
            error = "That is already your current name.";
            return false;
        }

        if (cost > 0 && !CanAfford(cost))
        {
            error = $"Insufficient cash. Need ${cost:N0}.";
            OnInsufficientFunds?.Invoke(cost, "Name Change");
            return false;
        }

        RegistryResult regResult = SaveService.TryRegisterPlayerName(trimmed, CurrentSave.playerName);
        if (!regResult.success)
        {
            error = regResult.message;
            return false;
        }

        if (cost > 0)
        {
            TrySpendCash(cost, "Name Change");
        }

        CurrentSave.playerName = regResult.value;
        if (autoSaveOnChange) SaveGame();

        OnPlayerNameChanged?.Invoke(CurrentSave.playerName);
        return true;
    }

    #endregion

    #region Progression (Phone, Passport, VPN, Weapons)

    /// <summary>
    /// Updates phone ownership and optional 6-digit number.
    /// </summary>
    public void SetPhoneState(bool hasPhone, string phoneNumber = "")
    {
        if (CurrentSave == null) return;

        bool newlyBoughtPhone = !CurrentSave.hasPhone && hasPhone;
        CurrentSave.hasPhone = hasPhone;
        CurrentSave.phoneNumber = hasPhone ? (phoneNumber ?? "") : "";

        if (autoSaveOnChange) SaveGame();

        if (newlyBoughtPhone)
        {
            OnPhonePurchased?.Invoke();
        }

        if (hasPhone && !string.IsNullOrEmpty(CurrentSave.phoneNumber))
        {
            OnPhoneNumberAssigned?.Invoke(CurrentSave.phoneNumber);
        }
    }

    /// <summary>
    /// Updates passport ownership state.
    /// </summary>
    public void SetPassportState(bool hasPassport)
    {
        if (CurrentSave == null) return;

        bool newlyObtained = !CurrentSave.hasPassport && hasPassport;
        CurrentSave.hasPassport = hasPassport;

        if (autoSaveOnChange) SaveGame();

        if (newlyObtained)
        {
            OnPassportObtained?.Invoke();
        }
    }

    /// <summary>
    /// Activates or deactivates the player's VPN for border escape.
    /// </summary>
    public void SetActiveVpn(bool active)
    {
        if (CurrentSave == null) return;
        if (CurrentSave.activeVpn == active) return;

        CurrentSave.activeVpn = active;
        if (autoSaveOnChange) SaveGame();

        OnVpnStateChanged?.Invoke(active);
    }

    /// <summary>
    /// Checks whether the player owns the specified weapon ID.
    /// </summary>
    public bool HasWeapon(string weaponId)
    {
        if (CurrentSave == null || string.IsNullOrWhiteSpace(weaponId)) return false;
        return CurrentSave.ownedWeapons.Contains(weaponId);
    }

    /// <summary>
    /// Unlocks a weapon in the player's persistent inventory.
    /// </summary>
    public bool UnlockWeapon(string weaponId)
    {
        if (CurrentSave == null || string.IsNullOrWhiteSpace(weaponId)) return false;
        if (CurrentSave.ownedWeapons.Contains(weaponId)) return false;

        CurrentSave.ownedWeapons.Add(weaponId);
        if (autoSaveOnChange) SaveGame();

        OnWeaponUnlocked?.Invoke(weaponId);
        return true;
    }

    #endregion

    #region City, Wanted & Jail State

    /// <summary>
    /// Checks whether the player is allowed to travel to another city.
    /// Blocks travel if the player does not have a passport or is currently jailed.
    /// </summary>
    public bool CanTravelToCity(string targetCity, out string blockReason)
    {
        if (CurrentSave == null)
        {
            blockReason = "Game state not initialized.";
            return false;
        }

        if (CurrentSave.isJailed)
        {
            blockReason = "Cannot travel while jailed.";
            return false;
        }

        if (!CurrentSave.hasPassport)
        {
            blockReason = "Passport required to travel between cities.";
            return false;
        }

        blockReason = "";
        return true;
    }

    /// <summary>
    /// Updates the player's current city/region.
    /// </summary>
    public void SetCurrentCity(string cityName)
    {
        if (CurrentSave == null || string.IsNullOrWhiteSpace(cityName)) return;
        if (string.Equals(CurrentSave.currentCity, cityName, StringComparison.Ordinal)) return;

        CurrentSave.currentCity = cityName;
        if (autoSaveOnChange) SaveGame();

        OnCityChanged?.Invoke(cityName);
    }

    /// <summary>
    /// Updates the player's wanted star level (clamped 0-5).
    /// </summary>
    public void SetWantedStars(int stars)
    {
        if (CurrentSave == null) return;
        int clamped = Mathf.Clamp(stars, 0, 5);
        if (CurrentSave.wantedStars == clamped) return;

        CurrentSave.wantedStars = clamped;
        if (autoSaveOnChange) SaveGame();

        OnWantedStarsChanged?.Invoke(clamped);
    }

    /// <summary>
    /// Updates the player's jail state.
    /// </summary>
    public void SetJailed(bool jailed)
    {
        if (CurrentSave == null) return;
        if (CurrentSave.isJailed == jailed) return;

        CurrentSave.isJailed = jailed;
        if (autoSaveOnChange) SaveGame();

        OnJailStateChanged?.Invoke(jailed);
    }

    #endregion
}
