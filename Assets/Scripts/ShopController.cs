using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum ShopItemType
{
    MachineGun,
    RocketLauncher,
    Grenade,
    Phone,
    Passport,
    VPN
}

/// <summary>
/// Clean economy/progression bridge interface so ShopController can integrate with
/// GameManager / PhoneAndPassportSystem / WantedSystem without tight coupling.
/// </summary>
public interface IShopEconomyProvider
{
    int GetCash();
    bool TrySpendCash(int amount);
    bool HasPhone();
    bool HasPassport();
    bool IsVpnActive();
    void GrantPhone();
    void GrantPassport();
    void ActivateVpn();
}

/// <summary>
/// Handles Shop UI logic for purchasing Weapons (Machine Gun, Rocket Launcher, Grenade)
/// and Progression/Utility items (Phone, Passport, VPN).
/// </summary>
public class ShopController : MonoBehaviour
{
    [Header("Shop Panel & Feedback UI")]
    [SerializeField] private GameObject shopPanel;
    [SerializeField] private TMP_Text cashText;
    [SerializeField] private TMP_Text statusText;

    [Header("Item Buttons (Optional Inspector Wiring)")]
    [SerializeField] private Button machineGunButton;
    [SerializeField] private Button rocketLauncherButton;
    [SerializeField] private Button grenadeButton;
    [SerializeField] private Button phoneButton;
    [SerializeField] private Button passportButton;
    [SerializeField] private Button vpnButton;

    [Header("References")]
    [SerializeField] private WeaponInventory weaponInventory;

    [Header("Prices")]
    [SerializeField] private int machineGunPrice = 1500;
    [SerializeField] private int rocketLauncherPrice = 5000;
    [SerializeField] private int grenadePrice = 300;
    [SerializeField] private int phonePrice = 500;
    [SerializeField] private int passportPrice = 1500;
    [SerializeField] private int vpnPrice = 300;

    [Header("Rules")]
    [SerializeField] private bool requirePhoneForPassport = true;

    private IShopEconomyProvider _economyProvider;

    // Optional delegate hooks for GameManager / coordinator wiring
    public Func<int> GetCashDelegate;
    public Func<int, bool> TrySpendCashDelegate;
    public Func<bool> HasPhoneDelegate;
    public Func<bool> HasPhoneNumberDelegate;
    public Func<bool> HasPassportDelegate;
    public Func<bool> IsVpnActiveDelegate;

    // Events for decoupled listeners (GameManager, PhoneAndPassportSystem, WantedSystem)
    public event Action<ShopItemType, int> OnItemPurchased;
    public event Action<WeaponType> OnWeaponPurchased;
    public event Action OnPhonePurchased;
    public event Action OnPassportPurchased;
    public event Action OnVpnPurchased;
    public event Action<string> OnPurchaseFailed;

    private void Awake()
    {
        if (weaponInventory == null)
            weaponInventory = FindFirstObjectByType<WeaponInventory>();

        WireButtonListeners();
    }

    private void Start()
    {
        RefreshShopUI();
    }

    public void SetEconomyProvider(IShopEconomyProvider provider)
    {
        _economyProvider = provider;
        RefreshShopUI();
    }

    private void WireButtonListeners()
    {
        if (machineGunButton != null) machineGunButton.onClick.AddListener(BuyMachineGun);
        if (rocketLauncherButton != null) rocketLauncherButton.onClick.AddListener(BuyRocketLauncher);
        if (grenadeButton != null) grenadeButton.onClick.AddListener(BuyGrenade);
        if (phoneButton != null) phoneButton.onClick.AddListener(BuyPhone);
        if (passportButton != null) passportButton.onClick.AddListener(BuyPassport);
        if (vpnButton != null) vpnButton.onClick.AddListener(BuyVpn);
    }

    public void OpenShop()
    {
        if (shopPanel != null) shopPanel.SetActive(true);
        RefreshShopUI();
    }

    public void CloseShop()
    {
        if (shopPanel != null) shopPanel.SetActive(false);
    }

