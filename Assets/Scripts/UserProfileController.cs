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

    [Header("Default Values")]
    public string defaultUsername = "GUEST_4836";
    public int defaultCash = 2000;

    private string currentUsername;
    private int currentCash;

    void Start()
    {
        // Saved data load karo (agar pehli baar hai toh default values lega)
        currentUsername = PlayerPrefs.GetString("PlayerName", defaultUsername);
        currentCash = PlayerPrefs.GetInt("PlayerCash", defaultCash);

        UpdateUIElements();
    }

    // Profile Panel Open
    public void OpenProfilePanel()
    {
        userProfileDisplayPanel.SetActive(true);
    }

    // Profile Panel Close
    public void CloseProfilePanel()
    {
        userProfileDisplayPanel.SetActive(false);
    }

    // Confirm Name Change (-$500)
    public void ConfirmNameChange()
    {
        string newName = changeNameInput.text.Trim();

        if (string.IsNullOrEmpty(newName))
        {
            Debug.LogWarning("Naam khali nahi chhod sakte!");
            return;
        }

        if (currentCash >= 500)
        {
            currentCash -= 500;
            currentUsername = newName;

            // Data Permanent Save Karo
            PlayerPrefs.SetString("PlayerName", currentUsername);
            PlayerPrefs.SetInt("PlayerCash", currentCash);
            PlayerPrefs.Save();

            UpdateUIElements();
            changeNameInput.text = "";
            Debug.Log("Data successfully save ho gaya!");
        }
        else
        {
            Debug.LogError("Paise kam hain!");
        }
    }

    void UpdateUIElements()
    {
        if (usernameText != null) usernameText.text = currentUsername;
        if (topBarUsernameText != null) topBarUsernameText.text = currentUsername;
        if (cashText != null) cashText.text = "CASH: $" + currentCash.ToString("N0");
    }
}