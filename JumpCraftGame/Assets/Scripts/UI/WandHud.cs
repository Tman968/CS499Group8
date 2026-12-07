using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A player's weapons and crafting materials on screen.
///
/// The belt: five carved-stone slots, the orb staff first and then the fire, ice, electric and
/// wind staffs, each with its key and a charge meter. A staff not yet crafted is a dark silhouette
/// in its slot. The weapon in hand is raised and glows; a burnt-out staff is cracked and its meter
/// pulses red while it recovers.
///
/// The pouch, above the belt: the eight elemental materials and how many of each the player
/// carries. Clicking one drops it in front of the wizard, to craft with on a crafting island
/// (two of a kind, side by side, make one staff); hovering names it.
///
/// A controller player does the same with their crosshair (PlayerCrosshair): resting it on a belt
/// slot or a material highlights and names it, and pulling the trigger equips or drops it.
///
/// Player 1's block sits in the bottom-left of the screen (above the item notifications), Player 2's beside it.
/// Built at runtime, so it needs nothing in the scene.
/// </summary>
public class WandHud : MonoBehaviour
{
    const int SlotPx = 22;
    const float Scale = 2.4f;
    const float BeltGap = 8f;
    const float PouchSlot = 26f;
    const float PouchGap = 4f;
    const float BlockGap = 34f;
    // Clear of the item notification popup, which sits along the bottom-left edge of the screen.
    const float BottomMargin = 92f;

    // The orb staff's glow, matching WandShooter's default staff.
    static readonly Color StaffGlow = new(0.45f, 1f, 0.4f, 1f);

    [Header("Movable Containers")]
    public RectTransform wandsContainer;
    public RectTransform itemsContainer;
    public RectTransform secondaryItemsContainer;

    class Slot
    {
        public RectTransform root;
        public Image frame, glow, icon, meterBack, meterFill, crack;
        public TextMeshProUGUI key;
    }

    static readonly System.Collections.Generic.List<WandHud> all = new();

    WandBelt belt;
    Slot[] slots;
    TextMeshProUGUI label;
    float labelTimer;
    int labelSlot;
    string hoverText;
    Color hoverColor;
    // What a controller player's crosshair is resting on: a belt slot (-1 for none) or a material.
    int crosshairSlot = -1;
    InventorySlot crosshairMaterial;

    /// <summary>The HUD of player 1 or 2, or null if it hasn't been built.</summary>
    public static WandHud For(int playerNumber)
    {
        foreach (var hud in all)
            if (hud != null && hud.belt != null && hud.belt.PlayerNumber == playerNumber) return hud;
        return null;
    }

    /// <summary>The belt slot (0 the orb staff, 1-4 the elemental staffs) under a screen point, or -1.</summary>
    public int BeltSlotAt(Vector2 screenPoint)
    {
        if (slots == null) return -1;
        for (var i = 0; i < slots.Length; i++)
            if (RectTransformUtility.RectangleContainsScreenPoint(slots[i].root, screenPoint, null)) return i;
        return -1;
    }

    /// <summary>Tells the HUD what this player's controller crosshair is on, so it can highlight and name it.</summary>
    public void SetCrosshairTarget(int beltSlot, InventorySlot material)
    {
        crosshairSlot = beltSlot;
        if (material == crosshairMaterial) return;
        // The material under the crosshair swells a little.
        if (crosshairMaterial != null) crosshairMaterial.transform.localScale = Vector3.one;
        crosshairMaterial = material;
        if (crosshairMaterial != null) crosshairMaterial.transform.localScale = Vector3.one * 1.15f;
    }

