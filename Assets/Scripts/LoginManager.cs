using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections;
using UnityEngine.Video; 
using UnityEngine.EventSystems; 
using UnityEngine.InputSystem; // #--------- Path: New Input System ko bulletproof banane ke liye

public class LoginManager : MonoBehaviour
{
    // #---------
    // Path: Main UI Panels Setup
    // #---------
    [Header("Main Panels")]
    public GameObject splashPanel;          
    public GameObject loginPanel;           
    public GameObject googleNameInputPanel; 
    public GameObject lobbyPanel;            
    public GameObject mainGamePanel;         

    // #---------
    // Path: Text and Input Fields
    // #---------
    [Header("Lobby Text")]
    public TMP_Text lobbyUsernameText;      

    [Header("Google Flow Inputs")]
    public TMP_InputField googleNameInput;  

    // #---------
    // Path: Buttons Configuration
    // #---------
    [Header("Buttons")]
    public Button guestLoginBtn;            
    public Button googleLoginBtn;           
    public Button submitGoogleNameBtn;      
    public Button lobbyLogoutBtn;           

    // #---------
    // Path: Lobby Video Setup
    // #---------
    [Header("Lobby Video Settings")]
    public VideoPlayer lobbyVideoPlayer;    

    // #---------
    // Path: Internal Logic & Animation Variables
    // #---------
    private Color originalColor;            
    private Image buttonImage;              
    private bool isLobbyActive = false;     

    private Color logoutOriginalColor;      
    private Image logoutButtonImage;        

    // #---------
    // Path: Initialization
    // #---------
    void Start()
    {
        // 1. Game shuru hote hi sirf Splash Screen active hogi
        ShowPanel(splashPanel);

        // 2. Exact 9 second ke baad automatic Login Panel khulega
        Invoke("ShowLoginPanel", 9f);
        
        // 3. Sabhi Buttons aur Video Events ko auto-connect kar rahe hain
        guestLoginBtn.onClick.AddListener(OnGuestLoginClick);
        googleLoginBtn.onClick.AddListener(OnGoogleLoginClick);
        submitGoogleNameBtn.onClick.AddListener(OnSubmitGoogleName);
        lobbyLogoutBtn.onClick.AddListener(OnLogoutClick);

        if (lobbyVideoPlayer != null)
        {
            lobbyVideoPlayer.loopPointReached += OnLobbyVideoEnd; 
        }

        // ⭐ BULLETPROOF FIX: Name input field ko strict 10 characters par limit kar diya
        if (googleNameInput != null)
        {
            googleNameInput.characterLimit = 10;
        }

        // 4. Confirm button ka original rang save kar rahe hain
        if (submitGoogleNameBtn != null)
        {
            buttonImage = submitGoogleNameBtn.GetComponent<Image>();
            if (buttonImage != null)
            {
                originalColor = buttonImage.color;
            }
        }

        // 5. Logout button ka original rang save kar rahe hain
        if (lobbyLogoutBtn != null)
        {
            logoutButtonImage = lobbyLogoutBtn.GetComponent<Image>();
            if (logoutButtonImage != null)
            {
                logoutOriginalColor = logoutButtonImage.color;
            }
        }
    }

    // #---------
    // Path: Screen Tracker & Tap Detection
    // #---------
    void Update()
    {
        // New Input System ke mutabik screen touch/click check karne ka tarika
        if (isLobbyActive && Pointer.current != null && Pointer.current.press.wasPressedThisFrame)
        {
            // Check ki player UI Buttons (jaise Logout) par toh touch nahi kar raha
            if (!EventSystem.current.IsPointerOverGameObject())
            {
                OnPlayClick(); // Screen tap par direct main game load hoga
            }
        }
    }

    // #---------
    // Path: Auto Transition To Login
    // #---------
    void ShowLoginPanel()
    {
        ShowPanel(loginPanel);
    }

    // #---------
    // Path: Panel Management Helper
    // #---------
    void ShowPanel(GameObject panelToShow)
    {
        if (splashPanel != null) splashPanel.SetActive(false);
        if (loginPanel != null) loginPanel.SetActive(false);
        if (googleNameInputPanel != null) googleNameInputPanel.SetActive(false);
        if (lobbyPanel != null) lobbyPanel.SetActive(false);
        if (mainGamePanel != null) mainGamePanel.SetActive(false);

        if (panelToShow != null)
        {
            panelToShow.SetActive(true);
        }

        isLobbyActive = (panelToShow == lobbyPanel);
    }

    // #---------
    // Path: Guest Login Click Action
    // #---------
    void OnGuestLoginClick()
    {
        // Random numbers completely removed, clean aur bada name show hoga
        string defaultName = "Guest";
        SetPlayerNameAndLoadLobby(defaultName);
    }

    // #---------
    // Path: Google Login Click Action
    // #---------
    void OnGoogleLoginClick()
    {
        ShowPanel(googleNameInputPanel);
    }

    // #---------
    // Path: Submit Google Name Action
    // #---------
    void OnSubmitGoogleName()
    {
        string chosenName = googleNameInput.text.Trim();
        
        if (!string.IsNullOrEmpty(chosenName))
        {
            StartCoroutine(PlayClickAnimationAndSubmit(chosenName));
        }
        else
        {
            Debug.LogWarning("Bhai, pehle box me naam toh likho!");
        }
    }

    // #---------
    // Path: Button Click Animation (Confirm Button - ONLY COLOR CHANGE, NO SCALE)
    // #---------
    IEnumerator PlayClickAnimationAndSubmit(string finalName)
    {
        if (buttonImage != null)
        {
            buttonImage.color = Color.red; 
        }

        yield return new WaitForSeconds(0.05f); // Instant super-fast response delay

        if (buttonImage != null)
        {
            buttonImage.color = originalColor;
        }

        SetPlayerNameAndLoadLobby(finalName);
    }

    // #---------
    // Path: Gameplay Loading Action
    // #---------
    void OnPlayClick()
    {
        ShowPanel(mainGamePanel);
        Debug.Log("Main Game Screen Loaded!");
    }

    // #---------
    // Path: Video Auto End Action
    // #---------
    void OnLobbyVideoEnd(VideoPlayer vp)
    {
        OnPlayClick(); 
    }

    // #---------
    // Path: Lobby Logout Button Action
    // #---------
    void OnLogoutClick()
    {
        StartCoroutine(PlayLogoutAnimationAndAction());
    }

    // #---------
    // Path: Button Click Animation (Logout Button - ONLY COLOR CHANGE, NO SCALE)
    // #---------
    IEnumerator PlayLogoutAnimationAndAction()
    {
        if (logoutButtonImage != null)
        {
            logoutButtonImage.color = Color.red; 
        }

        yield return new WaitForSeconds(0.05f); // Instant super-fast response delay

        if (logoutButtonImage != null)
        {
            logoutButtonImage.color = logoutOriginalColor;
        }

        PlayerPrefs.DeleteKey("PlayerName");
        ShowPanel(loginPanel);
        Debug.Log("Logged Out!");
    }

    // #---------
    // Path: Finalization & Data Saving
    // #---------
    void SetPlayerNameAndLoadLobby(string finalName)
    {
        PlayerPrefs.SetString("PlayerName", finalName);
        PlayerPrefs.Save();

        if (lobbyUsernameText != null)
        {
            lobbyUsernameText.text = finalName;
        }
        
        ShowPanel(lobbyPanel);
    }
}