using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Ventana de la tienda (Comprar / Vender / Vendidos). Se arma por código.</summary>
public class ShopUI : MonoBehaviour
{
    private enum Tab { Buy, Sell, Used }

    private static ShopUI instance;
    public static bool IsOpen => instance != null && instance.window.activeSelf;

    private static readonly Color PanelColor = new Color(0.08f, 0.07f, 0.06f, 0.97f);
    private static readonly Color CellColor = new Color(0.16f, 0.14f, 0.11f, 1f);
    private static readonly Color ButtonColor = new Color(0.30f, 0.23f, 0.12f, 1f);
    private static readonly Color SelectedColor = new Color(0.55f, 0.42f, 0.18f, 1f);

    private Player player;
    private MerchantNPC merchant;
    private InventoryController inventory;
    private GoldController gold;

    private GameObject window;
    private TextMeshProUGUI title, goldText, timerText, detailName, detailBody, warningText;
    private GameObject warning;
    private float warningUntil;
    private Image detailIcon;
    private Button actionButton, allButton;
    private Transform grid;
    private readonly Image[] tabImages = new Image[3];

    private Tab tab;
    private int selectedId = -1;
    private int selectedQuantity;
    private bool dirty;

    /// <summary>Lo llama el comerciante cada frame en el cliente local.</summary>
    public static void UpdateInteraction(MerchantNPC npc, Player local, Key key, bool inRange)
    {
        if (instance == null)
        {
            if (!inRange)
            {
                InteractionPromptUI.Hide(npc);
                return;
            }
            var go = new GameObject("ShopUI");
            instance = go.AddComponent<ShopUI>();
            instance.Build();
        }

        var input = local.GetComponent<PlayerInputController>();
        bool canOpen = inRange && !IsOpen && !local.IsDead() && (input == null || !input.IsInputBlocked);

        // Mismo aviso y estilo que el de Bartó.
        if (canOpen) InteractionPromptUI.Show(npc, $"[{key}] Hablar con {npc.NpcName}");
        else InteractionPromptUI.Hide(npc);

        if (canOpen && Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame)
            instance.Open(npc, local);
        else if (IsOpen && instance.merchant == npc && (!inRange || local.IsDead()))
            instance.Close();
    }

    private void Open(MerchantNPC npc, Player local)
    {
        merchant = npc;
        player = local;
        inventory = player.GetInventory();
        gold = player.GetComponent<GoldController>();

        inventory.OnChanged += MarkDirty;
        gold.OnGoldChanged += HandleGold;
        ShopClientState.Changed += MarkDirty;

        window.SetActive(true);
        title.text = npc.NpcName;
        InteractionPromptUI.Hide(npc);
        SetTab(Tab.Buy);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        player.GetComponent<PlayerCameraBinder>()?.SetLookEnabled(false);
        player.SetInputBlocked(true);
        AudioManager.PlayUI(UISound.PanelOpen);

        player.RequestShopState();
    }

    private void Close()
    {
        if (!IsOpen) return;
        window.SetActive(false);
        warning.SetActive(false);
        Unsubscribe();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        if (player != null)
        {
            player.GetComponent<PlayerCameraBinder>()?.SetLookEnabled(true);
            player.SetInputBlocked(false);
        }
        AudioManager.PlayUI(UISound.PanelClose);
    }

    private void Unsubscribe()
    {
        ShopClientState.Changed -= MarkDirty;
        if (inventory != null) inventory.OnChanged -= MarkDirty;
        if (gold != null) gold.OnGoldChanged -= HandleGold;
    }

    private void OnDestroy() => Unsubscribe();

    private void MarkDirty() => dirty = true;
    private void HandleGold(int _, int __) => dirty = true;

    // En LateUpdate para que el mismo Esc no llegue también al control del jugador.
    private void LateUpdate()
    {
        if (!IsOpen) return;

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Close();
            return;
        }

        if (warning.activeSelf && Time.unscaledTime >= warningUntil)
            warning.SetActive(false);

        int seconds = Mathf.Max(0, Mathf.CeilToInt(ShopClientState.RotatesAt - Time.unscaledTime));
        timerText.text = $"Nueva mercadería en {seconds / 60}:{seconds % 60:00}";

