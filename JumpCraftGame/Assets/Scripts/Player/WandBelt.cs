using System;
using TMPro;
using UnityEngine;

/// <summary>
/// The wizard's weapons: the starting orb staff, plus the four elemental staffs (fire, ice,
/// lightning, wind) as he crafts them, each with its own charge.
///
/// Every wizard starts with only the orb staff in hand (WandShooter fires it). Crafting an
/// elemental staff from its two materials and picking it up unlocks it here (Unlock) and puts it
/// in his hand. Slot 0 is the orb staff and slots 1-4 the elemental staffs; PlayerMovement reads
/// the keys that pick a slot or step through the ones he has.
///
/// Each elemental staff has its own charge. Pouring a stream drains it; let go and, after a short
/// pause, it refills (the cooldown, then the reset). Drain a staff completely and it burns out: it
/// backfires on the wizard and stays dead until it has refilled all the way, more slowly than
/// usual. The other staffs can still be used meanwhile, so swapping is part of fighting.
/// </summary>
public class WandBelt : MonoBehaviour
{
    // Where the hand grips the wand art, in pixels from the top-left (between the shaft's two
    // columns), and how far above the grip each wand's gem is, where its stream pours out: fire,
    // ice, lightning, wind. Mirrors WAND_GRIP and WAND_TIPS in Tools/generate_element_sprites.py.
    public static readonly Vector2 GripPixel = new(6f, 21.5f);
    public static readonly float[] TipPixels = { 18f, 20.5f, 18.5f, 17.5f };

    /// <summary>Slots: 0 is the orb staff, 1-4 the elemental staffs.</summary>
    public const int SlotCount = Elements.Count + 1;

    [Header("Wand art (Art/Sprites/Wands)")]
    public Texture2D fireWand;
    public Texture2D iceWand;
    public Texture2D lightningWand;
    public Texture2D windWand;

    [Header("HUD")]
    public TMP_FontAsset hudFont;
    public RectTransform wandsContainer;
    public RectTransform itemsContainer;
    public RectTransform secondaryItemsContainer;

    [Header("Unlocks")]
    [Tooltip("Testing: start with every elemental staff instead of crafting them.")]
    public bool startWithAllWands;

    [Header("Charge")]
    [Tooltip("Seconds of continuous pouring that drain each wand: fire, ice, lightning, wind.")]
    public float[] drainSeconds = { 3.2f, 3.8f, 2.6f, 4.2f };
    [Tooltip("Pause after letting go before a wand starts refilling.")]
    public float resetDelay = 0.45f;
    [Tooltip("Seconds to refill an empty wand normally.")]
    public float refillSeconds = 1.8f;
    [Tooltip("Seconds to refill a burnt-out wand. It can't be used until it is full.")]
    public float burnoutRefillSeconds = 5f;

    [Tooltip("Testing: wands never drain (the test bench toggles this).")]
    public bool unlimitedCharge;

    /// <summary>The elemental staff last taken in hand (what WandCaster pours when StaffInHand is false).</summary>
    public Element Current { get; private set; } = Element.Fire;

    /// <summary>True while the orb staff is in hand rather than an elemental staff.</summary>
    public bool StaffInHand { get; private set; } = true;

    /// <summary>The slot in hand: 0 for the orb staff, 1-4 for an elemental staff.</summary>
    public int CurrentSlot => StaffInHand ? 0 : (int)Current + 1;

    /// <summary>Raised when a wand is drained completely.</summary>
    public event Action<Element> BurntOut;
    /// <summary>Raised when the wizard changes weapon, with the new slot (0 is the orb staff).</summary>
    public event Action<int> Switched;
    /// <summary>Raised when a crafted elemental staff is added to the belt.</summary>
    public event Action<Element> Unlocked;

    readonly float[] charge = { 1f, 1f, 1f, 1f };
    readonly bool[] burnt = new bool[Elements.Count];
    readonly bool[] owned = new bool[Elements.Count];
    readonly float[] idle = new float[Elements.Count];
    readonly bool[] drainedThisFrame = new bool[Elements.Count];
    Sprite[] held;
    Sprite[] icons;
    WizardAnimator wizard;
    PlayerMovement movement;
    float staffTipPixels = 20f;
    Sprite staffSprite;

