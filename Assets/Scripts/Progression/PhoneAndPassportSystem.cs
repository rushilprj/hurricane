using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Manages the core progression chain:
/// 1) Buy Phone -> 2) Create unique 6-digit Phone Number -> 3) Buy/Obtain Passport -> 4) Unlock inter-city travel.
/// </summary>
public class PhoneAndPassportSystem : MonoBehaviour
{
    public static PhoneAndPassportSystem Instance { get; private set; }

    [Header("Progression Pricing & Rules")]
    [Tooltip("Cash cost to purchase a mobile phone.")]
    [SerializeField] private int phoneCost = 500;

    [Tooltip("Cash cost to purchase a travel passport.")]
    [SerializeField] private int passportCost = 1500;

    [Tooltip("If true, player must own a phone and a registered 6-digit number before buying a passport.")]
    [SerializeField] private bool requirePhoneNumberForPassport = true;

    [Header("Optional UI References")]
    [SerializeField] private TMP_InputField phoneNumberInput;
    [SerializeField] private TMP_Text statusFeedbackText;
    [SerializeField] private TMP_Text phoneDisplayText;
    [SerializeField] private TMP_Text passportDisplayText;
    [SerializeField] private Button buyPhoneButton;
    [SerializeField] private Button submitPhoneNumberButton;
    [SerializeField] private Button randomPhoneNumberButton;
    [SerializeField] private Button buyPassportButton;

    // Events
    public event Action OnPhoneBought;
    public event Action<string> OnPhoneNumberCreated;
    public event Action OnPassportObtained;
    public event Action<string, string> OnTravelBlocked;   // (targetCity, reason)
    public event Action<string> OnTravelApproved;          // (targetCity)

    public int PhoneCost => phoneCost;
    public int PassportCost => passportCost;

    public bool HasPhone => GameManager.Instance != null && GameManager.Instance.HasPhone;
    public string PhoneNumber => GameManager.Instance != null ? GameManager.Instance.PhoneNumber : "";
    public bool HasRegisteredPhoneNumber => HasPhone && !string.IsNullOrEmpty(PhoneNumber);
    public bool HasPassport => GameManager.Instance != null && GameManager.Instance.HasPassport;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        if (phoneNumberInput != null)
        {
            phoneNumberInput.characterLimit = 6;
            phoneNumberInput.contentType = TMP_InputField.ContentType.IntegerNumber;
        }

        if (buyPhoneButton != null)
            buyPhoneButton.onClick.AddListener(() => TryBuyPhone(out _));

        if (submitPhoneNumberButton != null)
            submitPhoneNumberButton.onClick.AddListener(OnSubmitCustomNumberClicked);

        if (randomPhoneNumberButton != null)
            randomPhoneNumberButton.onClick.AddListener(() => TryGenerateRandomPhoneNumber(out _, out _));

        if (buyPassportButton != null)
            buyPassportButton.onClick.AddListener(() => TryBuyPassport(out _));

