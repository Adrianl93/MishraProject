using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Botón de poción de vida (tecla 1). Sin poción: craftea una. Con poción: la usa.
/// </summary>
public class PotionHUD : MonoBehaviour
{
    private const float SlotSize = 84f;
    private static readonly Vector2 Position = new Vector2(-40f, 310f); // en columna, encima del ataque especial

    private static PotionHUD instance;

    private Player player;
    private PlayerInputController input;
    private Canvas canvas;
    private Image icon;
    private TextMeshProUGUI countText;
    private TextMeshProUGUI actionText;
    private ItemData potion;
    private int potionCount;
    private float nextRefresh;
    private float busyUntil;

    public static void Attach(Player owner)
    {
        Detach();
        var go = new GameObject("PotionHUD");
        instance = go.AddComponent<PotionHUD>();
        instance.player = owner;
        instance.input = owner.GetComponent<PlayerInputController>();
        instance.Build();
        owner.OnConsumeResult += instance.HandleConsume;
        owner.OnCraftResult += instance.HandleCraft;
    }

    public static void Detach()
    {
        if (instance != null) Destroy(instance.gameObject);
        instance = null;
    }

    private void OnDestroy()
    {
        if (player == null) return;
        player.OnConsumeResult -= HandleConsume;
        player.OnCraftResult -= HandleCraft;
    }

    private void Update()
    {
        if (player == null) return;

        canvas.enabled = !InventoryUI.IsOpen;

        if (Time.unscaledTime >= nextRefresh)
            Refresh();

        if (Keyboard.current != null && Keyboard.current.digit1Key.wasPressedThisFrame)
            Press();
    }

    private void Press()
    {
        // La tecla 1 también elige mejoras de habilidad: ahí no hacemos nada.
        if (InventoryUI.IsOpen || SkillUpgradeOfferUI.IsOpen || player.IsDead()) return;
        if (input != null && input.IsInputBlocked) return;
        if (Time.unscaledTime < busyUntil) return;

        Refresh();
        busyUntil = Time.unscaledTime + 0.5f; // evita doble craft o doble consumo

        if (potionCount > 0)
        {
            player.RequestUseItem(ItemDatabase.Instance.GetId(potion));
            return;
        }

        CraftingRecipeData recipe = FindRecipe();
        if (recipe == null)
        {
            InventoryContextMenu.Toast("No hay receta de poción de vida.", false);
            return;
        }

        var inventory = player.GetInventory();
        var missing = recipe.Ingredients
            .Where(i => i.item != null && !inventory.HasItem(i.item, i.quantity))
            .Select(i => $"{i.item.ItemName} {inventory.GetQuantity(i.item)}/{i.quantity}")
            .ToList();

        if (missing.Count > 0)
        {
            InventoryContextMenu.Toast("Te falta: " + string.Join(", ", missing), false);
            return;
        }

        player.RequestCraft(CraftingRecipeDatabase.Instance.GetId(recipe));
    }

    private static bool IsHealthPotion(ItemData item)
        => item != null && item.IsUsableConsumable && item.HealthRestore > 0f;

    private static CraftingRecipeData FindRecipe()
        => CraftingRecipeDatabase.Instance == null
            ? null
            : CraftingRecipeDatabase.Instance.GetAll().FirstOrDefault(r => r != null && IsHealthPotion(r.Output));

    private void Refresh()
    {
        nextRefresh = Time.unscaledTime + 0.2f;

        potion = null;
        potionCount = 0;
        foreach (var (item, quantity) in player.GetInventory().GetAll())
        {
            if (!IsHealthPotion(item) || (potion != null && item != potion)) continue;
            potion = item;
            potionCount += quantity;
        }

        ItemData shown = potion != null ? potion : FindRecipe()?.Output;
        icon.sprite = shown != null ? shown.Icon : null;
        icon.enabled = icon.sprite != null;
        icon.color = potionCount > 0 ? Color.white : new Color(1f, 1f, 1f, 0.35f);
        countText.text = potionCount > 0 ? potionCount.ToString() : "";
        actionText.text = potionCount > 0 ? "Usar" : "Craftear";
    }

    private void HandleConsume(ConsumeResult result)
    {
        nextRefresh = 0f;
        if (result == ConsumeResult.NothingToRestore)
            InventoryContextMenu.Toast("Ya tenés la vida al máximo.", false);
    }

    private void HandleCraft(int recipeId, CraftResult result)
    {
        nextRefresh = 0f;
        if (InventoryUI.IsOpen) return;
        InventoryContextMenu.Toast(
            result == CraftResult.Success ? "Poción crafteada." : "No se pudo craftear la poción.",
            result == CraftResult.Success);
    }

    private void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f; // igual que el HUD del ataque especial, para que no se encimen
        gameObject.AddComponent<GraphicRaycaster>();

        var slot = new GameObject("Slot", typeof(RectTransform), typeof(Image), typeof(Button));
        slot.transform.SetParent(transform, false);
        var rect = (RectTransform)slot.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = Position;
        rect.sizeDelta = new Vector2(SlotSize, SlotSize);
        slot.GetComponent<Image>().color = new Color(0.08f, 0.07f, 0.06f, 0.9f);
        slot.GetComponent<Button>().onClick.AddListener(Press);

        var iconObject = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        iconObject.transform.SetParent(slot.transform, false);
        icon = iconObject.GetComponent<Image>();
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        ((RectTransform)iconObject.transform).sizeDelta = new Vector2(SlotSize - 16f, SlotSize - 16f);

        NewText(slot.transform, new Vector2(0f, 1f), new Vector2(16f, -16f), 24f).text = "[1]";
        countText = NewText(slot.transform, new Vector2(1f, 0f), new Vector2(-18f, 16f), 26f);
        actionText = NewText(slot.transform, new Vector2(0.5f, 0f), new Vector2(0f, -18f), 22f);
    }

    private static TextMeshProUGUI NewText(Transform parent, Vector2 anchor, Vector2 position, float size)
    {
        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var text = go.AddComponent<TextMeshProUGUI>();
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.rectTransform.anchorMin = text.rectTransform.anchorMax = anchor;
        text.rectTransform.anchoredPosition = position;
        text.rectTransform.sizeDelta = new Vector2(140f, 30f);
        return text;
    }
}
