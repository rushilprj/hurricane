using UnityEngine;
using TMPro;

public class UserProfileController : MonoBehaviour
{
    [Header("UI References")]
    public GameObject userProfileDisplayPanel;
    public TMP_Text usernameText;         // Profile Panel Username
    public TMP_Text topBarUsernameText;   // TopBar Username (Top Left)
    public TMP_Text cashText;             // Profile Panel Cash
    public TMP_InputField changeNameInput;

    [Header("Extended Progression UI (Optional)")]
    public TMP_Text phoneNumberText;
    public TMP_Text passportStatusText;
    public TMP_Text currentCityText;
    public TMP_Text feedbackText;

    [Header("Default Values & Economy")]
    public string defaultUsername = "GUEST_4836";
    public int defaultCash = 2000;
    public int nameChangeCost = 500;

    private string currentUsername;
    private int currentCash;

    void OnEnable()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.OnCashChanged += HandleCashChanged;
            GameManager.Instance.OnPlayerNameChanged += HandlePlayerNameChanged;
            GameManager.Instance.OnPhoneNumberAssigned += HandlePhoneChanged;
            GameManager.Instance.OnPassportObtained += RefreshFromGameManager;
            GameManager.Instance.OnCityChanged += HandleCityChanged;
            GameManager.Instance.OnGameLoaded += HandleGameLoaded;
        }
    }

    void OnDisable()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.OnCashChanged -= HandleCashChanged;
            GameManager.Instance.OnPlayerNameChanged -= HandlePlayerNameChanged;
            GameManager.Instance.OnPhoneNumberAssigned -= HandlePhoneChanged;
            GameManager.Instance.OnPassportObtained -= RefreshFromGameManager;
            GameManager.Instance.OnCityChanged -= HandleCityChanged;
            GameManager.Instance.OnGameLoaded -= HandleGameLoaded;
        }
    }

    void Start()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SyncPlayerNameFromPrefs();
            RefreshFromGameManager();
        }
        else
        {
            // Fallback if GameManager is not present in a standalone UI test scene
            currentUsername = PlayerPrefs.GetString("PlayerName", defaultUsername);
            currentCash = PlayerPrefs.GetInt("PlayerCash", defaultCash);
            UpdateUIElements();
        }
    }

    // Profile Panel Open
    public void OpenProfilePanel()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SyncPlayerNameFromPrefs();
            RefreshFromGameManager();
        }
        if (userProfileDisplayPanel != null)
        {
            userProfileDisplayPanel.SetActive(true);
        }
    }

    // Profile Panel Close
    public void CloseProfilePanel()
    {
        if (userProfileDisplayPanel != null)
        {
            userProfileDisplayPanel.SetActive(false);
        }
    }

    // Confirm Name Change (-$500)
    public void ConfirmNameChange()
    {
        string newName = changeNameInput != null ? changeNameInput.text.Trim() : "";

        if (string.IsNullOrEmpty(newName))
        {
            SetFeedback("Naam khali nahi chhod sakte!");
            Debug.LogWarning("Naam khali nahi chhod sakte!");
            return;
        }

        if (GameManager.Instance != null)
        {
            if (GameManager.Instance.TryChangePlayerName(newName, nameChangeCost, out string error))
            {
                if (changeNameInput != null) changeNameInput.text = "";
                RefreshFromGameManager();
                SetFeedback($"Name updated to {GameManager.Instance.PlayerName}!");
                Debug.Log("Data successfully save ho gaya!");
            }
            else
            {
                SetFeedback(error);
                Debug.LogWarning($"Name change failed: {error}");
            }
            return;
        }

        // Legacy fallback if GameManager is absent
        if (currentCash >= nameChangeCost)
        {
            currentCash -= nameChangeCost;
            currentUsername = newName;

            PlayerPrefs.SetString("PlayerName", currentUsername);
            PlayerPrefs.SetInt("PlayerCash", currentCash);
            PlayerPrefs.Save();

            UpdateUIElements();
            if (changeNameInput != null) changeNameInput.text = "";
            Debug.Log("Data successfully save ho gaya!");
        }
        else
        {
            Debug.LogError("Paise kam hain!");
        }
    }

    public void RefreshFromGameManager()
    {
        if (GameManager.Instance == null || GameManager.Instance.CurrentSave == null) return;

        currentUsername = GameManager.Instance.PlayerName;
        currentCash = GameManager.Instance.Cash;
        UpdateUIElements();
    }

    private void HandleCashChanged(int newCash, int delta, string reason) => RefreshFromGameManager();
    private void HandlePlayerNameChanged(string newName) => RefreshFromGameManager();
    private void HandlePhoneChanged(string phoneNumber) => RefreshFromGameManager();
    private void HandleCityChanged(string city) => RefreshFromGameManager();
    private void HandleGameLoaded(GameSaveData data) => RefreshFromGameManager();

    private void SetFeedback(string message)
    {
        if (feedbackText != null) feedbackText.text = message;
    }

    void UpdateUIElements()
    {
        if (usernameText != null) usernameText.text = currentUsername;
        if (topBarUsernameText != null) topBarUsernameText.text = currentUsername;
        if (cashText != null) cashText.text = "CASH: $" + currentCash.ToString("N0");

        if (GameManager.Instance != null && GameManager.Instance.CurrentSave != null)
        {
            GameSaveData save = GameManager.Instance.CurrentSave;
            if (phoneNumberText != null)
            {
                phoneNumberText.text = save.hasPhone
                    ? (string.IsNullOrEmpty(save.phoneNumber) ? "PHONE: Unregistered" : $"PHONE: {save.phoneNumber}")
                    : "PHONE: None";
            }

            if (passportStatusText != null)
            {
                passportStatusText.text = save.hasPassport ? "PASSPORT: Verified" : "PASSPORT: None";
            }

            if (currentCityText != null)
            {
                currentCityText.text = $"CITY: {save.currentCity}";
            }
        }
    }
}