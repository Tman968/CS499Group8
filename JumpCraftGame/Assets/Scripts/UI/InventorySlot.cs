using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// One player's slot for one kind of item in the HUD inventory (the elemental crafting materials).
/// It shows the item and how many the player carries, greyed out at zero; clicking it drops one
/// in front of that player (ItemDropManager), where it can be crafted with on a crafting island.
/// A controller player does the same by pulling the trigger with their crosshair on it (see At).
/// HUDManager.UpdateUI refreshes every slot whenever an inventory changes.
/// </summary>
public class InventorySlot : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public static readonly List<InventorySlot> All = new();

    /// <summary>Raised when the pointer moves onto a slot (the slot) or off it (null), so the HUD can name the item.</summary>
    public static event Action<InventorySlot> Hovered;

    public int Count { get; private set; }

    [Tooltip("1 for Player 1, 2 for Player 2.")]
    public int playerID = 1;
    [Tooltip("The item this slot holds, e.g. embercore (see ElementalItems).")]
    public string itemID;
    public Image icon;
    public TextMeshProUGUI countText;
    public Button button;

    void Awake()
    {
        if (button == null) button = GetComponent<Button>();
        if (button != null) button.onClick.AddListener(Drop);
    }

    void OnEnable()
    {
        All.Add(this);
        if (HUDManager.Instance != null) Refresh(HUDManager.Instance.GetItemCount(playerID, itemID));
    }

    void OnDisable() => All.Remove(this);

    public void Drop()
    {
        if (ItemDropManager.Instance != null) ItemDropManager.Instance.DropItem(playerID, itemID);
    }

    /// <summary>
    /// The player's slot under a screen point (a controller crosshair), or null. Only slots that
    /// are on screen count, so a pouch slid away in a closed panel can't be picked.
    /// </summary>
    public static InventorySlot At(int playerID, Vector2 screenPoint)
    {
        foreach (var slot in All)
        {
            if (slot.playerID != playerID) continue;
            var rect = slot.transform as RectTransform;
            if (rect == null) continue;
            var canvas = slot.GetComponentInParent<Canvas>();
            if (canvas == null || !canvas.enabled) continue;
            canvas = canvas.rootCanvas;
            var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (RectTransformUtility.RectangleContainsScreenPoint(rect, screenPoint, cam)) return slot;
        }
        return null;
    }

    public void OnPointerEnter(PointerEventData eventData) => Hovered?.Invoke(this);

    public void OnPointerExit(PointerEventData eventData) => Hovered?.Invoke(null);

    public void Refresh(int count)
    {
        Count = count;
        var has = count > 0;
        if (icon != null) icon.color = has ? Color.white : new Color(0.25f, 0.22f, 0.28f, 0.55f);
        if (countText != null)
        {
            countText.text = "x" + count;
            countText.gameObject.SetActive(has);
        }
        if (button != null) button.interactable = has;
    }
}