        if (dirty)
        {
            dirty = false;
            Refresh();
        }
    }

    private void SetTab(Tab value)
    {
        tab = value;
        selectedId = -1;
        warning.SetActive(false);
        for (int i = 0; i < tabImages.Length; i++)
            tabImages[i].color = i == (int)tab ? SelectedColor : ButtonColor;
        Refresh();
    }

    private IEnumerable<(int id, int quantity)> Entries()
    {
        if (tab == Tab.Buy) return ShopClientState.Stock;
        if (tab == Tab.Used) return ShopClientState.Used;

        // Vender: el inventario sin lo equipado.
        var equipment = player.GetEquipment();
        var equipped = System.Enum.GetValues(typeof(EquipmentSlot)).Cast<EquipmentSlot>()
            .Select(s => equipment.GetEquipped(s) as ItemData).Where(i => i != null).ToList();

        return inventory.GetAll()
            .GroupBy(s => s.item)
            .Select(g => (ItemDatabase.Instance.GetId(g.Key),
                          g.Sum(s => s.quantity) - equipped.Count(e => e == g.Key)))
            .Where(e => e.Item2 > 0);
    }

    private int PriceOf(ItemData item)
        => tab == Tab.Buy ? ShopPricing.BuyPrice(item)
         : tab == Tab.Used ? ShopPricing.UsedPrice(item)
         : ShopPricing.SellPrice(item);

    private void Refresh()
    {
        goldText.text = $"Oro: {gold.Gold}";

        for (int i = grid.childCount - 1; i >= 0; i--)
            Destroy(grid.GetChild(i).gameObject);

        bool stillThere = false;
        foreach (var (id, quantity) in Entries().ToList())
        {
            ItemData item = ItemDatabase.Instance.Get(id);
            if (item == null) continue;

            var cell = NewButton(grid, "", () => Select(id, quantity));
            cell.GetComponent<Image>().color = CellColor;

            var icon = NewImage(cell.transform, Color.white, 0.5f, 0.62f, 80f, 80f);
            icon.sprite = item.Icon;
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            NewText(cell.transform, $"{PriceOf(item)} oro", 20f, 0.5f, 0.15f, 130f, 30f)
                .color = RarityFrame.ColorOf(item.Rarity);
            if (quantity > 1)
                NewText(cell.transform, $"x{quantity}", 20f, 0.78f, 0.86f, 60f, 30f);

            if (id == selectedId)
            {
                stillThere = true;
                Select(id, quantity);
            }
        }

        if (!stillThere) ClearDetail();
    }

    private void Select(int id, int quantity)
    {
        selectedId = id;
        selectedQuantity = quantity;
        ItemData item = ItemDatabase.Instance.Get(id);
        int price = PriceOf(item);

        detailIcon.enabled = item.Icon != null;
        detailIcon.sprite = item.Icon;
        detailName.text = item.ItemName;
        detailName.color = RarityFrame.ColorOf(item.Rarity);
        detailBody.text = $"{InventoryUI.BuildItemStats(item)}\n\n{item.Description}\n\nPrecio: {price} oro";

        bool selling = tab == Tab.Sell;
        actionButton.gameObject.SetActive(true);
        actionButton.interactable = true; // sin oro se muestra el aviso
        actionButton.GetComponentInChildren<TextMeshProUGUI>().text = selling ? "Vender 1" : "Comprar";

        allButton.gameObject.SetActive(selling && quantity > 1);
        allButton.GetComponentInChildren<TextMeshProUGUI>().text = $"Vender todo ({price * quantity} oro)";
    }

    private void ClearDetail()
    {
        selectedId = -1;
        detailIcon.enabled = false;
        detailName.text = "";
        detailBody.text = "Elegí un objeto.";
        actionButton.gameObject.SetActive(false);
        allButton.gameObject.SetActive(false);
    }

    private void Act(bool all)
    {
        if (selectedId < 0) return;
        if (tab == Tab.Sell)
        {
            player.RequestSell(selectedId, all ? selectedQuantity : 1);
            return;
        }

        int price = PriceOf(ItemDatabase.Instance.Get(selectedId));
        if (gold.Gold < price)
        {
            ShowWarning($"¡Oro insuficiente!\nTe faltan {price - gold.Gold} de oro.");
            return;
        }

        player.RequestBuy(selectedId, tab == Tab.Used);
    }

    private void ShowWarning(string message)
    {
        warningText.text = message;
        warning.SetActive(true);
        warningUntil = Time.unscaledTime + 2.5f;
        AudioManager.PlayUI(UISound.Error);
    }

    // ---------------- Armado ----------------

    private void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        gameObject.AddComponent<GraphicRaycaster>();

        window = NewImage(transform, new Color(0f, 0f, 0f, 0.6f), 0.5f, 0.5f, 4000f, 2500f).gameObject;
        Transform panel = NewImage(window.transform, PanelColor, 0.5f, 0.5f, 1300f, 760f).transform;

        title = NewText(panel, "", 40f, 0.5f, 0.94f, 600f, 50f);
        goldText = NewText(panel, "", 28f, 0.12f, 0.94f, 260f, 40f);
        timerText = NewText(panel, "", 22f, 0.25f, 0.05f, 500f, 40f);
        NewButton(panel, "X", Close, 0.96f, 0.94f, 50f, 50f);

        string[] names = { "Comprar", "Vender", "Vendidos" };
        for (int i = 0; i < names.Length; i++)
        {
            Tab target = (Tab)i;
            var button = NewButton(panel, names[i], () => SetTab(target), 0.14f + i * 0.17f, 0.84f, 200f, 50f);
            tabImages[i] = button.GetComponent<Image>();
        }

        var gridImage = NewImage(panel, new Color(0f, 0f, 0f, 0.3f), 0.33f, 0.45f, 800f, 520f);
        var layout = gridImage.gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = new Vector2(144f, 144f);
        layout.spacing = new Vector2(10f, 10f);
        layout.padding = new RectOffset(15, 15, 15, 15);
        grid = gridImage.transform;

        // Si hay muchos objetos, la grilla se puede desplazar.
        var viewport = NewImage(panel, new Color(0f, 0f, 0f, 0.01f), 0.33f, 0.45f, 800f, 520f);
        viewport.gameObject.AddComponent<RectMask2D>();
        grid.SetParent(viewport.transform, false);
        var gridRect = (RectTransform)grid;
        gridRect.anchorMin = new Vector2(0f, 1f);
        gridRect.anchorMax = gridRect.pivot = Vector2.one;
        gridRect.pivot = new Vector2(0.5f, 1f);
        gridRect.anchoredPosition = Vector2.zero;
        gridRect.sizeDelta = new Vector2(0f, 520f);
        gridImage.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.content = gridRect;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        detailIcon = NewImage(panel, Color.white, 0.82f, 0.78f, 130f, 130f);
        detailIcon.preserveAspect = true;
        detailName = NewText(panel, "", 30f, 0.82f, 0.64f, 400f, 50f);
        detailBody = NewText(panel, "", 22f, 0.82f, 0.41f, 380f, 270f);
        actionButton = NewButton(panel, "Comprar", () => Act(false), 0.82f, 0.16f, 320f, 56f);
        allButton = NewButton(panel, "Vender todo", () => Act(true), 0.82f, 0.07f, 320f, 56f);

        // Cartel de aviso: se crea al final para quedar por encima de todo.
        var frame = NewImage(panel, new Color(0.85f, 0.2f, 0.15f, 1f), 0.5f, 0.5f, 660f, 160f);
        var body = NewImage(frame.transform, new Color(0.18f, 0.05f, 0.04f, 1f), 0.5f, 0.5f, 648f, 148f);
        frame.raycastTarget = body.raycastTarget = false; // no bloquea los botones
        warningText = NewText(body.transform, "", 28f, 0.5f, 0.5f, 620f, 130f);
        warning = frame.gameObject;
        warning.SetActive(false);

        window.SetActive(false);
    }

    private static Image NewImage(Transform parent, Color color, float x, float y, float width, float height)
    {
        var go = new GameObject("Image", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, x, y, width, height);
        var image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private static Button NewButton(Transform parent, string label, UnityEngine.Events.UnityAction onClick,
                                    float x = 0.5f, float y = 0.5f, float width = 100f, float height = 50f)
    {
        var image = NewImage(parent, ButtonColor, x, y, width, height);
        var button = image.gameObject.AddComponent<Button>();
        button.onClick.AddListener(onClick);
        if (label.Length > 0)
            NewText(image.transform, label, 24f, 0.5f, 0.5f, width, height);
        return button;
    }

    private static TextMeshProUGUI NewText(Transform parent, string value, float size,
                                           float x, float y, float width, float height)
    {
        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, x, y, width, height);
        var text = go.AddComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }
}