    // The label for whatever the crosshair is on, or null.
    bool CrosshairLabel(out string text, out Color color)
    {
        text = null;
        color = Color.white;
        if (crosshairMaterial != null && ElementalItems.TryGetMaterial(crosshairMaterial.itemID, out var m))
        {
            text = crosshairMaterial.Count > 0 ? $"{m.name}  (RT to drop)" : m.name;
            color = Elements.Glow(m.element);
            return true;
        }
        if (crosshairSlot >= 0)
        {
            var owned = belt.HasSlot(crosshairSlot);
            text = !owned ? $"{SlotName(crosshairSlot)}  (not crafted)"
                : belt.CurrentSlot == crosshairSlot ? SlotName(crosshairSlot)
                : $"{SlotName(crosshairSlot)}  (RT to equip)";
            color = owned ? SlotGlow(crosshairSlot) : new Color(0.6f, 0.56f, 0.64f);
            return true;
        }
        return false;
    }

    public static WandHud Create(
    WandBelt belt,
    RectTransform wandsContainer = null,
    RectTransform itemsContainer = null,
    RectTransform secondaryItemsContainer = null)
    {
        var go = new GameObject($"WandHudP{belt.PlayerNumber}");
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        go.AddComponent<GraphicRaycaster>();

        var hud = go.AddComponent<WandHud>();
        hud.belt = belt;
        hud.wandsContainer = wandsContainer;
        hud.itemsContainer = itemsContainer;
        hud.secondaryItemsContainer = secondaryItemsContainer;
        hud.Build();
        all.Add(hud);
        return hud;
    }

    void OnDestroy()
    {
        all.Remove(this);
        if (crosshairMaterial != null) crosshairMaterial.transform.localScale = Vector3.one;
        if (belt != null) belt.Switched -= OnSwitched;
        InventorySlot.Hovered -= OnHovered;
    }

    void Build()
    {
        var frameSprite = MakeSprite(DrawFrame(false));
        var glowSprite = MakeSprite(DrawFrame(true));
        var crackSprite = MakeSprite(DrawCrack());
        var white = MakeSprite(Solid(2, 2, Color.white));

        var size = SlotPx * Scale;
        var gap = BeltGap;
        var count = WandBelt.SlotCount;
        var corner = Vector2.zero;
        var width = count * size + (count - 1) * gap;
        // Player 2's block sits to the right of Player 1's.
        var left = 16f + (belt.PlayerNumber - 1) * (width + BlockGap);

        var bar = new GameObject("Belt", typeof(RectTransform)).GetComponent<RectTransform>();
        bar.SetParent(transform, false);
        bar.anchorMin = bar.anchorMax = corner;
        bar.pivot = corner;
        bar.anchoredPosition = new Vector2(left, BottomMargin);
        bar.sizeDelta = new Vector2(width, size + 40f);

        var targetWandsContainer = wandsContainer != null ? wandsContainer : bar;

        slots = new Slot[count];
        for (var i = 0; i < count; i++)
        {
            var slot = new Slot();
            slot.root = new GameObject(i == 0 ? "SlotOrbStaff" : $"Slot{(Element)(i - 1)}", typeof(RectTransform)).GetComponent<RectTransform>();
            slot.root.SetParent(bar, false);
            slot.root.anchorMin = slot.root.anchorMax = new Vector2(0f, 0f);
            slot.root.pivot = new Vector2(0.5f, 0f);
            slot.root.sizeDelta = new Vector2(size, size);
            slot.root.anchoredPosition = new Vector2(size * 0.5f + i * (size + gap), 0f);

            slot.glow = AddImage(slot.root, "Glow", glowSprite, new Vector2(size + 10f, size + 10f), Vector2.zero);
            slot.frame = AddImage(slot.root, "Frame", frameSprite, new Vector2(size, size), Vector2.zero);

            var icon = SlotIcon(i);
            slot.icon = AddImage(slot.root, "Wand", icon, IconSize(icon, size), new Vector2(0f, 2f));
            slot.icon.preserveAspect = true;
            slot.icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -35f);

            // A thin meter along the bottom of the slot (the orb staff never runs dry, so it has none).
            slot.meterBack = AddImage(slot.root, "MeterBack", white, new Vector2(size - 16f, 5f), new Vector2(0f, -size * 0.5f + 8f));
            slot.meterBack.color = new Color(0.05f, 0.03f, 0.07f, 0.95f);
            slot.meterFill = AddImage(slot.meterBack.rectTransform, "Meter", white, new Vector2(size - 18f, 3f), Vector2.zero);
            slot.meterFill.type = Image.Type.Filled;
            slot.meterFill.fillMethod = Image.FillMethod.Horizontal;
            slot.meterBack.gameObject.SetActive(i > 0);

            slot.crack = AddImage(slot.root, "Crack", crackSprite, new Vector2(size, size), Vector2.zero);

            slot.key = AddText(slot.root, (i + 1).ToString(), 15f, new Vector2(-size * 0.5f + 9f, size * 0.5f - 10f), new Vector2(18f, 18f));
            slot.key.alignment = TextAlignmentOptions.Center;
            slot.key.gameObject.SetActive(belt.UsesNumberKeys);
            slots[i] = slot;
        }

