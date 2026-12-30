using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Local JSON file + PlayerPrefs persistence and local uniqueness registry for player names and 6-digit phone numbers.
/// Preserves compatibility with LoginManager.cs via the "PlayerName" and "PlayerCash" PlayerPrefs keys.
/// </summary>
public class LocalSaveService : IRegistryService
{
    public const string SaveFileName = "hurricane_save.json";
    public const string RegistryFileName = "hurricane_registry.json";

    // PlayerPrefs keys (preserving LoginManager.cs and UserProfileController.cs compatibility)
    public const string PrefPlayerName = "PlayerName";
    public const string PrefPlayerCash = "PlayerCash";
    public const string PrefHasPhone = "HasPhone";
    public const string PrefPhoneNumber = "PhoneNumber";
    public const string PrefHasPassport = "HasPassport";
    public const string PrefCurrentCity = "CurrentCity";
    public const string PrefWantedStars = "WantedStars";
    public const string PrefIsJailed = "IsJailed";
    public const string PrefActiveVpn = "ActiveVpn";
    public const string PrefSaveJsonFallback = "Hurricane_SaveJson";
    public const string PrefRegistryJsonFallback = "Hurricane_RegistryJson";

    private static readonly Regex PlayerNameRegex = new Regex(@"^[A-Za-z0-9_\- ]{2,16}$", RegexOptions.Compiled);
    private static readonly Regex SixDigitPhoneRegex = new Regex(@"^\d{6}$", RegexOptions.Compiled);

    [Serializable]
    private class LocalRegistryData
    {
        public List<string> registeredNames = new List<string>();
        public List<string> registeredPhones = new List<string>();
    }

    private readonly string _saveFilePath;
    private readonly string _registryFilePath;
    private LocalRegistryData _registryCache;

    public LocalSaveService()
    {
        _saveFilePath = Path.Combine(Application.persistentDataPath, SaveFileName);
        _registryFilePath = Path.Combine(Application.persistentDataPath, RegistryFileName);
    }

    public string GetSaveFilePath() => _saveFilePath;

