using System;
using System.Collections.Generic;

/// <summary>
/// Serializable player save state persisted to JSON and mirrored to PlayerPrefs.
/// </summary>
[Serializable]
public class GameSaveData
{
    public const string DefaultWeaponId = "Pistol";
    public const string DefaultCityId = "SmallTown";

    /// <summary>Unique player display name (or "Guest" before customization).</summary>
    public string playerName = "Guest";

    /// <summary>Current player cash balance in dollars.</summary>
    public int cash = 2000;

    /// <summary>Whether the player has purchased a mobile phone.</summary>
    public bool hasPhone = false;

    /// <summary>Unique 6-digit phone number assigned to the player (empty if not created).</summary>
    public string phoneNumber = "";

    /// <summary>Whether the player owns a valid travel passport.</summary>
    public bool hasPassport = false;

    /// <summary>List of owned weapon identifiers. Default Pistol is always owned.</summary>
    public List<string> ownedWeapons = new List<string> { DefaultWeaponId };

    /// <summary>Current city/region identifier (e.g., SmallTown, MidTierCity, GalaxyCity).</summary>
    public string currentCity = DefaultCityId;

    /// <summary>Current police wanted level (0 to 5 stars).</summary>
    public int wantedStars = 0;

    /// <summary>Whether the player is currently jailed.</summary>
    public bool isJailed = false;

    /// <summary>Whether a VPN is currently active for border escape.</summary>
    public bool activeVpn = false;

    /// <summary>Current player health.</summary>
    public int health = 100;

    /// <summary>Maximum player health.</summary>
    public int maxHealth = 100;

    /// <summary>Total number of completed missions.</summary>
    public int totalMissionsCompleted = 0;

    /// <summary>Total number of crimes committed.</summary>
    public int totalCrimesCommitted = 0;

    // Settings
    public bool musicEnabled = true;
    public bool sfxEnabled = true;
    public float masterVolume = 1f;
    public float musicVolume = 0.8f;
    public float sfxVolume = 1f;
    public float lookSensitivity = 1f;
    public int graphicsQuality = 2;

    /// <summary>ISO-8601 UTC timestamp of the last save.</summary>
    public string lastSavedUtc = "";

    /// <summary>
    /// Ensures required collections and baseline invariants (like owning the default Pistol) are valid after deserialization.
    /// </summary>
    public void EnsureDefaults()
    {
        if (string.IsNullOrWhiteSpace(playerName))
        {
            playerName = "Guest";
        }

        if (cash < 0)
        {
            cash = 0;
        }

        if (ownedWeapons == null)
        {
            ownedWeapons = new List<string>();
        }

        if (!ownedWeapons.Contains(DefaultWeaponId))
        {
            ownedWeapons.Insert(0, DefaultWeaponId);
        }

        if (string.IsNullOrWhiteSpace(currentCity))
        {
            currentCity = DefaultCityId;
        }

        if (wantedStars < 0) wantedStars = 0;
        if (wantedStars > 5) wantedStars = 5;

        if (maxHealth <= 0) maxHealth = 100;
        if (health < 0) health = 0;
        if (health > maxHealth) health = maxHealth;

        if (phoneNumber == null)
        {
            phoneNumber = "";
        }

        if (!hasPhone)
        {
            phoneNumber = "";
        }
    }

    /// <summary>
    /// Creates a deep copy of this save state.
    /// </summary>
    public GameSaveData Clone()
    {
        GameSaveData copy = (GameSaveData)MemberwiseClone();
        copy.ownedWeapons = ownedWeapons != null
            ? new List<string>(ownedWeapons)
            : new List<string> { DefaultWeaponId };
        return copy;
    }
}