    void Awake()
    {
        wizard = GetComponent<WizardAnimator>();
        movement = GetComponent<PlayerMovement>();
        if (wizard != null)
        {
            staffTipPixels = wizard.weaponTipPixels;
            staffSprite = wizard.weapon;
        }
        var textures = new[] { fireWand, iceWand, lightningWand, windWand };
        held = new Sprite[Elements.Count];
        icons = new Sprite[Elements.Count];
        for (var i = 0; i < Elements.Count; i++)
        {
            var tex = textures[i];
            if (tex == null) continue;
            tex.filterMode = FilterMode.Point;
            var pivot = new Vector2(GripPixel.x / tex.width, 1f - GripPixel.y / tex.height);
            held[i] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, SpriteStrip.PixelsPerUnit, 0, SpriteMeshType.FullRect);
            held[i].name = $"HeldWand{(Element)i}";
            icons[i] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), SpriteStrip.PixelsPerUnit, 0, SpriteMeshType.FullRect);
        }
        if (startWithAllWands)
            for (var i = 0; i < Elements.Count; i++) owned[i] = true;
    }

    void Start()
    {
        WandHud.Create(this, wandsContainer, itemsContainer, secondaryItemsContainer);
        TakeStaff(true);
    }

    void Update()
    {
        if (movement == null) return;
        if (movement.WeaponSlotPicked >= 0) SelectSlot(movement.WeaponSlotPicked);
        if (movement.WeaponCycle != 0) Cycle(movement.WeaponCycle);
    }

    public Sprite HeldSprite(Element e) => held[(int)e];
    public Sprite Icon(Element e) => icons[(int)e];
    public float Charge(Element e) => charge[(int)e];
    public bool IsBurntOut(Element e) => burnt[(int)e];
    public bool Owns(Element e) => owned[(int)e];
    public float DrainSeconds(Element e) => drainSeconds[Mathf.Clamp((int)e, 0, drainSeconds.Length - 1)];

    /// <summary>True if the slot can be taken in hand: the orb staff always, an elemental staff once crafted.</summary>
    public bool HasSlot(int slot) => slot == 0 || (slot >= 1 && slot <= Elements.Count && owned[slot - 1]);

    /// <summary>The player this belt belongs to: 1 or 2.</summary>
    public int PlayerNumber => movement != null && movement.isPlayerTwo ? 2 : 1;

    /// <summary>True if this player picks weapons with the number keys 1-5 (WASD + mouse).</summary>
    public bool UsesNumberKeys => movement == null || movement.UsesMainKeyboard;

    /// <summary>Adds a crafted elemental staff to the belt and takes it in hand.</summary>
    public void Unlock(Element e)
    {
        var i = (int)e;
        var isNew = !owned[i];
        owned[i] = true;
        charge[i] = 1f;
        burnt[i] = false;
        Sfx.PlayFlat("weapon_get");
        if (isNew) Unlocked?.Invoke(e);
        Select(e, true);
    }

    /// <summary>Takes the orb staff in hand. Returns false if it already was.</summary>
    public bool TakeStaff(bool force = false)
    {
        if (StaffInHand && !force) return false;
        var changed = !StaffInHand;
        StaffInHand = true;
        if (wizard != null)
        {
            var sprite = SpriteSwitcher.Instance != null ? SpriteSwitcher.Instance.CurrentHeldWeapon : null;
            wizard.SetWeapon(sprite != null ? sprite : staffSprite, staffTipPixels);
        }
        if (changed && !force) Sfx.PlayFlat("wand_swap_orb");
        Switched?.Invoke(0);
        return true;
    }

    /// <summary>Takes an elemental staff in hand, if the wizard has crafted it. Returns false if not, or if it already was.</summary>
    public bool Select(Element e, bool force = false)
    {
        if (!owned[(int)e]) return false;
        if (e == Current && !StaffInHand && !force) return false;
        Current = e;
        StaffInHand = false;
        if (wizard != null && held[(int)e] != null) wizard.SetWeapon(held[(int)e], TipPixels[(int)e]);
        Sfx.PlayFlat($"wand_swap_{Sfx.ElementKey[(int)e]}");
        Switched?.Invoke((int)e + 1);
        return true;
    }

    /// <summary>Takes the weapon in a slot (0 the orb staff, 1-4 the elemental staffs) if the wizard has it.</summary>
    public bool SelectSlot(int slot)
    {
        if (!HasSlot(slot)) return false;
        return slot == 0 ? TakeStaff() : Select((Element)(slot - 1));
    }

    /// <summary>Steps to the next (or previous) weapon the wizard has, wrapping round.</summary>
    public void Cycle(int step)
    {
        var slot = CurrentSlot;
        for (var i = 0; i < SlotCount; i++)
        {
            slot = (slot + step + SlotCount) % SlotCount;
            if (HasSlot(slot))
            {
                SelectSlot(slot);
                return;
            }
        }
    }

    /// <summary>
    /// Drains a wand for one frame of pouring. Returns false if it has nothing left to pour,
    /// which burns it out the moment it empties.
    /// </summary>
    public bool Drain(Element e, float dt)
    {
        var i = (int)e;
        if (burnt[i]) return false;
        drainedThisFrame[i] = true;
        idle[i] = 0f;
        if (unlimitedCharge) return true;
        charge[i] -= dt / DrainSeconds(e);
        if (charge[i] > 0f) return true;
        charge[i] = 0f;
        burnt[i] = true;
        BurntOut?.Invoke(e);
        return false;
    }

    void LateUpdate()
    {
        var dt = Time.deltaTime;
        for (var i = 0; i < Elements.Count; i++)
        {
            if (drainedThisFrame[i])
            {
                drainedThisFrame[i] = false;
                continue;
            }
            idle[i] += dt;
            if (!burnt[i] && idle[i] < resetDelay) continue;
            charge[i] = Mathf.Min(1f, charge[i] + dt / (burnt[i] ? burnoutRefillSeconds : refillSeconds));
            if (burnt[i] && charge[i] >= 1f)
            {
                burnt[i] = false;
                // A burnt-out wand is usable again: a soft chime says so.
                Sfx.PlayFlat("wand_ready", 1f, 1f + 0.06f * i);
            }
        }
    }
}
