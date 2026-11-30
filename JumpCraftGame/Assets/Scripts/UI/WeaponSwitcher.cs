using UnityEngine;
using UnityEngine.UI;

public class SpriteSwitcher : MonoBehaviour
{
    public static SpriteSwitcher Instance;

    [Header("Target Wizards")]
    public WizardAnimator targetWizardP1;
    public WizardAnimator targetWizardP2;

    [Header("HUD Button Images")]
    [Tooltip("Drag the Singleplayer wand button's Image here")]
    public Image singleplayerButtonImage;
    [Tooltip("Drag the Multiplayer wand button's Image here")]
    public Image multiplayerButtonImage;

    [Header("Sprite Options")]
    public Sprite defaultSprite;
    public Sprite craftedSprite;

    [Header("Held Weapon")]
    public Sprite defaultHeldWeapon;
    public Sprite craftedHeldWeapon;

    [Header("State Tracking")]
    [SerializeField] private bool _isUnlocked = false;
    [SerializeField] private bool _isToggledOn = false;

    public bool SkullStaffUnlocked => _isUnlocked;
    public bool IsToggledOn => _isToggledOn;
    public bool IsDefaultImage => !_isToggledOn;

    /// <summary>The orb-firing weapon the wizards hold when it is in hand: the default staff or the skull wand.</summary>
    public Sprite CurrentHeldWeapon => _isToggledOn && craftedHeldWeapon != null ? craftedHeldWeapon : defaultHeldWeapon;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }

        if (singleplayerButtonImage == null) singleplayerButtonImage = GetComponent<Image>();
        ApplyButtonSprites(defaultSprite);
    }

    private void Start()
    {
        ResolveWizards();
        UpdateHeldWeapon();
    }

    private void ResolveWizards()
    {
        PlayerMovement[] players = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        foreach (var p in players)
        {
            var anim = p.GetComponent<WizardAnimator>();
            if (anim == null) continue;

            if (p.isPlayerTwo && targetWizardP2 == null)
                targetWizardP2 = anim;
            else if (!p.isPlayerTwo && targetWizardP1 == null)
                targetWizardP1 = anim;
        }

        if (targetWizardP1 == null)
            targetWizardP1 = FindAnyObjectByType<WizardAnimator>();
    }

    public void UnlockAndActivate()
    {
        if (_isUnlocked) return;

        _isUnlocked = true;
        _isToggledOn = true;

        ApplyButtonSprites(craftedSprite);
        Debug.Log("SkullWand weapon sprite unlocked and activated!");
        UpdateHeldWeapon();
    }

    public void OnClickButton()
    {
        if (!_isUnlocked) return;

        _isToggledOn = !_isToggledOn;
        ApplyButtonSprites(_isToggledOn ? craftedSprite : defaultSprite);
        UpdateHeldWeapon();
    }

    private void ApplyButtonSprites(Sprite spriteToApply)
    {
        if (spriteToApply == null) return;
        if (singleplayerButtonImage != null) singleplayerButtonImage.sprite = spriteToApply;
        if (multiplayerButtonImage != null) multiplayerButtonImage.sprite = spriteToApply;
    }

    private void UpdateHeldWeapon()
    {
        if (targetWizardP1 == null || targetWizardP2 == null) ResolveWizards();

        Sprite held = CurrentHeldWeapon;
        if (held == null) return;

        ApplyHeldWeapon(targetWizardP1, held);
        ApplyHeldWeapon(targetWizardP2, held);
    }

    // Only a wizard holding the orb staff changes weapon; one pouring a crafted elemental staff keeps it.
    private static void ApplyHeldWeapon(WizardAnimator wizard, Sprite held)
    {
        if (wizard == null) return;
        WandBelt belt = wizard.GetComponent<WandBelt>();
        if (belt != null && !belt.StaffInHand) return;
        wizard.SetWeapon(held);
    }
}