    public void BuyMachineGun() => BuyItem(ShopItemType.MachineGun);
    public void BuyRocketLauncher() => BuyItem(ShopItemType.RocketLauncher);
    public void BuyGrenade() => BuyItem(ShopItemType.Grenade);
    public void BuyPhone() => BuyItem(ShopItemType.Phone);
    public void BuyPassport() => BuyItem(ShopItemType.Passport);
    public void BuyVpn() => BuyItem(ShopItemType.VPN);

    public int GetItemPrice(ShopItemType item)
    {
        return item switch
        {
            ShopItemType.MachineGun => machineGunPrice,
            ShopItemType.RocketLauncher => rocketLauncherPrice,
            ShopItemType.Grenade => grenadePrice,
            ShopItemType.Phone => phonePrice,
            ShopItemType.Passport => passportPrice,
            ShopItemType.VPN => vpnPrice,
            _ => 0
        };
    }

    public bool BuyItem(ShopItemType item)
    {
        int price = GetItemPrice(item);

        switch (item)
        {
            case ShopItemType.MachineGun:
                return TryBuyWeapon(WeaponType.MachineGun, item, price, allowRepeatForAmmo: true);

            case ShopItemType.RocketLauncher:
                return TryBuyWeapon(WeaponType.RocketLauncher, item, price, allowRepeatForAmmo: true);

            case ShopItemType.Grenade:
                return TryBuyWeapon(WeaponType.Grenade, item, price, allowRepeatForAmmo: true);

            case ShopItemType.Phone:
                if (GetHasPhone())
                {
                    FailPurchase("You already own a Phone.");
                    return false;
                }
                if (!TrySpendCash(price))
                {
                    FailPurchase($"Not enough cash! Need ${price:N0}.");
                    return false;
                }
                SetHasPhone(true);
                _economyProvider?.GrantPhone();
                OnPhonePurchased?.Invoke();
                CompletePurchase(item, price, "Phone purchased! Unique 6-digit number unlocked.");
                return true;

            case ShopItemType.Passport:
                if (requirePhoneForPassport && !GetHasPhone())
                {
                    FailPurchase("Buy a Phone first before getting a Passport!");
                    return false;
                }
                if (requirePhoneForPassport && !GetHasPhoneNumber())
                {
                    FailPurchase("Register a unique 6-digit phone number before buying a Passport!");
                    return false;
                }
                if (GetHasPassport())
                {
                    FailPurchase("You already own a Passport.");
                    return false;
                }
                if (!TrySpendCash(price))
                {
                    FailPurchase($"Not enough cash! Need ${price:N0}.");
                    return false;
                }
                SetHasPassport(true);
                _economyProvider?.GrantPassport();
                OnPassportPurchased?.Invoke();
                CompletePurchase(item, price, "Passport purchased! City border travel unlocked.");
                return true;

            case ShopItemType.VPN:
                if (GetIsVpnActive())
                {
                    FailPurchase("VPN is already active for your next border crossing.");
                    return false;
                }
                if (!TrySpendCash(price))
                {
                    FailPurchase($"Not enough cash! Need ${price:N0}.");
                    return false;
                }
                SetVpnActive(true);
                _economyProvider?.ActivateVpn();
                OnVpnPurchased?.Invoke();
                CompletePurchase(item, price, "VPN activated! Location hidden for border crossing.");
                return true;

            default:
                return false;
        }
    }

    private bool TryBuyWeapon(WeaponType weaponType, ShopItemType shopItem, int price, bool allowRepeatForAmmo)
    {
        if (weaponInventory != null && weaponInventory.IsWeaponOwned(weaponType) && !allowRepeatForAmmo)
        {
            FailPurchase($"{weaponType} is already owned.");
            return false;
        }

        if (!TrySpendCash(price))
        {
            FailPurchase($"Not enough cash! Need ${price:N0}.");
            return false;
        }

        if (weaponInventory != null)
            weaponInventory.UnlockWeapon(weaponType, autoEquip: true);

        OnWeaponPurchased?.Invoke(weaponType);
        CompletePurchase(shopItem, price, $"{weaponType} purchased!");
        return true;
    }

