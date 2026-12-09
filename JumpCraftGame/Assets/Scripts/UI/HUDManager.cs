using UnityEngine;
using TMPro;
using System.Collections.Generic;

public class HUDManager : MonoBehaviour
{
    public static HUDManager Instance;

    [Header("Player 1 UI (Slots 1 & 3)")]
    public GameObject[] player1BoneIcons;
    public GameObject[] player1SkullIcons;
    public GameObject[] player1KeyIcons; // Player 1 Key icons
    public TextMeshProUGUI player1BoneCountText;
    public TextMeshProUGUI player1SkullCountText;
    public TextMeshProUGUI player1KeyCountText;

    [Header("Player 2 UI (Slot 2)")]
    public GameObject[] player2BoneIcons;
    public GameObject[] player2SkullIcons;
    public GameObject[] player2KeyIcons; // Player 2 Key icons
    public TextMeshProUGUI player2BoneCountText;
    public TextMeshProUGUI player2SkullCountText;
    public TextMeshProUGUI player2KeyCountText;

    public bool recipeUnlocked = false;
    public bool hasKey = false;

    private Dictionary<int, Dictionary<string, int>> playerInventories = new Dictionary<int, Dictionary<string, int>>();

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        UpdateUI();
    }

    private string NormalizeID(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        string cleanID = id.Trim().ToLower();

        if (cleanID == "skeletonitem" || cleanID == "skeletonitembone") return "bone";
        if (cleanID == "raregem" || cleanID == "skeletonitemskull") return "skull";
        if (cleanID == "key" || cleanID == "skull_key" || cleanID == "skullkey") return "skullkey";

        // Crafting materials and elemental staffs: "Ember Core" -> "embercore".
        string elementalID = ElementalItems.Normalize(cleanID);
        if (ElementalItems.IsMaterial(elementalID) || ElementalItems.TryGetStaff(elementalID, out _)) return elementalID;

        return cleanID;
    }

    public void CollectItem(int playerID, string id, int amount)
    {
        string cleanID = NormalizeID(id);
        if (string.IsNullOrEmpty(cleanID)) return;

        // A crafted elemental staff goes straight into that player's hand rather than the bag.
        if (ElementalItems.TryGetStaff(cleanID, out Element staffElement))
        {
            UnlockStaff(playerID, staffElement);
            UpdateUI();
            return;
        }

        int current = GetItemCount(playerID, cleanID);
        SetItemCountDirect(playerID, cleanID, current + amount);
        PlayPickupSound(cleanID);

        // Notifications & specific item triggers
        if ((cleanID == "bone" || ElementalItems.IsMaterial(cleanID)) && !recipeUnlocked)
        {
            if (ItemNotificationPopup.Instance != null)
                ItemNotificationPopup.Instance.TriggerPopup("Recipe Book Updated!", false);
            Sfx.PlayFlat("recipe_get");
            recipeUnlocked = true;
        }
        else if (cleanID == "skullkey")
        {
            hasKey = true;
            if (ItemNotificationPopup.Instance != null)
            {
                ItemNotificationPopup.Instance.TriggerPopup($"{GameModeManager.GetPlayerDisplayName(playerID)} Acquired Exit Key!");
            }
        }
        else if (cleanID == "skullwand" || cleanID == "item3")
        {
            if (ItemNotificationPopup.Instance != null)
                ItemNotificationPopup.Instance.TriggerPopup("Weapon Updated!");
            if (SpriteSwitcher.Instance != null && (playerID == 1 || playerID == 2))
                SpriteSwitcher.Instance.UnlockAndActivate();
        }

        UpdateUI();
    }

    public void CollectItem(string id, int amount) { CollectItem(1, id, amount); }
    public void CollectItem(string id) { CollectItem(1, id, 1); }

    // Puts a crafted elemental staff on that player's belt and into their hand.
    private void UnlockStaff(int playerID, Element element)
    {
        WandBelt belt = FindBelt(playerID);
        if (belt != null) belt.Unlock(element);
        else Sfx.PlayFlat("weapon_get");

        if (ItemNotificationPopup.Instance != null)
        {
            string staff = ElementalItems.StaffName(element);
            string notification = GameModeManager.IsMultiplayer
                ? $"{GameModeManager.GetPlayerDisplayName(playerID)} got {staff}!"
                : $"{staff} crafted!";
            ItemNotificationPopup.Instance.TriggerPopup(notification);
        }
    }

    private static WandBelt FindBelt(int playerID)
    {
        foreach (var movement in FindObjectsByType<PlayerMovement>(FindObjectsInactive.Exclude))
        {
            if ((movement.isPlayerTwo ? 2 : 1) == playerID)
                return movement.GetComponent<WandBelt>();
        }
        return null;
    }

    // Each kind of find has its own sound; the first material also turns a page of the recipe book.
    void PlayPickupSound(string cleanID)
    {
        switch (cleanID)
        {
            case "skullkey":
                Sfx.PlayFlat("key_get");
                break;
            case "skullwand":
            case "item3":
                Sfx.PlayFlat("weapon_get");
                break;
            case "skull":
                Sfx.PlayFlat("pickup_rare");
                break;
            default:
                if (ElementalItems.TryGetMaterial(cleanID, out var material))
                    Sfx.PlayFlat("pickup_material", 1f, MaterialPitch(material.element));
                else
                    Sfx.PlayFlat("pickup");
                break;
        }
    }

    // The same chime, tuned a little differently per element, so a run of pickups doesn't drone.
    static float MaterialPitch(Element e) => e switch
    {
        Element.Fire => 0.94f,
        Element.Ice => 1.08f,
        Element.Lightning => 1.16f,
        _ => 1.0f,
    };

    public int GetItemCount(int playerID, string id)
    {
        string cleanID = NormalizeID(id);
        if (string.IsNullOrEmpty(cleanID)) return 0;

        if (!playerInventories.ContainsKey(playerID))
            playerInventories[playerID] = new Dictionary<string, int>();

        return playerInventories[playerID].ContainsKey(cleanID) ? playerInventories[playerID][cleanID] : 0;
    }

    public void SetItemCountDirect(int playerID, string id, int value)
    {
        string cleanID = NormalizeID(id);
        if (string.IsNullOrEmpty(cleanID)) return;

        if (!playerInventories.ContainsKey(playerID))
            playerInventories[playerID] = new Dictionary<string, int>();

        playerInventories[playerID][cleanID] = Mathf.Max(0, value);
    }

    public void UpdateUI()
    {
        // --- Player 1 UI Update ---
        int p1Bones = GetItemCount(1, "bone");
        if (player1BoneIcons != null) foreach (var icon in player1BoneIcons) if (icon != null) icon.SetActive(p1Bones > 0);
        if (player1BoneCountText != null) { player1BoneCountText.text = "x" + p1Bones; player1BoneCountText.gameObject.SetActive(p1Bones > 0); }

        int p1Skulls = GetItemCount(1, "skull");
        if (player1SkullIcons != null) foreach (var icon in player1SkullIcons) if (icon != null) icon.SetActive(p1Skulls > 0);
        if (player1SkullCountText != null) { player1SkullCountText.text = "x" + p1Skulls; player1SkullCountText.gameObject.SetActive(p1Skulls > 0); }

        int p1Keys = GetItemCount(1, "skullkey");
        if (player1KeyIcons != null) foreach (var icon in player1KeyIcons) if (icon != null) icon.SetActive(p1Keys > 0);
        if (player1KeyCountText != null) { player1KeyCountText.text = "x" + p1Keys; player1KeyCountText.gameObject.SetActive(p1Keys > 0); }

        // --- Player 2 UI Update ---
        int p2Bones = GetItemCount(2, "bone");
        if (player2BoneIcons != null) foreach (var icon in player2BoneIcons) if (icon != null) icon.SetActive(p2Bones > 0);
        if (player2BoneCountText != null) { player2BoneCountText.text = "x" + p2Bones; player2BoneCountText.gameObject.SetActive(p2Bones > 0); }

        int p2Skulls = GetItemCount(2, "skull");
        if (player2SkullIcons != null) foreach (var icon in player2SkullIcons) if (icon != null) icon.SetActive(p2Skulls > 0);
        if (player2SkullCountText != null) { player2SkullCountText.text = "x" + p2Skulls; player2SkullCountText.gameObject.SetActive(p2Skulls > 0); }

        int p2Keys = GetItemCount(2, "skullkey");
        if (player2KeyIcons != null) foreach (var icon in player2KeyIcons) if (icon != null) icon.SetActive(p2Keys > 0);
        if (player2KeyCountText != null) { player2KeyCountText.text = "x" + p2Keys; player2KeyCountText.gameObject.SetActive(p2Keys > 0); }

        // --- Crafting material slots (both players) ---
        foreach (var slot in InventorySlot.All)
        {
            if (slot != null) slot.Refresh(GetItemCount(slot.playerID, slot.itemID));
        }
    }
}