        RefreshUI();
    }

    private void OnEnable()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.OnPhonePurchased += RefreshUI;
            GameManager.Instance.OnPhoneNumberAssigned += HandlePhoneNumberAssigned;
            GameManager.Instance.OnPassportObtained += RefreshUI;
            GameManager.Instance.OnGameLoaded += HandleGameLoaded;
        }
    }

    private void OnDisable()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.OnPhonePurchased -= RefreshUI;
            GameManager.Instance.OnPhoneNumberAssigned -= HandlePhoneNumberAssigned;
            GameManager.Instance.OnPassportObtained -= RefreshUI;
            GameManager.Instance.OnGameLoaded -= HandleGameLoaded;
        }
    }

    private void HandlePhoneNumberAssigned(string _) => RefreshUI();
    private void HandleGameLoaded(GameSaveData _) => RefreshUI();

    /// <summary>
    /// Step 1: Purchases a phone if not already owned and player has enough cash.
    /// </summary>
    public bool TryBuyPhone(out string message)
    {
        if (GameManager.Instance == null)
        {
            message = "GameManager not ready.";
            SetFeedback(message);
            return false;
        }

        if (GameManager.Instance.HasPhone)
        {
            message = "You already own a phone.";
            SetFeedback(message);
            return false;
        }

        if (!GameManager.Instance.TrySpendCash(phoneCost, "Buy Phone"))
        {
            message = $"Insufficient cash. Phone costs ${phoneCost:N0}.";
            SetFeedback(message);
            return false;
        }

        GameManager.Instance.SetPhoneState(true, "");
        message = "Phone purchased! Now create your unique 6-digit number.";
        SetFeedback(message);
        OnPhoneBought?.Invoke();
        RefreshUI();
        return true;
    }

    /// <summary>
    /// Step 2a: Registers a player-chosen unique 6-digit phone number.
    /// </summary>
    public bool TryCreatePhoneNumber(string sixDigitNumber, out string message)
    {
        if (GameManager.Instance == null)
        {
            message = "GameManager not ready.";
            SetFeedback(message);
            return false;
        }

        if (!GameManager.Instance.HasPhone)
        {
            message = "Buy a phone first before creating a number.";
            SetFeedback(message);
            return false;
        }

        if (!string.IsNullOrEmpty(GameManager.Instance.PhoneNumber))
        {
            message = $"You already have a registered number: {GameManager.Instance.PhoneNumber}.";
            SetFeedback(message);
            return false;
        }

        string trimmed = (sixDigitNumber ?? "").Trim();
        RegistryResult result = GameManager.Instance.SaveService.TryRegisterPhoneNumber(trimmed, GameManager.Instance.PlayerName);
        if (!result.success)
        {
            message = result.message;
            SetFeedback(message);
            return false;
        }

        GameManager.Instance.SetPhoneState(true, result.value);
        message = $"Phone number {result.value} registered! You can now obtain a Passport.";
        SetFeedback(message);
        OnPhoneNumberCreated?.Invoke(result.value);
        RefreshUI();
        return true;
    }

    /// <summary>
    /// Step 2b: Generates and registers a unique random 6-digit phone number.
    /// </summary>
    public bool TryGenerateRandomPhoneNumber(out string assignedNumber, out string message)
    {
        assignedNumber = "";
        if (GameManager.Instance == null)
        {
            message = "GameManager not ready.";
            SetFeedback(message);
            return false;
        }

        if (!GameManager.Instance.HasPhone)
        {
            message = "Buy a phone first before generating a number.";
            SetFeedback(message);
            return false;
        }

        if (!string.IsNullOrEmpty(GameManager.Instance.PhoneNumber))
        {
            assignedNumber = GameManager.Instance.PhoneNumber;
            message = $"You already have a registered number: {assignedNumber}.";
            SetFeedback(message);
            return false;
        }

        RegistryResult result = GameManager.Instance.SaveService.TryGenerateUniquePhoneNumber(GameManager.Instance.PlayerName);
        if (!result.success)
        {
            message = result.message;
            SetFeedback(message);
            return false;
        }

        assignedNumber = result.value;
        GameManager.Instance.SetPhoneState(true, assignedNumber);
        message = $"Assigned unique number: {assignedNumber}.";
        SetFeedback(message);
        OnPhoneNumberCreated?.Invoke(assignedNumber);
        RefreshUI();
        return true;
    }

    /// <summary>
    /// Step 3a: Purchases a travel passport (requires phone + 6-digit number if configured).
    /// </summary>
    public bool TryBuyPassport(out string message)
    {
        if (GameManager.Instance == null)
        {
            message = "GameManager not ready.";
            SetFeedback(message);
            return false;
        }

        if (GameManager.Instance.HasPassport)
        {
            message = "You already have a valid Passport.";
            SetFeedback(message);
            return false;
        }

        if (requirePhoneNumberForPassport)
        {
            if (!GameManager.Instance.HasPhone)
            {
                message = "You must buy a Phone first.";
                SetFeedback(message);
                return false;
            }

            if (string.IsNullOrEmpty(GameManager.Instance.PhoneNumber))
            {
                message = "Register your 6-digit phone number before buying a Passport.";
                SetFeedback(message);
                return false;
            }
        }

        if (!GameManager.Instance.TrySpendCash(passportCost, "Buy Passport"))
        {
            message = $"Insufficient cash. Passport costs ${passportCost:N0}.";
            SetFeedback(message);
            return false;
        }

        GameManager.Instance.SetPassportState(true);
        message = "Passport obtained! Inter-city travel is now unlocked.";
        SetFeedback(message);
        OnPassportObtained?.Invoke();
        RefreshUI();
        return true;
    }

    /// <summary>
    /// Step 3b: Grants a passport directly (e.g., via mission reward) without charging cash.
    /// </summary>
    public void GrantPassport()
    {
        if (GameManager.Instance == null) return;
        if (GameManager.Instance.HasPassport) return;

        GameManager.Instance.SetPassportState(true);
        SetFeedback("Passport obtained! Inter-city travel unlocked.");
        OnPassportObtained?.Invoke();
        RefreshUI();
    }

    /// <summary>
    /// Checks whether the player can travel to targetCity. Blocks travel without a passport.
    /// </summary>
    public bool CanTravelToCity(string targetCity, out string blockReason)
    {
        if (GameManager.Instance == null)
        {
            blockReason = "GameManager not ready.";
            return false;
        }

        return GameManager.Instance.CanTravelToCity(targetCity, out blockReason);
    }

    /// <summary>
    /// Attempts to authorize travel to targetCity, firing OnTravelBlocked or OnTravelApproved.
    /// </summary>
    public bool TryTravelToCity(string targetCity, out string blockReason)
    {
        if (!CanTravelToCity(targetCity, out blockReason))
        {
            SetFeedback(blockReason);
            OnTravelBlocked?.Invoke(targetCity, blockReason);
            return false;
        }

        GameManager.Instance.SetCurrentCity(targetCity);
        OnTravelApproved?.Invoke(targetCity);
        return true;
    }

    private void OnSubmitCustomNumberClicked()
    {
        string input = phoneNumberInput != null ? phoneNumberInput.text : "";
        TryCreatePhoneNumber(input, out _);
    }

    private void SetFeedback(string msg)
    {
        if (statusFeedbackText != null)
        {
            statusFeedbackText.text = msg;
        }
    }

    public void RefreshUI()
    {
        if (phoneDisplayText != null)
        {
            if (!HasPhone) phoneDisplayText.text = "Phone: Not Owned";
            else if (string.IsNullOrEmpty(PhoneNumber)) phoneDisplayText.text = "Phone: Owned (No Number)";
            else phoneDisplayText.text = $"Phone: {PhoneNumber}";
        }

        if (passportDisplayText != null)
        {
            passportDisplayText.text = HasPassport ? "Passport: Valid" : "Passport: Required";
        }

        if (buyPhoneButton != null)
            buyPhoneButton.interactable = !HasPhone;

        if (submitPhoneNumberButton != null)
            submitPhoneNumberButton.interactable = HasPhone && string.IsNullOrEmpty(PhoneNumber);

        if (randomPhoneNumberButton != null)
            randomPhoneNumberButton.interactable = HasPhone && string.IsNullOrEmpty(PhoneNumber);

        if (buyPassportButton != null)
            buyPassportButton.interactable = !HasPassport && (!requirePhoneNumberForPassport || HasRegisteredPhoneNumber);
    }
}