    private void CompletePurchase(ShopItemType item, int price, string message)
    {
        OnItemPurchased?.Invoke(item, price);
        SetStatusMessage(message);
        RefreshShopUI();
    }

    private void FailPurchase(string reason)
    {
        SetStatusMessage(reason);
        OnPurchaseFailed?.Invoke(reason);
        Debug.LogWarning($"[ShopController] {reason}");
    }

    public void RefreshShopUI()
    {
        if (cashText != null)
            cashText.text = $"CASH: ${GetCash():N0}";

        if (phoneButton != null)
            phoneButton.interactable = !GetHasPhone();

        if (passportButton != null)
            passportButton.interactable = !GetHasPassport() && (!requirePhoneForPassport || (GetHasPhone() && GetHasPhoneNumber()));

        if (vpnButton != null)
            vpnButton.interactable = !GetIsVpnActive();
    }

    private void SetStatusMessage(string message)
    {
        if (statusText != null)
            statusText.text = message;
    }

    // Economy & Progression accessors with clean PlayerPrefs fallback
    private int GetCash()
    {
        if (_economyProvider != null) return _economyProvider.GetCash();
        if (GetCashDelegate != null) return GetCashDelegate();
        return PlayerPrefs.GetInt("PlayerCash", 2000);
    }

    private bool TrySpendCash(int amount)
    {
        if (_economyProvider != null) return _economyProvider.TrySpendCash(amount);
        if (TrySpendCashDelegate != null) return TrySpendCashDelegate(amount);

        int cash = PlayerPrefs.GetInt("PlayerCash", 2000);
        if (cash < amount) return false;
        PlayerPrefs.SetInt("PlayerCash", cash - amount);
        PlayerPrefs.Save();
        return true;
    }

    private bool GetHasPhone()
    {
        if (_economyProvider != null) return _economyProvider.HasPhone();
        if (HasPhoneDelegate != null) return HasPhoneDelegate();
        return PlayerPrefs.GetInt("HasPhone", 0) == 1;
    }

    private bool GetHasPhoneNumber()
    {
        if (HasPhoneNumberDelegate != null) return HasPhoneNumberDelegate();
        if (PhoneAndPassportSystem.Instance != null)
            return PhoneAndPassportSystem.Instance.HasRegisteredPhoneNumber;
        if (GameManager.Instance != null && GameManager.Instance.CurrentSave != null)
        {
            string num = GameManager.Instance.CurrentSave.phoneNumber;
            return !string.IsNullOrEmpty(num) && num.Length == 6;
        }
        string saved = PlayerPrefs.GetString("PhoneNumber", string.Empty);
        return !string.IsNullOrEmpty(saved) && saved.Length == 6;
    }

    private void SetHasPhone(bool value)
    {
        PlayerPrefs.SetInt("HasPhone", value ? 1 : 0);
        PlayerPrefs.Save();
    }

    private bool GetHasPassport()
    {
        if (_economyProvider != null) return _economyProvider.HasPassport();
        if (HasPassportDelegate != null) return HasPassportDelegate();
        return PlayerPrefs.GetInt("HasPassport", 0) == 1;
    }

    private void SetHasPassport(bool value)
    {
        PlayerPrefs.SetInt("HasPassport", value ? 1 : 0);
        PlayerPrefs.Save();
    }

    private bool GetIsVpnActive()
    {
        if (_economyProvider != null) return _economyProvider.IsVpnActive();
        if (IsVpnActiveDelegate != null) return IsVpnActiveDelegate();
        return PlayerPrefs.GetInt("ActiveVpn", 0) == 1;
    }

    private void SetVpnActive(bool value)
    {
        PlayerPrefs.SetInt("ActiveVpn", value ? 1 : 0);
        PlayerPrefs.Save();
    }
}