    public bool HasSaveFile()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        if (File.Exists(_saveFilePath)) return true;
#endif
        return PlayerPrefs.HasKey(PrefSaveJsonFallback);
    }

    /// <summary>
    /// Saves GameSaveData to JSON file (on Android/Standalone/Editor) and mirrors key fields to PlayerPrefs (all platforms + WebGL IndexedDB).
    /// </summary>
    public void Save(GameSaveData data)
    {
        if (data == null) return;

        data.EnsureDefaults();
        data.lastSavedUtc = DateTime.UtcNow.ToString("o");

        string json = JsonUtility.ToJson(data, true);

#if !UNITY_WEBGL || UNITY_EDITOR
        try
        {
            string dir = Path.GetDirectoryName(_saveFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(_saveFilePath, json);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[LocalSaveService] Failed writing save file '{_saveFilePath}': {ex.Message}");
        }
#endif

        // Mirror to PlayerPrefs for LoginManager.cs compatibility & WebGL IndexedDB persistence
        PlayerPrefs.SetString(PrefSaveJsonFallback, json);
        PlayerPrefs.SetString(PrefPlayerName, data.playerName);
        PlayerPrefs.SetInt(PrefPlayerCash, data.cash);
        PlayerPrefs.SetInt(PrefHasPhone, data.hasPhone ? 1 : 0);
        PlayerPrefs.SetString(PrefPhoneNumber, data.phoneNumber ?? "");
        PlayerPrefs.SetInt(PrefHasPassport, data.hasPassport ? 1 : 0);
        PlayerPrefs.SetString(PrefCurrentCity, data.currentCity ?? GameSaveData.DefaultCityId);
        PlayerPrefs.SetInt(PrefWantedStars, data.wantedStars);
        PlayerPrefs.SetInt(PrefIsJailed, data.isJailed ? 1 : 0);
        PlayerPrefs.SetInt(PrefActiveVpn, data.activeVpn ? 1 : 0);
        PlayerPrefs.Save();
    }

    /// <summary>
    /// Loads GameSaveData from JSON file (on Android/Standalone/Editor) or PlayerPrefs (WebGL/fallback) and syncs with LoginManager's PlayerName key.
    /// </summary>
    public GameSaveData Load(string defaultPlayerName = "Guest", int defaultCash = 2000)
    {
        GameSaveData data = null;

#if !UNITY_WEBGL || UNITY_EDITOR
        try
        {
            if (File.Exists(_saveFilePath))
            {
                string json = File.ReadAllText(_saveFilePath);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    data = JsonUtility.FromJson<GameSaveData>(json);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[LocalSaveService] Failed reading save file '{_saveFilePath}': {ex.Message}");
        }
#endif

        if (data == null && PlayerPrefs.HasKey(PrefSaveJsonFallback))
        {
            string fallbackJson = PlayerPrefs.GetString(PrefSaveJsonFallback, "");
            if (!string.IsNullOrWhiteSpace(fallbackJson))
            {
                try
                {
                    data = JsonUtility.FromJson<GameSaveData>(fallbackJson);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[LocalSaveService] Failed parsing fallback save JSON: {ex.Message}");
                }
            }
        }

        if (data == null)
        {
            data = new GameSaveData
            {
                playerName = PlayerPrefs.GetString(PrefPlayerName, defaultPlayerName),
                cash = PlayerPrefs.GetInt(PrefPlayerCash, defaultCash),
                hasPhone = PlayerPrefs.GetInt(PrefHasPhone, 0) == 1,
                phoneNumber = PlayerPrefs.GetString(PrefPhoneNumber, ""),
                hasPassport = PlayerPrefs.GetInt(PrefHasPassport, 0) == 1,
                currentCity = PlayerPrefs.GetString(PrefCurrentCity, GameSaveData.DefaultCityId),
                wantedStars = PlayerPrefs.GetInt(PrefWantedStars, 0),
                isJailed = PlayerPrefs.GetInt(PrefIsJailed, 0) == 1,
                activeVpn = PlayerPrefs.GetInt(PrefActiveVpn, 0) == 1
            };
        }
        else
        {
            // Preserve LoginManager.cs authority if LoginManager updated PlayerName in PlayerPrefs
            if (PlayerPrefs.HasKey(PrefPlayerName))
            {
                string prefsName = PlayerPrefs.GetString(PrefPlayerName, "").Trim();
                if (!string.IsNullOrEmpty(prefsName) && !string.Equals(prefsName, data.playerName, StringComparison.Ordinal))
                {
                    data.playerName = prefsName;
                }
            }
        }

        data.EnsureDefaults();

        // Register current identity in local registry if custom
        if (!string.Equals(data.playerName, "Guest", StringComparison.OrdinalIgnoreCase))
        {
            EnsureNameRegisteredLocally(data.playerName);
        }
        if (data.hasPhone && IsPhoneNumberValidFormat(data.phoneNumber, out _))
        {
            EnsurePhoneRegisteredLocally(data.phoneNumber);
        }

        return data;
    }

    /// <summary>
    /// Deletes the save file and clears Hurricane save keys from PlayerPrefs.
    /// </summary>
    public void DeleteSave()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        try
        {
            if (File.Exists(_saveFilePath))
            {
                File.Delete(_saveFilePath);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[LocalSaveService] Failed deleting save file: {ex.Message}");
        }
#endif

        PlayerPrefs.DeleteKey(PrefSaveJsonFallback);
        PlayerPrefs.DeleteKey(PrefPlayerCash);
        PlayerPrefs.DeleteKey(PrefHasPhone);
        PlayerPrefs.DeleteKey(PrefPhoneNumber);
        PlayerPrefs.DeleteKey(PrefHasPassport);
        PlayerPrefs.DeleteKey(PrefCurrentCity);
        PlayerPrefs.DeleteKey(PrefWantedStars);
        PlayerPrefs.DeleteKey(PrefIsJailed);
        PlayerPrefs.DeleteKey(PrefActiveVpn);
        PlayerPrefs.Save();
    }

    #region IRegistryService Implementation

    public bool IsPlayerNameValidFormat(string playerName, out string error)
    {
        if (string.IsNullOrWhiteSpace(playerName))
        {
            error = "Player name cannot be empty.";
            return false;
        }

        string trimmed = playerName.Trim();
        if (!PlayerNameRegex.IsMatch(trimmed))
        {
            error = "Player name must be 2-16 characters (letters, numbers, spaces, _ or -).";
            return false;
        }

        error = "";
        return true;
    }

    public bool IsPhoneNumberValidFormat(string phoneNumber, out string error)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            error = "Phone number cannot be empty.";
            return false;
        }

        string trimmed = phoneNumber.Trim();
        if (!SixDigitPhoneRegex.IsMatch(trimmed))
        {
            error = "Phone number must be exactly 6 digits (000000-999999).";
            return false;
        }

        error = "";
        return true;
    }

    public Task<RegistryResult> CheckPlayerNameAvailableAsync(string playerName)
    {
        return Task.FromResult(CheckPlayerNameAvailable(playerName));
    }

    public Task<RegistryResult> RegisterPlayerNameAsync(string playerName, string previousName = null)
    {
        return Task.FromResult(TryRegisterPlayerName(playerName, previousName));
    }

    public Task<RegistryResult> ReleasePlayerNameAsync(string playerName)
    {
        if (!string.IsNullOrWhiteSpace(playerName))
        {
            LocalRegistryData reg = LoadRegistry();
            string trimmed = playerName.Trim();
            reg.registeredNames.RemoveAll(n => string.Equals(n, trimmed, StringComparison.OrdinalIgnoreCase));
            SaveRegistry(reg);
        }
        return Task.FromResult(RegistryResult.Ok(playerName ?? "", "Released"));
    }

    public Task<RegistryResult> CheckPhoneNumberAvailableAsync(string phoneNumber)
    {
        return Task.FromResult(CheckPhoneNumberAvailable(phoneNumber));
    }

    public Task<RegistryResult> RegisterPhoneNumberAsync(string phoneNumber, string ownerPlayerName)
    {
        return Task.FromResult(TryRegisterPhoneNumber(phoneNumber, ownerPlayerName));
    }

    public Task<RegistryResult> GenerateUniquePhoneNumberAsync(string ownerPlayerName)
    {
        return Task.FromResult(TryGenerateUniquePhoneNumber(ownerPlayerName));
    }

    public Task<RegistryResult> ReleasePhoneNumberAsync(string phoneNumber)
    {
        if (!string.IsNullOrWhiteSpace(phoneNumber))
        {
            LocalRegistryData reg = LoadRegistry();
            string trimmed = phoneNumber.Trim();
            reg.registeredPhones.RemoveAll(p => string.Equals(p, trimmed, StringComparison.Ordinal));
            SaveRegistry(reg);
        }
        return Task.FromResult(RegistryResult.Ok(phoneNumber ?? "", "Released"));
    }

    #endregion

    #region Synchronous Registry Helpers

    public RegistryResult CheckPlayerNameAvailable(string playerName)
    {
        if (!IsPlayerNameValidFormat(playerName, out string error))
        {
            return RegistryResult.Fail(error);
        }

        string trimmed = playerName.Trim();
        if (string.Equals(trimmed, "Guest", StringComparison.OrdinalIgnoreCase))
        {
            return RegistryResult.Ok(trimmed, "Guest name allowed.");
        }

        LocalRegistryData reg = LoadRegistry();
        bool taken = reg.registeredNames.Exists(n => string.Equals(n, trimmed, StringComparison.OrdinalIgnoreCase));
        return taken
            ? RegistryResult.Fail($"Name '{trimmed}' is already taken.")
            : RegistryResult.Ok(trimmed, "Name is available.");
    }

    public RegistryResult TryRegisterPlayerName(string playerName, string previousName = null)
    {
        if (!IsPlayerNameValidFormat(playerName, out string error))
        {
            return RegistryResult.Fail(error);
        }

        string trimmed = playerName.Trim();
        if (string.Equals(trimmed, "Guest", StringComparison.OrdinalIgnoreCase))
        {
            return RegistryResult.Ok(trimmed, "Guest name assigned.");
        }

        LocalRegistryData reg = LoadRegistry();
        bool sameAsPrevious = !string.IsNullOrWhiteSpace(previousName) &&
                              string.Equals(trimmed, previousName.Trim(), StringComparison.OrdinalIgnoreCase);

        if (!sameAsPrevious && reg.registeredNames.Exists(n => string.Equals(n, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            return RegistryResult.Fail($"Name '{trimmed}' is already taken.");
        }

        if (!string.IsNullOrWhiteSpace(previousName) && !sameAsPrevious)
        {
            string prevTrimmed = previousName.Trim();
            reg.registeredNames.RemoveAll(n => string.Equals(n, prevTrimmed, StringComparison.OrdinalIgnoreCase));
        }

        if (!reg.registeredNames.Exists(n => string.Equals(n, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            reg.registeredNames.Add(trimmed);
        }

        SaveRegistry(reg);
        return RegistryResult.Ok(trimmed, "Player name registered.");
    }

    public RegistryResult CheckPhoneNumberAvailable(string phoneNumber)
    {
        if (!IsPhoneNumberValidFormat(phoneNumber, out string error))
        {
            return RegistryResult.Fail(error);
        }

        string trimmed = phoneNumber.Trim();
        LocalRegistryData reg = LoadRegistry();
        bool taken = reg.registeredPhones.Exists(p => string.Equals(p, trimmed, StringComparison.Ordinal));
        return taken
            ? RegistryResult.Fail($"Phone number '{trimmed}' is already registered.")
            : RegistryResult.Ok(trimmed, "Phone number is available.");
    }

    public RegistryResult TryRegisterPhoneNumber(string phoneNumber, string ownerPlayerName)
    {
        if (!IsPhoneNumberValidFormat(phoneNumber, out string error))
        {
            return RegistryResult.Fail(error);
        }

        string trimmed = phoneNumber.Trim();
        LocalRegistryData reg = LoadRegistry();
        if (reg.registeredPhones.Exists(p => string.Equals(p, trimmed, StringComparison.Ordinal)))
        {
            return RegistryResult.Fail($"Phone number '{trimmed}' is already registered.");
        }

        reg.registeredPhones.Add(trimmed);
        SaveRegistry(reg);
        return RegistryResult.Ok(trimmed, "6-digit phone number registered.");
    }

    public RegistryResult TryGenerateUniquePhoneNumber(string ownerPlayerName)
    {
        LocalRegistryData reg = LoadRegistry();
        System.Random rng = new System.Random();

        for (int attempt = 0; attempt < 200; attempt++)
        {
            int num = rng.Next(100000, 1000000);
            string candidate = num.ToString("D6");
            if (!reg.registeredPhones.Exists(p => string.Equals(p, candidate, StringComparison.Ordinal)))
            {
                reg.registeredPhones.Add(candidate);
                SaveRegistry(reg);
                return RegistryResult.Ok(candidate, "Unique 6-digit phone number generated.");
            }
        }

        return RegistryResult.Fail("Could not generate a unique 6-digit phone number.");
    }

    #endregion

    private void EnsureNameRegisteredLocally(string playerName)
    {
        LocalRegistryData reg = LoadRegistry();
        string trimmed = playerName.Trim();
        if (!reg.registeredNames.Exists(n => string.Equals(n, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            reg.registeredNames.Add(trimmed);
            SaveRegistry(reg);
        }
    }

    private void EnsurePhoneRegisteredLocally(string phoneNumber)
    {
        LocalRegistryData reg = LoadRegistry();
        string trimmed = phoneNumber.Trim();
        if (!reg.registeredPhones.Exists(p => string.Equals(p, trimmed, StringComparison.Ordinal)))
        {
            reg.registeredPhones.Add(trimmed);
            SaveRegistry(reg);
        }
    }

    private LocalRegistryData LoadRegistry()
    {
        if (_registryCache != null) return _registryCache;

        LocalRegistryData reg = null;
#if !UNITY_WEBGL || UNITY_EDITOR
        try
        {
            if (File.Exists(_registryFilePath))
            {
                string json = File.ReadAllText(_registryFilePath);
                if (!string.IsNullOrWhiteSpace(json))
                {
                    reg = JsonUtility.FromJson<LocalRegistryData>(json);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[LocalSaveService] Failed reading registry file: {ex.Message}");
        }
#endif

        if (reg == null && PlayerPrefs.HasKey(PrefRegistryJsonFallback))
        {
            string fallback = PlayerPrefs.GetString(PrefRegistryJsonFallback, "");
            if (!string.IsNullOrWhiteSpace(fallback))
            {
                try
                {
                    reg = JsonUtility.FromJson<LocalRegistryData>(fallback);
                }
                catch { /* ignore malformed fallback */ }
            }
        }

        _registryCache = reg ?? new LocalRegistryData();
        if (_registryCache.registeredNames == null) _registryCache.registeredNames = new List<string>();
        if (_registryCache.registeredPhones == null) _registryCache.registeredPhones = new List<string>();
        return _registryCache;
    }

    private void SaveRegistry(LocalRegistryData reg)
    {
        _registryCache = reg;
        string json = JsonUtility.ToJson(reg, true);

#if !UNITY_WEBGL || UNITY_EDITOR
        try
        {
            string dir = Path.GetDirectoryName(_registryFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(_registryFilePath, json);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[LocalSaveService] Failed writing registry file: {ex.Message}");
        }
#endif

        PlayerPrefs.SetString(PrefRegistryJsonFallback, json);
        PlayerPrefs.Save();
    }
}
