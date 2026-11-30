using System.Collections.Generic;
using UnityEngine;

public class WorldCraftingManager : MonoBehaviour
{
    public static WorldCraftingManager Instance;

    [Header("Master Recipe Database")]
    public List<CraftingRecipe> recipes = new List<CraftingRecipe>();

    [Header("Crafting Scan Settings")]
    [Tooltip("Radius around the dropped item to look for other matching ingredients")]
    public float checkRadius = 1.5f;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    public void TryCraft(WorldItem triggeringItem)
    {
        if (triggeringItem == null || !triggeringItem.droppedByPlayer || triggeringItem.consumed) return;

        // Only allow crafting when on a CraftingIsland
        if (!IsOnCraftingIsland(triggeringItem.transform.position))
        {
            Debug.Log("Cannot craft: item is not on a CraftingIsland.");
            return;
        }

        // Gather all world items within a radius of the triggering item
        Collider2D[] hits = Physics2D.OverlapCircleAll(triggeringItem.transform.position, checkRadius);
        List<WorldItem> nearbyItems = new List<WorldItem>();

        foreach (var hit in hits)
        {
            if (hit != null)
            {
                WorldItem wi = hit.GetComponent<WorldItem>();
                if (wi != null && wi.droppedByPlayer && !wi.consumed)
                {
                    nearbyItems.Add(wi);
                }
            }
        }

        // Check against all master recipes
        foreach (CraftingRecipe recipe in recipes)
        {
            if (recipe == null) continue;

            if (recipe.Matches(nearbyItems))
            {
                // Calculate spawn midpoint of the items used
                Vector3 spawnPosition = Vector3.zero;
                foreach (var item in nearbyItems)
                {
                    if (item != null) spawnPosition += item.transform.position;
                }
                spawnPosition /= nearbyItems.Count;

                // Spawn result
                if (recipe.resultPrefab != null)
                {
                    GameObject craftedObj = Instantiate(recipe.resultPrefab, spawnPosition, Quaternion.identity);
                    WorldItem craftedWorldItem = craftedObj.GetComponent<WorldItem>();
                    if (craftedWorldItem != null)
                    {
                        craftedWorldItem.droppedByPlayer = true;
                    }

                    Debug.Log("Crafting successful! Spawned: " + recipe.resultPrefab.name);
                    Sfx.PlayFlat("craft");
                }

                // Consume/destroy the exact number of ingredients required by the recipe
                ConsumeRecipeIngredients(recipe, nearbyItems);
                return;
            }
        }
    }

    private bool IsOnCraftingIsland(Vector2 position)
    {
        // Check if a CraftingZone component reports being on an island
        CraftingZone[] zones = FindObjectsByType<CraftingZone>(FindObjectsSortMode.None);
        foreach (var zone in zones)
        {
            if (zone != null && zone.isActiveAndEnabled && zone.IsOnCraftingIsland)
            {
                return true;
            }
        }

        // Also allow if a CraftingIsland collider sits directly under the dropped item
        Collider2D[] overlaps = Physics2D.OverlapCircleAll(position, checkRadius);
        foreach (var col in overlaps)
        {
            if (col != null && col.CompareTag("CraftingIsland"))
            {
                return true;
            }
        }

        return false;
    }

    private void ConsumeRecipeIngredients(CraftingRecipe recipe, List<WorldItem> availableItems)
    {
        string req1 = NormalizeID(recipe.ingredient1ID);
        int needed1 = recipe.requiredAmount1;

        string req2 = NormalizeID(recipe.ingredient2ID);
        int needed2 = recipe.requiredAmount2;

        string req3 = NormalizeID(recipe.ingredient3ID);
        int needed3 = recipe.requiredAmount3;

        foreach (var item in availableItems)
        {
            if (item == null || item.consumed) continue;
            string id = NormalizeID(item.itemID);

            if (!string.IsNullOrEmpty(req1) && id == req1 && needed1 > 0)
            {
                needed1--;
                item.consumed = true;
                Destroy(item.gameObject);
            }
            else if (!string.IsNullOrEmpty(req2) && id == req2 && needed2 > 0)
            {
                needed2--;
                item.consumed = true;
                Destroy(item.gameObject);
            }
            else if (!string.IsNullOrEmpty(req3) && id == req3 && needed3 > 0)
            {
                needed3--;
                item.consumed = true;
                Destroy(item.gameObject);
            }

            if (needed1 <= 0 && needed2 <= 0 && needed3 <= 0) break;
        }
    }

    private string NormalizeID(string rawID)
    {
        return string.IsNullOrWhiteSpace(rawID) ? "" : rawID.Trim().ToLower();
    }
}