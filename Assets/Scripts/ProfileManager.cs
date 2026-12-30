using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Displays and manages the player's full profile summary (identity, cash, phone, passport, city, wanted, VPN, weapons).
/// Integrates cleanly with GameManager and LocalSaveService.
/// </summary>
public class ProfileManager : MonoBehaviour
{
    [Header("Panel & Actions")]
    [SerializeField] private GameObject profilePanel;
    [SerializeField] private Button saveNowButton;
    [SerializeField] private Button resetSaveButton;

    [Header("Profile UI Fields")]
    [SerializeField] private TMP_Text playerNameText;
    [SerializeField] private TMP_Text cashText;
    [SerializeField] private TMP_Text phoneText;
    [SerializeField] private TMP_Text passportText;
    [SerializeField] private TMP_Text cityText;
    [SerializeField] private TMP_Text wantedStarsText;
    [SerializeField] private TMP_Text vpnStatusText;
    [SerializeField] private TMP_Text weaponsSummaryText;

    private void OnEnable()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.OnCashChanged += OnCashChanged;
            GameManager.Instance.OnPlayerNameChanged += OnStringChanged;
            GameManager.Instance.OnPhonePurchased += RefreshProfile;
            GameManager.Instance.OnPhoneNumberAssigned += OnStringChanged;
            GameManager.Instance.OnPassportObtained += RefreshProfile;
            GameManager.Instance.OnCityChanged += OnStringChanged;
            GameManager.Instance.OnWantedStarsChanged += OnIntChanged;
            GameManager.Instance.OnVpnStateChanged += OnBoolChanged;
            GameManager.Instance.OnWeaponUnlocked += OnStringChanged;
            GameManager.Instance.OnGameLoaded += OnGameLoaded;
        }
    }

    private void OnDisable()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.OnCashChanged -= OnCashChanged;
            GameManager.Instance.OnPlayerNameChanged -= OnStringChanged;
            GameManager.Instance.OnPhonePurchased -= RefreshProfile;
            GameManager.Instance.OnPhoneNumberAssigned -= OnStringChanged;
            GameManager.Instance.OnPassportObtained -= RefreshProfile;
            GameManager.Instance.OnCityChanged -= OnStringChanged;
            GameManager.Instance.OnWantedStarsChanged -= OnIntChanged;
            GameManager.Instance.OnVpnStateChanged -= OnBoolChanged;
            GameManager.Instance.OnWeaponUnlocked -= OnStringChanged;
            GameManager.Instance.OnGameLoaded -= OnGameLoaded;
        }
    }

    private void Start()
    {
        if (saveNowButton != null)
            saveNowButton.onClick.AddListener(RequestSave);

        if (resetSaveButton != null)
            resetSaveButton.onClick.AddListener(ResetProfile);

        if (GameManager.Instance != null)
        {
            GameManager.Instance.SyncPlayerNameFromPrefs();
        }

        RefreshProfile();
    }

    public void OpenProfile()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SyncPlayerNameFromPrefs();
        }
        RefreshProfile();
        if (profilePanel != null) profilePanel.SetActive(true);
    }

    public void CloseProfile()
    {
        if (profilePanel != null) profilePanel.SetActive(false);
    }

    public void RequestSave()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SaveGame();
        }
    }

    public void ResetProfile()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.ResetSaveData();
            RefreshProfile();
        }
    }

    public void RefreshProfile()
    {
        if (GameManager.Instance == null || GameManager.Instance.CurrentSave == null) return;

        GameSaveData save = GameManager.Instance.CurrentSave;

        if (playerNameText != null) playerNameText.text = save.playerName;
        if (cashText != null) cashText.text = $"${save.cash:N0}";

        if (phoneText != null)
        {
            phoneText.text = save.hasPhone
                ? (string.IsNullOrEmpty(save.phoneNumber) ? "Phone Owned (No Number)" : save.phoneNumber)
                : "No Phone";
        }

        if (passportText != null)
            passportText.text = save.hasPassport ? "Passport: Valid" : "Passport: None";

        if (cityText != null)
            cityText.text = save.currentCity;

        if (wantedStarsText != null)
            wantedStarsText.text = $"{save.wantedStars}/5 Stars";

        if (vpnStatusText != null)
            vpnStatusText.text = save.activeVpn ? "VPN: Active" : "VPN: Off";

        if (weaponsSummaryText != null)
            weaponsSummaryText.text = save.ownedWeapons != null ? string.Join(", ", save.ownedWeapons) : "Pistol";
    }

    private void OnCashChanged(int _1, int _2, string _3) => RefreshProfile();
    private void OnStringChanged(string _) => RefreshProfile();
    private void OnIntChanged(int _) => RefreshProfile();
    private void OnBoolChanged(bool _) => RefreshProfile();
    private void OnGameLoaded(GameSaveData _) => RefreshProfile();
}
