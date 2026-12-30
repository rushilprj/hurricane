using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Manages audio, look sensitivity, and graphics quality settings,
/// persisting changes in GameSaveData via GameManager and PlayerPrefs.
/// </summary>
public class SettingsController : MonoBehaviour
{
    [Header("Panel")]
    [SerializeField] private GameObject settingsPanel;

    [Header("Audio Controls")]
    [SerializeField] private Toggle musicToggle;
    [SerializeField] private Toggle sfxToggle;
    [SerializeField] private Slider masterVolumeSlider;
    [SerializeField] private Slider musicVolumeSlider;
    [SerializeField] private Slider sfxVolumeSlider;

    [Header("Gameplay & Graphics Controls")]
    [SerializeField] private Slider sensitivitySlider;
    [SerializeField] private TMP_Dropdown qualityDropdown;
    [SerializeField] private Button resetDefaultsButton;

    public event Action<float> OnSensitivityChanged;
    public event Action<bool, float> OnMusicSettingsChanged;
    public event Action<bool, float> OnSfxSettingsChanged;

    public float LookSensitivity { get; private set; } = 1f;
    public bool MusicEnabled { get; private set; } = true;
    public bool SfxEnabled { get; private set; } = true;
    public float MasterVolume { get; private set; } = 1f;
    public float MusicVolume { get; private set; } = 0.8f;
    public float SfxVolume { get; private set; } = 1f;
    public int GraphicsQuality { get; private set; } = 2;

    private bool _isInitializingUI;

    private void Start()
    {
        LoadSettings();
        WireUIListeners();
        ApplyRuntimeSettings();
    }

    private void WireUIListeners()
    {
        if (musicToggle != null) musicToggle.onValueChanged.AddListener(SetMusicEnabled);
        if (sfxToggle != null) sfxToggle.onValueChanged.AddListener(SetSfxEnabled);
        if (masterVolumeSlider != null) masterVolumeSlider.onValueChanged.AddListener(SetMasterVolume);
        if (musicVolumeSlider != null) musicVolumeSlider.onValueChanged.AddListener(SetMusicVolume);
        if (sfxVolumeSlider != null) sfxVolumeSlider.onValueChanged.AddListener(SetSfxVolume);
        if (sensitivitySlider != null) sensitivitySlider.onValueChanged.AddListener(SetLookSensitivity);
        if (qualityDropdown != null) qualityDropdown.onValueChanged.AddListener(SetGraphicsQuality);
        if (resetDefaultsButton != null) resetDefaultsButton.onClick.AddListener(ResetToDefaults);
    }

    public void OpenSettings()
    {
        LoadSettings();
        if (settingsPanel != null) settingsPanel.SetActive(true);
    }

    public void CloseSettings()
    {
        SaveSettings();
        if (settingsPanel != null) settingsPanel.SetActive(false);
    }

    public void LoadSettings()
    {
        if (GameManager.Instance != null && GameManager.Instance.CurrentSave != null)
        {
            GameSaveData save = GameManager.Instance.CurrentSave;
            MusicEnabled = save.musicEnabled;
            SfxEnabled = save.sfxEnabled;
            MasterVolume = Mathf.Clamp01(save.masterVolume);
            MusicVolume = Mathf.Clamp01(save.musicVolume);
            SfxVolume = Mathf.Clamp01(save.sfxVolume);
            LookSensitivity = Mathf.Clamp(save.lookSensitivity, 0.1f, 5f);
            GraphicsQuality = save.graphicsQuality;
        }
        else
        {
            MusicEnabled = PlayerPrefs.GetInt("Settings_MusicEnabled", 1) == 1;
            SfxEnabled = PlayerPrefs.GetInt("Settings_SfxEnabled", 1) == 1;
            MasterVolume = PlayerPrefs.GetFloat("Settings_MasterVolume", 1f);
            MusicVolume = PlayerPrefs.GetFloat("Settings_MusicVolume", 0.8f);
            SfxVolume = PlayerPrefs.GetFloat("Settings_SfxVolume", 1f);
            LookSensitivity = PlayerPrefs.GetFloat("Settings_LookSensitivity", 1f);
            GraphicsQuality = PlayerPrefs.GetInt("Settings_GraphicsQuality", QualitySettings.GetQualityLevel());
        }

        SyncUIFromValues();
    }

