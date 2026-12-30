using System;
using System.Threading.Tasks;

/// <summary>
/// Result returned by registry validation and registration operations.
/// </summary>
[Serializable]
public struct RegistryResult
{
    public bool success;
    public string message;
    public string value;

    public RegistryResult(bool success, string message, string value = "")
    {
        this.success = success;
        this.message = message;
        this.value = value;
    }

    public static RegistryResult Ok(string value, string message = "OK")
    {
        return new RegistryResult(true, message, value);
    }

    public static RegistryResult Fail(string message, string value = "")
    {
        return new RegistryResult(false, message, value);
    }
}

/// <summary>
/// Backend-ready interface for validating and registering unique player names and unique 6-digit phone numbers.
/// Implement this interface with a remote backend (e.g., Firebase, PlayFab, REST API) without changing gameplay callers.
/// </summary>
public interface IRegistryService
{
    /// <summary>Validates player name formatting rules locally.</summary>
    bool IsPlayerNameValidFormat(string playerName, out string error);

    /// <summary>Validates 6-digit phone number formatting rules locally.</summary>
    bool IsPhoneNumberValidFormat(string phoneNumber, out string error);

    /// <summary>Checks whether a player name is available for registration.</summary>
    Task<RegistryResult> CheckPlayerNameAvailableAsync(string playerName);

    /// <summary>Registers a unique player name, optionally releasing a previous name.</summary>
    Task<RegistryResult> RegisterPlayerNameAsync(string playerName, string previousName = null);

    /// <summary>Releases a previously registered player name.</summary>
    Task<RegistryResult> ReleasePlayerNameAsync(string playerName);

    /// <summary>Checks whether a 6-digit phone number is available for registration.</summary>
    Task<RegistryResult> CheckPhoneNumberAvailableAsync(string phoneNumber);

    /// <summary>Registers a unique 6-digit phone number for the given player.</summary>
    Task<RegistryResult> RegisterPhoneNumberAsync(string phoneNumber, string ownerPlayerName);

    /// <summary>Generates and registers a unique random 6-digit phone number.</summary>
    Task<RegistryResult> GenerateUniquePhoneNumberAsync(string ownerPlayerName);

    /// <summary>Releases a previously registered 6-digit phone number.</summary>
    Task<RegistryResult> ReleasePhoneNumberAsync(string phoneNumber);
}
