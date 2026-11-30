using UnityEngine;

public class ItemPickup : MonoBehaviour
{
    [Header("UI Inventory Settings")]
    public string itemID = "SkeletonItem";
    public int quantity = 1;

    private bool collected = false;

    private void OnCollisionEnter2D(Collision2D collision)
    {
        TryCollect(collision.gameObject);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryCollect(other.gameObject);
    }

    private void TryCollect(GameObject target)
    {
        if (collected) return;

        int playerID = ResolvePlayerID(target);
        if (playerID != 1 && playerID != 2) return;

        collected = true;

        HUDManager hud = HUDManager.Instance != null
            ? HUDManager.Instance
            : FindFirstObjectByType<HUDManager>();

        if (hud != null)
        {
            hud.CollectItem(playerID, itemID, quantity);
        }

        Destroy(gameObject);
    }

    private int ResolvePlayerID(GameObject target)
    {
        if (target == null) return 0;

        // 1. Check PlayerMovement on the object or its parent (handles child hitbox colliders)
        PlayerMovement movement = target.GetComponentInParent<PlayerMovement>();
        if (movement != null)
        {
            return movement.isPlayerTwo ? 2 : 1;
        }

        // 2. Fallback to tag checks
        if (target.CompareTag("Player1") || target.CompareTag("Player")) return 1;
        if (target.CompareTag("Player2")) return 2;

        return 0;
    }
}