        var targetItemsContainer = itemsContainer != null ? itemsContainer : bar;
        var pouchTop = BuildPouch(bar, frameSprite, size + 16f);

        label = AddText(bar, "", 20f, Vector2.zero, new Vector2(420f, 28f));
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = corner;
        label.rectTransform.pivot = corner;
        label.rectTransform.anchoredPosition = new Vector2(2f, pouchTop + 4f);
        label.alignment = TextAlignmentOptions.Left;

        // In co-op, tag whose block this is.
        if (GameModeManager.IsMultiplayer)
        {
            var tag = AddText(bar, $"P{belt.PlayerNumber}", 20f, Vector2.zero, new Vector2(0f, 0f));
            // var tag = AddText(bar, $" ", 16f, Vector2.zero, new Vector2(40f, 20f));
            tag.rectTransform.anchorMin = tag.rectTransform.anchorMax = new Vector2(1f, 0f);
            tag.rectTransform.pivot = new Vector2(1f, 0f);
            tag.rectTransform.anchoredPosition = new Vector2(0f, 75f);
            tag.alignment = TextAlignmentOptions.Right;
            tag.color = new Color(0.78f, 0.74f, 0.84f);
        }
    }

    // A row of the eight crafting materials above the belt, each pair centered over the staff it
    // crafts; returns the height of the row's top edge.
    float BuildPouch(RectTransform bar, Sprite frameSprite, float bottom)
    {
        var primaryTarget = itemsContainer != null ? itemsContainer : bar;
        var secondaryTarget = secondaryItemsContainer;
        var beltSlot = SlotPx * Scale;
        var pitch = beltSlot + BeltGap;

        var primaryPouch = CreatePouchRoot("PouchPrimary", primaryTarget, itemsContainer != null, bottom, pitch);
        BuildMaterialButtons(primaryPouch, frameSprite, beltSlot, pitch, true, "Primary");

        if (secondaryTarget != null)
        {
            var secondaryPouch = CreatePouchRoot("PouchSecondary", secondaryTarget, true, bottom, pitch);
            BuildMaterialButtons(secondaryPouch, frameSprite, beltSlot, pitch, false, "Secondary");
        }

        return bottom + PouchSlot;
    }

    void BuildMaterialButtons(
        RectTransform parentPouch,
        Sprite frameSprite,
        float beltSlot,
        float pitch,
        bool useBeltAlignment,
        string suffix)
    {
        var materials = ElementalItems.Materials;

        for (var i = 0; i < materials.Length; i++)
        {
            var m = materials[i];
            var cleanName = m.name.Replace(" ", "");
            var root = new GameObject($"Pouch{cleanName}_{suffix}", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parentPouch, false);
            root.anchorMin = root.anchorMax = root.pivot = Vector2.zero;
            root.sizeDelta = new Vector2(PouchSlot, PouchSlot);

            if (useBeltAlignment)
            {
                var staffCenter = ((int)m.element + 1) * pitch + beltSlot * 0.5f;
                var pairLeft = staffCenter - PouchSlot - PouchGap * 0.5f;
                var second = i > 0 && materials[i - 1].element == m.element;
                root.anchoredPosition = new Vector2(pairLeft + (second ? PouchSlot + PouchGap : 0f), 0f);
            }
            else
            {
                root.anchoredPosition = new Vector2(i * (PouchSlot + PouchGap), 0f);
            }

            var frame = root.gameObject.AddComponent<Image>();
            frame.sprite = frameSprite;
            frame.color = Color.Lerp(new Color(0.7f, 0.66f, 0.75f), Elements.Glow(m.element), 0.35f);
            frame.raycastTarget = true;

            var button = root.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.ColorTint;
            button.targetGraphic = frame;
            var colors = button.colors;
            colors.highlightedColor = new Color(1.25f, 1.25f, 1.25f);
            colors.disabledColor = new Color(0.65f, 0.62f, 0.68f);
            button.colors = colors;

            var sprite = MaterialSprite(m.id);
            var icon = AddImage(root, "Icon", sprite, Vector2.one * (PouchSlot - 6f), new Vector2(PouchSlot * 0.5f, PouchSlot * 0.5f + 1f));
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = Vector2.zero;
            icon.preserveAspect = true;

            var countText = AddText(root, "", 10f, Vector2.zero, new Vector2(PouchSlot, 12f));
            countText.rectTransform.anchorMin = countText.rectTransform.anchorMax = countText.rectTransform.pivot = new Vector2(1f, 0f);
            countText.rectTransform.anchoredPosition = new Vector2(-1f, -1f);
            countText.alignment = TextAlignmentOptions.BottomRight;
            countText.outlineWidth = 0.25f;
            countText.outlineColor = new Color32(10, 6, 12, 255);

            var slot = root.gameObject.AddComponent<InventorySlot>();
            slot.playerID = belt.PlayerNumber;
            slot.itemID = m.id;
            slot.icon = icon;
            slot.countText = countText;
            slot.button = button;
            slot.Refresh(HUDManager.Instance != null ? HUDManager.Instance.GetItemCount(slot.playerID, m.id) : 0);
        }
    }

    RectTransform CreatePouchRoot(string name, RectTransform target, bool hasCustomContainer, float bottom, float pitch)
    {
        var pouch = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        pouch.SetParent(target, false);
        pouch.anchorMin = pouch.anchorMax = pouch.pivot = Vector2.zero;
        pouch.anchoredPosition = hasCustomContainer ? Vector2.zero : new Vector2(0f, bottom);
        pouch.sizeDelta = new Vector2(WandBelt.SlotCount * pitch, PouchSlot);
        return pouch;
    }
    // The materials' art comes from the drop prefabs the ItemDropManager holds.
    static Sprite MaterialSprite(string id)
    {
        var drops = ItemDropManager.Instance != null ? ItemDropManager.Instance.materialWorldPrefabs : null;
        if (drops == null) return null;
        foreach (var prefab in drops)
        {
            if (prefab == null) continue;
            var item = prefab.GetComponent<WorldItem>();
            if (item == null || ElementalItems.Normalize(item.itemID) != id) continue;
            var sr = prefab.GetComponentInChildren<SpriteRenderer>();
            return sr != null ? sr.sprite : null;
        }
        return null;
    }

    void OnHovered(InventorySlot slot)
    {
        if (slot == null || slot.playerID != belt.PlayerNumber)
        {
            hoverText = null;
            return;
        }
        if (!ElementalItems.TryGetMaterial(slot.itemID, out var m)) return;
        hoverText = slot.Count > 0 ? $"{m.name}  (click to drop)" : m.name;
        hoverColor = Elements.Glow(m.element);
    }

    Sprite SlotIcon(int slot)
    {
        if (slot > 0) return belt.Icon((Element)(slot - 1));
        return SpriteSwitcher.Instance != null ? SpriteSwitcher.Instance.CurrentHeldWeapon : null;
    }

    static Vector2 IconSize(Sprite icon, float slotSize)
    {
        if (icon == null) return Vector2.one * slotSize * 0.7f;
        // Scale the art to fit the slot whatever its resolution.
        var s = icon.rect.size;
        var k = slotSize * 1.05f / Mathf.Max(s.x, s.y);
        return s * k;
    }

    static string SlotName(int slot)
    {
        if (slot > 0) return ElementalItems.StaffName((Element)(slot - 1));
        return SpriteSwitcher.Instance != null && SpriteSwitcher.Instance.IsToggledOn ? "Skull Wand" : "Orb Staff";
    }

    static Color SlotGlow(int slot) => slot == 0 ? StaffGlow : Elements.Glow((Element)(slot - 1));

    void OnSwitched(int slot)
    {
        labelTimer = 1.6f;
        labelSlot = slot;
        if (label != null) label.text = SlotName(slot);
    }

    void Update()
    {
        if (belt == null)
        {
            Destroy(gameObject);
            return;
        }
        var time = Time.unscaledTime;
        var current = belt.CurrentSlot;
        for (var i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            var owned = belt.HasSlot(i);
            var selected = current == i;
            var element = (Element)Mathf.Max(0, i - 1);
            var burnt = i > 0 && belt.IsBurntOut(element);
            var glowColor = SlotGlow(i);

            var lift = selected ? 8f : 0f;
            var pos = slot.root.anchoredPosition;
            pos.y = Mathf.Lerp(pos.y, lift, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
            slot.root.anchoredPosition = pos;

            // The orb staff's art changes when the skull wand is toggled on.
            if (i == 0)
            {
                var staff = SlotIcon(0);
                if (staff != null && slot.icon.sprite != staff) slot.icon.sprite = staff;
            }

            slot.glow.enabled = selected;
            slot.glow.color = glowColor.WithAlpha(0.55f + 0.2f * Mathf.Sin(time * 4f));
            slot.frame.color = selected ? Color.Lerp(Color.white, glowColor, 0.25f)
                : owned ? new Color(0.7f, 0.66f, 0.75f) : new Color(0.42f, 0.39f, 0.46f);
            // A controller crosshair resting on the slot lights its rim.
            if (crosshairSlot == i && !selected) slot.frame.color = Color.Lerp(slot.frame.color, Color.white, 0.45f);
            // Not crafted yet: a faint shadow of the staff to come.
            slot.icon.color = !owned ? new Color(0.3f, 0.27f, 0.34f, 0.55f)
                : burnt ? new Color(0.35f, 0.3f, 0.32f)
                : selected ? Color.white : new Color(0.75f, 0.72f, 0.8f);

            if (i > 0)
            {
                slot.meterBack.gameObject.SetActive(owned);
                slot.meterFill.fillAmount = belt.Charge(element);
                slot.meterFill.color = burnt
                    ? Color.Lerp(new Color(0.55f, 0.08f, 0.08f), new Color(1f, 0.3f, 0.2f), 0.5f + 0.5f * Mathf.Sin(time * 9f))
                    : glowColor;
            }
            slot.crack.enabled = burnt && owned;
            slot.key.color = selected ? glowColor : owned ? new Color(0.6f, 0.56f, 0.64f) : new Color(0.32f, 0.3f, 0.35f);
        }

        labelTimer -= Time.unscaledDeltaTime;
        if (label != null)
        {
            if (hoverText != null)
            {
                label.text = hoverText;
                label.color = hoverColor;
            }
            else if (CrosshairLabel(out var crossText, out var crossColor))
            {
                label.text = crossText;
                label.color = crossColor;
            }
            else
            {
                if (labelTimer > 0f) label.text = SlotName(labelSlot);
                label.color = SlotGlow(labelSlot).WithAlpha(Mathf.Clamp01(labelTimer / 0.5f));
            }
        }
    }

    Image AddImage(RectTransform parent, string name, Sprite sprite, Vector2 size, Vector2 position)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
        var image = rt.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    TextMeshProUGUI AddText(RectTransform parent, string text, float fontSize, Vector2 position, Vector2 size)
    {
        var rt = new GameObject("Text", typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (belt.hudFont != null) tmp.font = belt.hudFont;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        return tmp;
    }

    // ------------------------------------------------------------------ pixel art drawn in code

    static Sprite MakeSprite(Texture2D tex) =>
        Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 16f, 0, SpriteMeshType.FullRect);

    static Texture2D Solid(int w, int h, Color c)
    {
        var tex = NewTexture(w, h);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++) tex.SetPixel(x, y, c);
        tex.Apply();
        return tex;
    }

    static Texture2D NewTexture(int w, int h)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var clear = new Color(0f, 0f, 0f, 0f);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++) tex.SetPixel(x, y, clear);
        return tex;
    }

    // A carved stone slot: dark recess, bevelled rim, iron studs at the corners. The glow version
    // is a soft square halo drawn behind the selected slot.
    static Texture2D DrawFrame(bool glow)
    {
        const int n = SlotPx;
        var tex = NewTexture(n, n);
        if (glow)
        {
            for (var y = 0; y < n; y++)
            {
                for (var x = 0; x < n; x++)
                {
                    var d = Mathf.Max(Mathf.Abs(x - (n - 1) * 0.5f), Mathf.Abs(y - (n - 1) * 0.5f)) / (n * 0.5f);
                    var a = d > 0.98f ? 0f : d > 0.85f ? 0.35f : d > 0.7f ? 0.7f : 0f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        var outline = Elements.Rgb(13, 9, 17);
        var rimLight = Elements.Rgb(92, 80, 104);
        var rimMid = Elements.Rgb(62, 52, 74);
        var rimDark = Elements.Rgb(36, 28, 44);
        var recess = Elements.Rgb(20, 15, 26, 0.92f);
        var recessEdge = Elements.Rgb(12, 9, 16, 0.95f);
        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                Color c;
                var edge = x == 0 || y == 0 || x == n - 1 || y == n - 1;
                var rim = x <= 2 || y <= 2 || x >= n - 3 || y >= n - 3;
                if (edge) c = outline;
                else if (rim)
                {
                    // Lit from the top-left.
                    var lit = (y >= n - 3 || x <= 2) && !(y <= 2 || x >= n - 3);
                    c = lit ? rimLight : (y <= 2 || x >= n - 3) ? rimDark : rimMid;
                    if ((x * 7 + y * 13) % 11 == 0) c = rimMid;
                }
                else c = x == 3 || y == n - 4 ? recessEdge : recess;
                tex.SetPixel(x, y, c);
            }
        }
        var stud = Elements.Rgb(132, 120, 140);
        foreach (var (x, y) in new[] { (1, 1), (n - 2, 1), (1, n - 2), (n - 2, n - 2) }) tex.SetPixel(x, y, stud);
        tex.Apply();
        return tex;
    }

    static Texture2D DrawCrack()
    {
        const int n = SlotPx;
        var tex = NewTexture(n, n);
        var dark = Elements.Rgb(10, 6, 10);
        var ember = Elements.Rgb(200, 46, 24);
        int[,] path = { { 4, 18 }, { 6, 16 }, { 7, 15 }, { 8, 13 }, { 10, 12 }, { 11, 10 }, { 12, 9 }, { 13, 7 }, { 15, 6 }, { 16, 4 }, { 17, 3 } };
        for (var i = 0; i < path.GetLength(0); i++)
        {
            tex.SetPixel(path[i, 0], path[i, 1], dark);
            tex.SetPixel(path[i, 0] + 1, path[i, 1], i % 3 == 1 ? ember : dark);
        }
        int[,] fork = { { 10, 12 }, { 9, 10 }, { 8, 8 }, { 8, 7 } };
        for (var i = 0; i < fork.GetLength(0); i++) tex.SetPixel(fork[i, 0], fork[i, 1], dark);
        tex.Apply();
        return tex;
    }
}
