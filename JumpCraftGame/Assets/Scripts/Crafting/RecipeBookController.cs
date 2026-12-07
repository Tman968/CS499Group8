using UnityEngine;
using UnityEngine.UI;

public class RecipeBookController : MonoBehaviour
{
    [Header("UI References")]
    public RectTransform menuPanel; // Drag your SlidingMenu here
    public Button toggleButton;   // Drag your MenuButton here

    [Header("Book Unlock Settings")]
    [Tooltip("Drag the specific recipe or item panel inside your book that should appear when Item 1 is picked up")]
    public GameObject recipeUnlockPanel;

    [Tooltip("The elemental staff recipes (Fire, Ice, Electric, Wind). They appear once the first crafting material is picked up.")]
    public GameObject[] elementalRecipePanels;

    [Header("Slide Settings")]
    public float slideSpeed = 10f; // How fast it slides
    private bool isOpen = false;

    private Vector2 hiddenPosition;
    private Vector2 targetPosition;
    private Vector2 shownPosition;

    void Start()
    {
        if (menuPanel == null) return;

        // Calculate positions based on panel width
        float panelWidth = menuPanel.rect.width;

        // Assuming it slides in from the right. (If from left, switch negative/positive signs)
        shownPosition = menuPanel.anchoredPosition;
        hiddenPosition = shownPosition - new Vector2(panelWidth, 0);

        // Start closed
        menuPanel.anchoredPosition = hiddenPosition;
        targetPosition = hiddenPosition;

        // Hook up button click event automatically
        if (toggleButton != null)
        {
            toggleButton.onClick.AddListener(ToggleMenu);
        }

        // Make sure the unlock panel starts hidden when the game begins
        if (recipeUnlockPanel != null)
        {
            recipeUnlockPanel.SetActive(false);
        }

        SetElementalRecipesVisible(false);
    }

    private void SetElementalRecipesVisible(bool visible)
    {
        if (elementalRecipePanels == null) return;
        foreach (var panel in elementalRecipePanels)
        {
            if (panel != null && panel.activeSelf != visible) panel.SetActive(visible);
        }
    }

    void Update()
    {
        // Smoothly slide the panel towards the target position every frame
        if (menuPanel.anchoredPosition != targetPosition)
        {
            menuPanel.anchoredPosition = Vector2.Lerp(
                menuPanel.anchoredPosition,
                targetPosition,
                slideSpeed * Time.unscaledDeltaTime
            );
        }

        // Continuously check if Item 1 has been collected to reveal the book panel
        CheckForUnlock();
    }

    public void ToggleMenu()
    {
        isOpen = !isOpen;
        targetPosition = isOpen ? shownPosition : hiddenPosition;
        Sfx.PlayFlat(isOpen ? "ui_open" : "ui_close");
    }

    private void CheckForUnlock()
    {
        if (recipeUnlockPanel != null && HUDManager.Instance != null)
        {
            // Check if Player 1 has at least 1 bone in their inventory, and the panel isn't active yet
            bool player1HasBone = HUDManager.Instance.GetItemCount(1, "bone") > 0;

            if (player1HasBone && !recipeUnlockPanel.activeSelf)
            {
                recipeUnlockPanel.SetActive(true);
                Debug.Log("Player 1 collected a bone! Unlocking recipe panel inside the book.");
            }
        }

        // The first crafting material either player picks up writes the staff recipes into the book.
        if (HUDManager.Instance != null && HUDManager.Instance.recipeUnlocked)
        {
            SetElementalRecipesVisible(true);
        }
    }
}