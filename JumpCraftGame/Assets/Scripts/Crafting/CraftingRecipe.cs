using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NewCraftingRecipe", menuName = "Crafting/Recipe")]
public class CraftingRecipe : ScriptableObject
{
    [Header("Ingredient 1")]
    public string ingredient1ID;
    public int requiredAmount1 = 1;

    [Header("Ingredient 2 (Can Leave Blank)")]
    public string ingredient2ID;
    public int requiredAmount2 = 0;

    [Header("Ingredient 3 (Can Leave Blank)")]
    public string ingredient3ID;
    public int requiredAmount3 = 0;

    [Header("Result")]
    public GameObject resultPrefab; // e.g., SkullWand or SuperSkullStaff

    private struct IngredientRequirement
    {
        public string id;
        public int amount;
    }

    // Validates if a collection of colliding world items matches this recipe requirements
    public bool Matches(List<WorldItem> droppedItems)
    {
        if (droppedItems == null || droppedItems.Count == 0) return false;

        // Ingredient 1 is always required
        string req1 = NormalizeID(ingredient1ID);
        if (string.IsNullOrEmpty(req1) || requiredAmount1 <= 0) return false;

        // Count up how many of each clean ID we have in the collision zone
        Dictionary<string, int> availableCounts = new Dictionary<string, int>();
        int totalValidItems = 0;

        foreach (var item in droppedItems)
        {
            if (item == null) continue;
            string id = NormalizeID(item.itemID);
            if (string.IsNullOrEmpty(id)) continue;

            if (availableCounts.ContainsKey(id))
                availableCounts[id]++;
            else
                availableCounts[id] = 1;

            totalValidItems++;
        }

        // Build list of active ingredient requirements (skipping blank slots 2 and 3)
        List<IngredientRequirement> requirements = new List<IngredientRequirement>
        {
            new IngredientRequirement { id = req1, amount = requiredAmount1 }
        };

        AddOptionalRequirement(requirements, ingredient2ID, requiredAmount2);
        AddOptionalRequirement(requirements, ingredient3ID, requiredAmount3);

        // Verify each active ingredient meets its required amount
        int totalRequiredItems = 0;
        foreach (var req in requirements)
        {
            if (!availableCounts.ContainsKey(req.id) || availableCounts[req.id] < req.amount)
            {
                return false;
            }
            totalRequiredItems += req.amount;
        }

        // Reject extra/unwanted items beyond the exact required counts
        if (totalValidItems != totalRequiredItems)
        {
            return false;
        }

        return true;
    }

    private void AddOptionalRequirement(List<IngredientRequirement> list, string rawID, int amount)
    {
        string cleanID = NormalizeID(rawID);
        if (string.IsNullOrEmpty(cleanID) || amount <= 0) return;

        // Merge amounts if the same ID is entered in more than one slot
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].id == cleanID)
            {
                list[i] = new IngredientRequirement
                {
                    id = cleanID,
                    amount = list[i].amount + amount
                };
                return;
            }
        }

        list.Add(new IngredientRequirement { id = cleanID, amount = amount });
    }

    private string NormalizeID(string rawID)
    {
        return string.IsNullOrWhiteSpace(rawID) ? "" : rawID.Trim().ToLower();
    }
}