    public void SaveSettings()
    {
        if (GameManager.Instance != null && GameManager.Instance.CurrentSave != null)
        {
            GameSaveData save = GameManager.Instance.CurrentSave;
            save.musicEnabled = MusicEnabled;
            save.sfxEnabled = SfxEnabled;
            save.masterVolume = MasterVolume;
            save.musicVolume = MusicVolume;
            save.sfxVolume = SfxVolume;
            save.lookSensitivity = LookSensitivity;
            save.graphicsQuality = GraphicsQuality;
            GameManager.Instance.SaveGame();
        }

        PlayerPrefs.SetInt("Settings_MusicEnabled", MusicEnabled ? 1 : 0);
        PlayerPrefs.SetInt("Settings_SfxEnabled", SfxEnabled ? 1 : 0);
        PlayerPrefs.SetFloat("Settings_MasterVolume", MasterVolume);
        PlayerPrefs.SetFloat("Settings_MusicVolume", MusicVolume);
        PlayerPrefs.SetFloat("Settings_SfxVolume", SfxVolume);
        PlayerPrefs.SetFloat("Settings_LookSensitivity", LookSensitivity);
        PlayerPrefs.SetInt("Settings_GraphicsQuality", GraphicsQuality);
        PlayerPrefs.Save();
    }

    public void SetMusicEnabled(bool enabled)
    {
        if (_isInitializingUI) return;
        MusicEnabled = enabled;
        ApplyRuntimeSettings();
        SaveSettings();
        OnMusicSettingsChanged?.Invoke(MusicEnabled, MusicVolume);
    }

    public void SetSfxEnabled(bool enabled)
    {
        if (_isInitializingUI) return;
        SfxEnabled = enabled;
        ApplyRuntimeSettings();
        SaveSettings();
        OnSfxSettingsChanged?.Invoke(SfxEnabled, SfxVolume);
    }

    public void SetMasterVolume(float volume)
    {
        if (_isInitializingUI) return;
        MasterVolume = Mathf.Clamp01(volume);
        ApplyRuntimeSettings();
        SaveSettings();
    }

    public void SetMusicVolume(float volume)
    {
        if (_isInitializingUI) return;
        MusicVolume = Mathf.Clamp01(volume);
        ApplyRuntimeSettings();
        SaveSettings();
        OnMusicSettingsChanged?.Invoke(MusicEnabled, MusicVolume);
    }

    public void SetSfxVolume(float volume)
    {
        if (_isInitializingUI) return;
        SfxVolume = Mathf.Clamp01(volume);
        ApplyRuntimeSettings();
        SaveSettings();
        OnSfxSettingsChanged?.Invoke(SfxEnabled, SfxVolume);
    }

    public void SetLookSensitivity(float sensitivity)
    {
        if (_isInitializingUI) return;
        LookSensitivity = Mathf.Clamp(sensitivity, 0.1f, 5f);
        SaveSettings();
        OnSensitivityChanged?.Invoke(LookSensitivity);
    }

    public void SetGraphicsQuality(int qualityIndex)
    {
        if (_isInitializingUI) return;
        GraphicsQuality = Mathf.Clamp(qualityIndex, 0, Mathf.Max(0, QualitySettings.names.Length - 1));
        ApplyRuntimeSettings();
        SaveSettings();
    }

    public void ResetToDefaults()
    {
        MusicEnabled = true;
        SfxEnabled = true;
        MasterVolume = 1f;
        MusicVolume = 0.8f;
        SfxVolume = 1f;
        LookSensitivity = 1f;
        GraphicsQuality = Mathf.Clamp(2, 0, Mathf.Max(0, QualitySettings.names.Length - 1));

        SyncUIFromValues();
        ApplyRuntimeSettings();
        SaveSettings();
        OnSensitivityChanged?.Invoke(LookSensitivity);
        OnMusicSettingsChanged?.Invoke(MusicEnabled, MusicVolume);
        OnSfxSettingsChanged?.Invoke(SfxEnabled, SfxVolume);
    }

    private void SyncUIFromValues()
    {
        _isInitializingUI = true;
        if (musicToggle != null) musicToggle.isOn = MusicEnabled;
        if (sfxToggle != null) sfxToggle.isOn = SfxEnabled;
        if (masterVolumeSlider != null) masterVolumeSlider.value = MasterVolume;
        if (musicVolumeSlider != null) musicVolumeSlider.value = MusicVolume;
        if (sfxVolumeSlider != null) sfxVolumeSlider.value = SfxVolume;
        if (sensitivitySlider != null) sensitivitySlider.value = LookSensitivity;
        if (qualityDropdown != null) qualityDropdown.value = GraphicsQuality;
        _isInitializingUI = false;
    }

    private void ApplyRuntimeSettings()
    {
        AudioListener.volume = MasterVolume;
        if (QualitySettings.names.Length > 0)
        {
            int clamped = Mathf.Clamp(GraphicsQuality, 0, QualitySettings.names.Length - 1);
            if (QualitySettings.GetQualityLevel() != clamped)
            {
                QualitySettings.SetQualityLevel(clamped, true);
            }
        }
    }
}
