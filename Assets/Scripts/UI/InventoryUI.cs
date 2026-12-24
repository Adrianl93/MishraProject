using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

/// <summary>
/// UI principal del inventario. Se abre/cierra con Tab; Esc tambien lo cierra.
///
/// LAYOUT:
///   Panel izquierdo   → modelo 3D del personaje + slots de equipamiento
///                        (fijo, visible en ambas pestañas)
///   Pestaña "Objetos" → grilla de iconos de items + detalle del item
///                        seleccionado + botón equipar
///   Pestaña "Crafteo" → grilla de recetas + detalle de la receta
///                        seleccionada (ingredientes, en verde/rojo según
///                        si el jugador tiene suficiente) + botón craftear
///
/// IMPORTANTE: MonoBehaviour (no NetworkBehaviour).
/// El ownership se verifica a través del Player asignado en Initialize().
/// </summary>
public class InventoryUI : MonoBehaviour
{
    private enum Tab { Items, Crafting }

    [Header("Panel principal")]
    [SerializeField] private GameObject inventoryPanel;

    [Header("HUD a ocultar con el inventario abierto")]
    [Tooltip("Objetos que se apagan al abrir el inventario (misiones, oro, etc.).")]
    [SerializeField] private GameObject[] hudToHideWhenOpen;

    [Header("Pestañas")]
    [Tooltip("Botones para alternar entre la vista de Objetos y la de Crafteo.")]
    [SerializeField] private Button itemsTabButton;
    [SerializeField] private Button craftingTabButton;
    [Tooltip("Hijo de PanelCenter: agrupa LabelItems + ItemScrollView (lo que ya existía).")]
    [SerializeField] private GameObject itemsGridRoot;
    [Tooltip("Hijo de PanelCenter, hermano de Items Grid Root: contiene la grilla de recetas nueva.")]
    [SerializeField] private GameObject craftingGridRoot;

    [Header("Panel izquierdo — Personaje y equipamiento")]
    [SerializeField] private RawImage characterPreview;
    [SerializeField] private Transform equipmentContainer;
    [SerializeField] private InventorySlotUI slotPrefab;

    [System.Serializable]
    public struct SlotPlaceholder
    {
        public EquipmentSlot slot;
        public Sprite sprite;
    }

    [Tooltip("Silueta que se muestra en cada slot de equipamiento mientras esta vacio. " +
             "Si un tipo no esta en la lista, ese slot muestra su etiqueta de texto.")]
    [SerializeField] private List<SlotPlaceholder> slotPlaceholders = new();

    [Header("Objetos — Grilla de items")]
    [SerializeField] private Transform itemGridContainer;
    [SerializeField] private InventoryItemUI itemCellPrefab;

    [Header("Objetos — Detalle del item")]
    [SerializeField] private Image detailIcon;
    [SerializeField] private TextMeshProUGUI detailName;
    [Tooltip("Opcional: texto con las estadisticas, ubicado debajo del nombre. " +
             "Si queda vacio, las estadisticas se muestran al inicio de la descripcion.")]
    [SerializeField] private TextMeshProUGUI detailStats;
    [SerializeField] private TextMeshProUGUI detailDescription;
    [SerializeField] private TextMeshProUGUI detailQuantity;
    [SerializeField] private Button equipButton;
    [SerializeField] private TextMeshProUGUI equipButtonText;
    [SerializeField] private GameObject detailPanel;
    [Tooltip("Opcional: mensaje al usar un consumible (ej: 'Vida al máximo').")]
    [SerializeField] private TextMeshProUGUI itemFeedbackText;

    [Header("Crafteo — Grilla de recetas")]
    [SerializeField] private Transform recipeGridContainer;
    [SerializeField] private CraftingRecipeUI recipeCellPrefab;

    [Header("Crafteo — Detalle de la receta")]
    [SerializeField] private Image craftingIcon;
    [SerializeField] private TextMeshProUGUI craftingName;
    [SerializeField] private TextMeshProUGUI craftingDescription;
    [SerializeField] private Transform ingredientListContainer;
    [SerializeField] private TextMeshProUGUI ingredientLinePrefab;
    [Tooltip("Opcional: línea con icono. Si se asigna, reemplaza a Ingredient Line Prefab.")]
    [SerializeField] private IngredientLineUI ingredientLineUIPrefab;
    [SerializeField] private TextMeshProUGUI goldCostText;
    [SerializeField] private Button craftButton;
    [SerializeField] private TextMeshProUGUI craftButtonText;
    [SerializeField] private TextMeshProUGUI craftFeedbackText;
    [SerializeField] private GameObject craftingDetailPanel;

    [Header("Crafteo — Colores de ingrediente")]
    [SerializeField] private Color sufficientColor = Color.white;
    [SerializeField] private Color insufficientColor = new Color(1f, 0.35f, 0.35f);
    [SerializeField] private float feedbackDuration = 2f;

    [Header("Cámara de preview")]
    [SerializeField] private InventoryPreviewCamera previewCamera;

    private CharacterStatsPanelUI statsPanel;
    private TextMeshProUGUI craftDescriptionLabel;

    // Referencia al binder de la cámara del jugador para pausar el mouse look
    private PlayerCameraBinder cameraBinder;

    private InventoryController inventory;
    private EquipmentController equipment;
    private GoldController gold;
    private Player localPlayer;

    private readonly List<InventorySlotUI> slotUIs = new();
    private readonly List<InventoryItemUI> itemUIs = new();
    private readonly List<CraftingRecipeUI> recipeUIs = new();
    private readonly List<GameObject> ingredientLineInstances = new();

    private ItemData selectedItem;
    private int selectedQty;

    private CraftingRecipeData selectedRecipe;
    private int selectedRecipeId = -1;

    private Tab currentTab = Tab.Items;
    private bool isOpen = false;

    /// <summary>
    /// True mientras el inventario del jugador local esta abierto. Lo leen los HUD que se crean por codigo
    /// (como SpecialCooldownHUD) y por eso no pueden ir en 'Hud To Hide When Open'.
    /// </summary>
    public static bool IsOpen { get; private set; }
    private float feedbackTimer = 0f;

    // =========================
    // INIT
    // =========================

    /// <summary>
    /// Llamar desde Player.OnNetworkSpawn() solo para el owner local.
    /// </summary>
    public void Initialize(
        InventoryController inventory,
        EquipmentController equipment,
        Player player)
    {
        this.inventory = inventory;
        this.equipment = equipment;
        this.localPlayer = player;

        // GoldController es opcional: si una receta no tiene costo en oro,
        // el panel de crafteo funciona igual sin él.
        this.gold = player.GetComponent<GoldController>();

        // La camara de preview del personaje se reemplazo por la pantalla de
        // estadisticas: ocupa el mismo rectangulo y el preview queda apagado.
        if (characterPreview != null)
        {
            statsPanel = CharacterStatsPanelUI.Create(characterPreview.rectTransform, equipmentContainer, player);
            if (statsPanel != null) characterPreview.gameObject.SetActive(false);
        }
        if (previewCamera != null) previewCamera.gameObject.SetActive(false);

        // Guardar referencia al PlayerCameraBinder para poder pausar el mouse look
        cameraBinder = player.GetComponent<PlayerCameraBinder>();

        BuildEquipmentSlots();

        // Los iconos de detalle nunca deben deformarse, sin importar
        // lo que haya guardado la escena.
        if (detailIcon != null) detailIcon.preserveAspect = true;
        if (craftingIcon != null) craftingIcon.preserveAspect = true;

        // Un solo refresco por frame: la NetworkList del cliente dispara N+1
        // eventos por cada cambio (Clear + un Add por slot). Ver LateUpdate().
        inventory.OnChanged += QueueRefresh;
        equipment.OnSlotChanged += (_, item) =>
        {
            // Suena solo al equipar con el inventario abierto: asi no suena cuando
            // el jugador aparece con su equipo inicial ni al auto-equipar un objeto
            // recogido del suelo (ese ya tiene su propio sonido de recoger).
            if (isOpen && item != null)
                AudioManager.PlayUI(UISound.Equip);

            RefreshEquipmentSlots();
            QueueRefresh();
        };
        if (gold != null) gold.OnGoldChanged += HandleGoldChanged;
        player.OnCraftResult += HandleCraftResult;
        player.OnConsumeResult += HandleConsumeResult;

        // RemoveAllListeners antes de AddListener: si Initialize se llama otra vez
        // sobre esta misma UI (reconexion, cambio de personaje sin recargar la
        // escena), los botones no acumulan listeners duplicados. Sin esto,
        // "Craftear" mandaria dos pedidos por cada clic.
        // Solo quita listeners agregados por codigo; los asignados en el
        // Inspector (persistentes) se conservan.
        if (equipButton != null)
        {
            equipButton.onClick.RemoveAllListeners();
            equipButton.onClick.AddListener(OnEquipButtonClicked);
        }
        if (craftButton != null)
        {
            craftButton.onClick.RemoveAllListeners();
            craftButton.onClick.AddListener(OnCraftButtonClicked);
        }
        if (itemsTabButton != null)
        {
            itemsTabButton.onClick.RemoveAllListeners();
            itemsTabButton.onClick.AddListener(() => SetTab(Tab.Items));
        }
        if (craftingTabButton != null)
        {
            craftingTabButton.onClick.RemoveAllListeners();
            craftingTabButton.onClick.AddListener(() => SetTab(Tab.Crafting));
        }

        ApplyDetailLayouts();

        if (detailPanel != null) detailPanel.SetActive(false);
        if (craftingDetailPanel != null) craftingDetailPanel.SetActive(false);
        if (craftFeedbackText != null) craftFeedbackText.gameObject.SetActive(false);

        inventoryPanel?.SetActive(false);

        
    }

    /// <summary>Layout limpio de los paneles de detalle (ver InventoryDetailLayout).</summary>
    private void ApplyDetailLayouts()
    {
        if (detailPanel != null)
            InventoryDetailLayout.ApplyItem(new InventoryDetailLayout.ItemRefs
            {
                panel = detailPanel.transform as RectTransform,
                icon = detailIcon,
                name = detailName,
                quantity = detailQuantity,
                stats = detailStats,
                description = detailDescription,
                button = equipButton
            });

        if (craftingDetailPanel != null)
            craftDescriptionLabel = InventoryDetailLayout.ApplyCraft(new InventoryDetailLayout.CraftRefs
            {
                panel = craftingDetailPanel.transform as RectTransform,
                icon = craftingIcon,
                name = craftingName,
                description = craftingDescription,
                gold = goldCostText,
                feedback = craftFeedbackText,
                ingredients = ingredientListContainer as RectTransform,
                button = craftButton
            });
    }

    private void Awake()
    {
        // El panel esta activo en la escena y Initialize() (que lo oculta) solo corre cuando
        // aparece el jugador: sin esto el inventario se ve un instante al iniciar la partida.
        inventoryPanel?.SetActive(false);
        IsOpen = false;
    }

    private void OnDestroy()
    {
        IsOpen = false;

        if (inventory != null)
            inventory.OnChanged -= QueueRefresh;
        if (gold != null)
            gold.OnGoldChanged -= HandleGoldChanged;
        if (localPlayer != null)
        {
            localPlayer.OnCraftResult -= HandleCraftResult;
            localPlayer.OnConsumeResult -= HandleConsumeResult;
        }
    }

    // =========================
    // INPUT
    // =========================

    private void Update()
    {
        // Solo responde si fue inicializado para el jugador local
        if (localPlayer == null) return;

        // Con el cartel de mejoras abierto el inventario no se abre encima (se pelearían por el mouse).
        if (Keyboard.current.tabKey.wasPressedThisFrame && !SkillUpgradeOfferUI.IsOpen && !ShopUI.IsOpen)
            ToggleInventory();
        // Esc solo CIERRA (nunca abre). PauseMenu no se abre con este mismo Esc porque ve el input bloqueado.
        else if (isOpen && Keyboard.current.escapeKey.wasPressedThisFrame)
            ToggleInventory();

        // Clic con la rueda sobre un objeto: menú Soltar / Enviar.
        if (isOpen && currentTab == Tab.Items &&
            Mouse.current != null && Mouse.current.middleButton.wasPressedThisFrame &&
            InventoryItemUI.Hovered != null && InventoryItemUI.Hovered.isActiveAndEnabled)
        {
            var cell = InventoryItemUI.Hovered;
            InventoryContextMenu.Show(localPlayer, cell.Item, cell.Quantity);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // DEBUG: F9 con el inventario abierto = +5 de cada material.
        if (isOpen && Keyboard.current.f9Key.wasPressedThisFrame)
            localPlayer.DebugRequestMaterials();
#endif

        if (feedbackTimer > 0f)
        {
            feedbackTimer -= Time.deltaTime;
            if (feedbackTimer <= 0f)
            {
                if (craftFeedbackText != null) craftFeedbackText.gameObject.SetActive(false);
                if (itemFeedbackText != null) itemFeedbackText.gameObject.SetActive(false);
            }
        }
    }

    // =========================
    // REFRESCO DIFERIDO (debounce)
    // =========================

    private bool refreshQueued;

    private void QueueRefresh() => refreshQueued = true;
    private void HandleGoldChanged(int _, int __) => QueueRefresh();

    /// <summary>
    /// Agrupa todos los cambios de inventario/oro de un mismo frame en un
    /// único refresco. Evita reconstruir la grilla N veces y el parpadeo del
    /// estado intermedio (inventario "vacío" tras el Clear de la NetworkList).
    /// Con el panel cerrado no hace nada: al abrirlo, SetTab() ya refresca.
    /// </summary>
    private void LateUpdate()
    {
        if (!refreshQueued) return;
        refreshQueued = false;
        if (!isOpen) return;

        if (currentTab == Tab.Items) RefreshItemGrid();
        else RefreshCraftableStates();
    }

    private void ToggleInventory()
    {
        isOpen = !isOpen;
        IsOpen = isOpen;
        InventoryContextMenu.Hide();
        AudioManager.PlayUI(isOpen ? UISound.PanelOpen : UISound.PanelClose);
        inventoryPanel?.SetActive(isOpen);
        SetHudVisible(!isOpen);

        if (isOpen) statsPanel?.Refresh();

        Cursor.lockState = isOpen ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = isOpen;

        // Congelar/liberar el mouse look de la cámara junto con el cursor
        cameraBinder?.SetLookEnabled(!isOpen);

        // FIX: bloquear también el movimiento (WASD). Antes solo se pausaba
        // el mouse look, pero el jugador seguía pudiendo caminar con el
        // inventario abierto, lo que hacía que la cámara de preview
        // (que sigue al personaje) se viera acercarse/alejarse.
        localPlayer?.SetInputBlocked(isOpen);

        if (isOpen)
        {
            RefreshEquipmentSlots();
            SetTab(Tab.Items); // siempre arranca en la pestaña de Objetos
        }

     

    }

    /// <summary>
    /// Muestra u oculta el HUD (misiones, oro, etc.) segun el inventario
    /// este cerrado o abierto.
    /// </summary>
    private void SetHudVisible(bool visible)
    {
        if (hudToHideWhenOpen == null) return;

        foreach (var go in hudToHideWhenOpen)
            if (go != null) go.SetActive(visible);
    }

    // =========================
    // PESTAÑAS
    // =========================

    private void SetTab(Tab tab)
    {
        currentTab = tab;
        InventoryContextMenu.Hide();

        // Resalta con el tema la pestaña activa (Objetos / Crafteo).
        ThemedSelection.Set(itemsTabButton, tab == Tab.Items);
        ThemedSelection.Set(craftingTabButton, tab == Tab.Crafting);

        itemsGridRoot?.SetActive(tab == Tab.Items);
        craftingGridRoot?.SetActive(tab == Tab.Crafting);

        // Limpiar ambos detalles al cambiar de pestaña evita estados
        // "fantasma" (ej: una receta seleccionada quedando activa
        // mientras se mira la pestaña de Objetos). ClearDetail/
        // ClearCraftingDetail ya llaman a UpdateDetailVisibility().
        ClearDetail();
        ClearCraftingDetail();

        if (tab == Tab.Items)
            RefreshItemGrid();
        else
            RefreshRecipeGrid();
    }

    /// <summary>
    /// detailPanel y craftingDetailPanel pueden colgar directamente de
    /// PanelRight como hermanos (no hace falta envolverlos en una raíz por
    /// pestaña): cada uno se muestra solo si SU pestaña está activa Y hay
    /// algo seleccionado. Se llama después de tocar currentTab, selectedItem
    /// o selectedRecipe.
    /// </summary>
    private void UpdateDetailVisibility()
    {
        detailPanel?.SetActive(currentTab == Tab.Items && selectedItem != null);
        craftingDetailPanel?.SetActive(currentTab == Tab.Crafting && selectedRecipe != null);
    }

    // =========================
    // EQUIPAMIENTO
    // =========================

    private void BuildEquipmentSlots()
    {
        if (equipmentContainer == null) return;

        // Buscar slots precolocados como hijos del container.
        // Cada InventorySlotUI tiene su SlotType configurado en el Inspector.
        var preplacedSlots = equipmentContainer.GetComponentsInChildren<InventorySlotUI>(true);

        if (preplacedSlots.Length > 0)
        {
            foreach (var slotUI in preplacedSlots)
            {
                slotUI.SetupFromScene(equipment);
                slotUI.OnUnequipRequested += RequestUnequip;
                slotUIs.Add(slotUI);
            }
        }
        else if (slotPrefab != null)
        {
            // Fallback: instanciar dinámicamente si no hay slots precolocados
            foreach (EquipmentSlot slot in System.Enum.GetValues(typeof(EquipmentSlot)))
            {
                var slotUI = Instantiate(slotPrefab, equipmentContainer);
                // Nombre visible en la Hierarchy para saber cual es cada slot.
                slotUI.name = $"Slot_{slot}";
                slotUI.Setup(slot, equipment);
                slotUI.OnUnequipRequested += RequestUnequip;
                slotUIs.Add(slotUI);
            }
        }

        foreach (var slotUI in slotUIs)
            slotUI.SetPlaceholder(GetPlaceholderSprite(slotUI.Slot));
    }

    private Sprite GetPlaceholderSprite(EquipmentSlot slot)
    {
        foreach (var entry in slotPlaceholders)
            if (entry.slot == slot && entry.sprite != null)
                return entry.sprite;

        return null;
    }

    private void RefreshEquipmentSlots()
    {
        foreach (var s in slotUIs) s.Refresh();
    }

    private void RequestUnequip(EquipmentSlot slot)
    {
        localPlayer?.RequestUnequip(slot);
    }

    // =========================
    // GRILLA DE ITEMS
    // =========================

    /// <summary>Cuantas unidades de este item estan equipadas ahora mismo.</summary>
    private int EquippedCount(ItemData item)
    {
        int count = 0;
        foreach (EquipmentSlot s in System.Enum.GetValues(typeof(EquipmentSlot)))
            if (equipment.GetEquipped(s) is ItemData equipped && equipped == item)
                count++;
        return count;
    }

    private void RefreshItemGrid()
    {
        // Recordar la seleccion: al reconstruir la grilla se pierde, y antes el panel
        // de detalle quedaba abierto mostrando un item que ya no estaba seleccionado.
        ItemData previous = selectedItem;

        foreach (var ui in itemUIs) Destroy(ui.gameObject);
        itemUIs.Clear();
        selectedItem = null;

        int previousQty = 0;
        foreach (var (item, qty) in inventory.GetAll())
        {
            // Los items equipados no se muestran en la grilla: se restan de la cantidad.
            int shown = qty - EquippedCount(item);
            if (shown <= 0) continue;

            var cell = Instantiate(itemCellPrefab, itemGridContainer);
            cell.Setup(item, shown);
            cell.OnSelected += ShowDetail;
            itemUIs.Add(cell);
            if (item == previous) previousQty = shown;
        }

        // Si el item sigue en el inventario, restaurar el detalle (cantidad y texto del
        // boton actualizados). Si ya no esta (se equipo, se tiro...), cerrar el panel.
        if (previous != null && previousQty > 0) ShowDetail(previous, previousQty);
        else UpdateDetailVisibility();
    }

    // =========================
    // PANEL DETALLE DE ITEM
    // =========================

    private void ShowDetail(ItemData item, int qty)
    {
        selectedItem = item;
        selectedQty = qty;

        if (detailIcon != null)
        {
            detailIcon.sprite = item.Icon;
            detailIcon.enabled = item.Icon != null;
        }
        RarityFrame.Apply(detailIcon != null ? detailIcon.transform : null, item);

        if (detailName != null)
        {
            detailName.text = item.ItemName;
            // El nombre toma el color de la rareza (los items comunes quedan neutros).
            detailName.color = item.Rarity == ItemRarity.Common && UITheme.Current != null
                ? UITheme.Current.textAccent
                : RarityFrame.ColorOf(item.Rarity);
        }

        // Estadisticas del item (armas y equipamiento). Vacio para el resto.
        string stats = BuildItemStats(item);
        SetItemDivider(!string.IsNullOrEmpty(item.Description));
        if (detailStats != null)
        {
            // Hay un texto dedicado debajo del nombre.
            detailStats.text = stats;
            detailStats.gameObject.SetActive(!string.IsNullOrEmpty(stats));
            if (detailDescription != null) detailDescription.text = item.Description;
        }
        else if (detailDescription != null)
        {
            // Sin texto dedicado: las stats van primero y la descripcion despues.
            bool hasDesc = !string.IsNullOrEmpty(item.Description);
            detailDescription.text = string.IsNullOrEmpty(stats) ? item.Description
                                   : hasDesc ? stats + "\n\n" + item.Description
                                   : stats;
        }

        if (detailQuantity != null) detailQuantity.text = qty > 1 ? $"Cantidad: {qty}" : "";

        bool isEquippable = item is IEquippable;
        bool isUsable = item.IsUsableConsumable;
        if (equipButton != null)
        {
            // El mismo botón sirve para Equipar (armas/armaduras) y Usar (consumibles).
            equipButton.gameObject.SetActive(isEquippable || isUsable);

            equipButton.interactable = true;

            if (isUsable)
            {
                if (equipButtonText != null) equipButtonText.text = "Usar";
            }
            else if (isEquippable)
            {
                var equippable = item as IEquippable;

                if (!equippable.CanBeUsedBy(localPlayer != null ? localPlayer.ClassData : null))
                {
                    // Item de otra clase: el botón queda deshabilitado y dice para quién es.
                    equipButton.interactable = false;
                    if (equipButtonText != null)
                        equipButtonText.text = $"Solo {equippable.AllowedClassesLabel()}";
                }
                else
                {
                    bool occupied = equipment.IsOccupied(equippable.Slot);
                    if (equipButtonText != null)
                        equipButtonText.text = occupied ? "Reemplazar" : "Equipar";
                }
            }
        }

        UpdateDetailVisibility();

    }

    private void ClearDetail()
    {
        selectedItem = null;
        UpdateDetailVisibility();
    }

    // =========================
    // ESTADISTICAS DEL ITEM
    // =========================

    /// <summary>
    /// Texto de efectos de un consumible (ej: "Restaura 50 de vida").
    /// </summary>
    private static string BuildConsumableStats(ItemData item)
    {
        var sb = new StringBuilder();
        if (item.HealthRestore > 0f) AppendLine(sb, $"Vida<pos=62%>+{item.HealthRestore:0}");
        if (item.ManaRestore > 0f) AppendLine(sb, $"Maná<pos=62%>+{item.ManaRestore:0}");
        return sb.ToString();
    }

    /// <summary>
    /// Arma el texto de estadisticas basicas de un item equipable (arma o armadura):
    /// solo sus modificadores de stats (Ataque, Rango de ataque, etc.).
    /// Para consumibles devuelve sus efectos. Devuelve "" si el item no es ninguno de los dos.
    /// </summary>
    public static string BuildItemStats(ItemData item)
    {
        if (item.IsUsableConsumable) return BuildConsumableStats(item);

        if (item is not IEquippable equippable) return "";

        var sb = new StringBuilder();
        AppendLine(sb, RarityLine(item));
        AppendModifiers(sb, equippable.Modifiers);

        string classes = equippable.AllowedClassesLabel();
        if (!string.IsNullOrEmpty(classes)) AppendLine(sb, $"Clase<pos=62%>{classes}");

        return sb.ToString().TrimEnd('\n');
    }

    /// <summary>Linea de rareza con el color del tema (rich text de TMP).</summary>
    /// <summary>Color de una cantidad: dorado si alcanza (como los valores de las stats), rojo si falta.</summary>
    private string CountHex(bool enough)
    {
        Color c = enough
            ? (UITheme.Current != null ? UITheme.Current.textAccent : sufficientColor)
            : insufficientColor;
        return ColorUtility.ToHtmlStringRGB(c);
    }

    /// <summary>El separador inferior solo se muestra si el item tiene descripcion.</summary>
    private void SetItemDivider(bool show)
    {
        var d = detailPanel != null ? detailPanel.transform.Find("DividerBottom") : null;
        if (d != null) d.gameObject.SetActive(show);
    }

    private static string RarityLine(ItemData item)
    {
        string hex = ColorUtility.ToHtmlStringRGB(RarityFrame.ColorOf(item.Rarity));
        return $"<color=#{hex}>{item.Rarity.DisplayName()}</color>";
    }

    private static void AppendModifiers(StringBuilder sb, List<StatModifier> modifiers)
    {
        if (modifiers == null) return;

        foreach (var mod in modifiers)
        {
            if (mod == null) continue;
            string sign = mod.value >= 0f ? "+" : "";
            string amount = mod.percent ? Fmt(mod.value * 100f) + " %" : Fmt(mod.value);
            AppendLine(sb, $"{StatLabel(mod.stat)}<pos=62%><color=#{ColorUtility.ToHtmlStringRGB(UITheme.Current != null ? UITheme.Current.textAccent : Color.white)}>{sign}{amount}</color>");
        }
    }

    // '\n' fijo (en vez de AppendLine) para que TextMeshPro lo trate igual en todas las plataformas.
    private static void AppendLine(StringBuilder sb, string text) => sb.Append(text).Append('\n');

    private static string Fmt(float value) => value.ToString("0.##");

    private static string StatLabel(StatType stat) => stat switch
    {
        StatType.Attack => "Ataque",
        StatType.AttackRange => "Rango de ataque",
        StatType.Defense => "Defensa",
        StatType.MaxHealth => "Vida máxima",
        StatType.MaxMana => "Maná máximo",
        StatType.Speed => "Velocidad",
        StatType.Agility => "Agilidad",
        StatType.CriticalChance => "Prob. crítica",
        StatType.Dexterity => "Destreza",
        StatType.Intelligence => "Inteligencia",
        StatType.Vitality => "Vitalidad",
        StatType.Stamina => "Stamina",
        StatType.Luck => "Suerte",
        _ => stat.ToString()
    };

    private void OnEquipButtonClicked()
    {
        if (selectedItem == null || localPlayer == null) return;

        int id = ItemDatabase.Instance.GetId(selectedItem);
        if (id < 0) return;

        if (selectedItem.IsUsableConsumable)
        {
            localPlayer.RequestUseItem(id);
            return;
        }

        if (selectedItem is IEquippable equippable &&
            !equippable.CanBeUsedBy(localPlayer.ClassData))
            return;

        localPlayer.RequestEquip(id);
    }

    private void HandleConsumeResult(ConsumeResult result)
    {
        string msg = result switch
        {
            ConsumeResult.Success => "¡Usado!",
            ConsumeResult.NothingToRestore => "Ya estás al máximo.",
            ConsumeResult.PlayerDead => "No puedes usar objetos estando muerto.",
            ConsumeResult.NotInInventory => "Ya no tienes ese objeto.",
            _ => "No se puede usar."
        };

        if (itemFeedbackText != null)
        {
            itemFeedbackText.text = msg;
            itemFeedbackText.color = result == ConsumeResult.Success ? sufficientColor : insufficientColor;
            itemFeedbackText.gameObject.SetActive(true);
            feedbackTimer = feedbackDuration;
        }
        else
        {
            
        }
    }

    // =========================
    // GRILLA DE RECETAS
    // =========================

    private void RefreshRecipeGrid()
    {
        foreach (var ui in recipeUIs) Destroy(ui.gameObject);
        recipeUIs.Clear();
        foreach (var section in recipeSections) Destroy(section);
        recipeSections.Clear();
        selectedRecipe = null;
        selectedRecipeId = -1;

        var db = CraftingRecipeDatabase.Instance;
        if (db == null || recipeCellPrefab == null || recipeGridContainer == null)
        {
            Debug.LogWarning("[InventoryUI] Falta CraftingRecipeDatabase.Instance o referencias de UI de crafteo.");
            return;
        }

        PrepareRecipeContainer();

        CreateRarityFilter();
        CreateCraftableToggle();

        // El filtro de calidad solo afecta al equipo: pociones y demás se ven siempre.
        var visible = db.GetAll().Where(PassesFilters).ToList();

        if (onlyCraftable && visible.Count == 0)
            CreateEmptyNotice();

        var groups = visible
            .GroupBy(r => SectionOf(r.Output))
            .OrderBy(g => SectionOrder(g.Key));

        foreach (var group in groups)
        {
            Transform sectionGrid = CreateRecipeSection(group.Key);

            // Dentro de cada clase: arma, armadura, accesorios; de menor a mayor rareza.
            var ordered = group
                .OrderBy(r => r.Output is IEquippable e ? (int)e.Slot : int.MaxValue)
                .ThenBy(r => r.Output != null ? (int)r.Output.Rarity : 0);

            foreach (var recipe in ordered)
            {
                var cell = Instantiate(recipeCellPrefab, sectionGrid);
                cell.Setup(recipe, db.GetId(recipe), CanCraft(recipe));
                cell.OnSelected += ShowCraftingDetail;
                recipeUIs.Add(cell);
            }
        }
    }

    // =========================================================
    // GRILLAS: 7 columnas y secciones de crafteo por clase
    // =========================================================

    private const int GridColumns = 6;
    private const string PotionSection = "Pociones";
    private const string OtherSection = "Otros";

    private readonly List<GameObject> recipeSections = new();
    private Vector2 recipeSpacing = new Vector2(8f, 8f);
    private Vector2 recipeCellSize = new Vector2(90f, 90f);

    private static void SetColumns(GridLayoutGroup grid, Vector2 size)
    {
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = GridColumns;
        grid.cellSize = size;
    }

    /// <summary>Cambia la grilla única de la escena por una lista vertical de secciones.</summary>
    private void PrepareRecipeContainer()
    {
        if (recipeGridContainer.TryGetComponent(out GridLayoutGroup grid))
        {
            recipeSpacing = grid.spacing;
            recipeCellSize = grid.cellSize;
            DestroyImmediate(grid); // no pueden convivir dos LayoutGroup

            var list = recipeGridContainer.gameObject.AddComponent<VerticalLayoutGroup>();
            list.spacing = 12f; // aire entre títulos y grillas
            list.childControlWidth = list.childControlHeight = true;
            list.childForceExpandWidth = true;
            list.childForceExpandHeight = false;
        }
    }

    private ItemRarity? rarityFilter; // null = todas
    private bool onlyCraftable;       // solo lo que alcanza con lo que tengo

    private bool PassesFilters(CraftingRecipeData recipe)
    {
        if (recipe == null) return false;
        if (rarityFilter != null && recipe.Output is IEquippable && recipe.Output.Rarity != rarityFilter)
            return false;
        return !onlyCraftable || CanCraft(recipe);
    }

    private void CreateCraftableToggle()
    {
        var go = new GameObject("CraftableToggle", typeof(RectTransform), typeof(Image),
                                typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(recipeGridContainer, false);
        go.GetComponent<LayoutElement>().preferredHeight = 36f;
        go.GetComponent<Image>().color = onlyCraftable
            ? new Color(0.55f, 0.42f, 0.18f, 1f)
            : new Color(0.20f, 0.17f, 0.12f, 1f);
        go.GetComponent<Button>().onClick.AddListener(() =>
        {
            onlyCraftable = !onlyCraftable;
            ClearCraftingDetail();
            RefreshRecipeGrid();
        });
        recipeSections.Add(go);

        var text = NewListText(go.transform, onlyCraftable
            ? "Todos"
            : "Solo Fabricables", 18f);
        var rect = text.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private void CreateEmptyNotice()
    {
        var text = NewListText(recipeGridContainer, "Todavía no tenés materiales para crear nada de esta lista.", 20f);
        text.gameObject.AddComponent<LayoutElement>().preferredHeight = 70f;
        recipeSections.Add(text.gameObject);
    }

    private static TextMeshProUGUI NewListText(Transform parent, string value, float size)
    {
        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var text = go.AddComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }

    private void CreateRarityFilter()
    {
        var row = new GameObject("RarityFilter", typeof(RectTransform));
        row.transform.SetParent(recipeGridContainer, false);
        var layout = row.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 6f;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = true;
        row.AddComponent<LayoutElement>().preferredHeight = 36f;
        recipeSections.Add(row);

        AddFilterButton(row.transform, "Todas", null);
        foreach (var rarity in new[] { ItemRarity.Uncommon, ItemRarity.Rare, ItemRarity.Epic, ItemRarity.Legendary })
            AddFilterButton(row.transform, RarityLabel(rarity), rarity);
    }

    private static string RarityLabel(ItemRarity rarity) => rarity switch
    {
        ItemRarity.Uncommon => "Poco común",
        ItemRarity.Rare => "Raro",
        ItemRarity.Epic => "Épico",
        _ => "Legendario"
    };

    private void AddFilterButton(Transform row, string label, ItemRarity? value)
    {
        var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(row, false);
        go.GetComponent<Image>().color = rarityFilter == value
            ? new Color(0.55f, 0.42f, 0.18f, 1f)
            : new Color(0.20f, 0.17f, 0.12f, 1f);
        go.GetComponent<Button>().onClick.AddListener(() =>
        {
            rarityFilter = value;
            ClearCraftingDetail();
            RefreshRecipeGrid();
        });

        var textObject = new GameObject("Label", typeof(RectTransform));
        textObject.transform.SetParent(go.transform, false);
        var rect = (RectTransform)textObject.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;

        var text = textObject.AddComponent<TextMeshProUGUI>();
        text.text = label;
        text.enableAutoSizing = true;
        text.fontSizeMin = 12f;
        text.fontSizeMax = 18f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = value.HasValue ? RarityFrame.ColorOf(value.Value) : Color.white;
        text.raycastTarget = false;
    }

    private Transform CreateRecipeSection(string title)
    {
        var header = new GameObject($"Header_{title}", typeof(RectTransform));
        header.transform.SetParent(recipeGridContainer, false);
        var text = header.AddComponent<TextMeshProUGUI>();
        text.text = title.ToUpper();
        text.fontSize = 24f;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.BottomLeft;
        text.color = UITheme.Current != null ? UITheme.Current.textAccent : Color.white;
        text.raycastTarget = false;
        header.AddComponent<LayoutElement>().preferredHeight = 44f;

        var section = new GameObject($"Section_{title}", typeof(RectTransform));
        section.transform.SetParent(recipeGridContainer, false);
        var grid = section.AddComponent<GridLayoutGroup>();
        grid.spacing = recipeSpacing;
        SetColumns(grid, recipeCellSize);

        recipeSections.Add(header);
        recipeSections.Add(section);
        return section.transform;
    }

    /// <summary>Clase exclusiva del equipo; si no, "Pociones" u "Otros".</summary>
    private static string SectionOf(ItemData item)
    {
        if (item != null && item.ItemType == ItemType.Consumable)
            return PotionSection;

        if (item is not IEquippable equippable || equippable.AllowedClasses == null)
            return OtherSection;

        var names = equippable.AllowedClasses
            .Where(c => c != null)
            .Select(c => c.DisplayName)
            .Distinct()
            .ToList();

        return names.Count == 1 ? names[0] : OtherSection;
    }

    private static int SectionOrder(string section) => section switch
    {
        "Guerrero" => 0,
        "Cazador" => 1,
        "Mago" => 2,
        PotionSection => 4,
        OtherSection => 5,
        _ => 3
    };

    private void RefreshCraftableStates()
    {
        // Con el filtro activo, si cambió lo que se puede crear hay que rearmar la lista.
        var database = CraftingRecipeDatabase.Instance;
        if (onlyCraftable && database != null &&
            !database.GetAll().Where(PassesFilters).ToHashSet().SetEquals(recipeUIs.Select(ui => ui.Recipe)))
        {
            var keep = selectedRecipe;
            int keepId = selectedRecipeId;
            ClearCraftingDetail();
            RefreshRecipeGrid();
            if (keep != null && CanCraft(keep))
                ShowCraftingDetail(keep, keepId);
            return;
        }

        foreach (var ui in recipeUIs)
            ui.SetCraftable(CanCraft(ui.Recipe));

        if (selectedRecipe != null)
            ShowCraftingDetail(selectedRecipe, selectedRecipeId);
    }

    private bool CanCraft(CraftingRecipeData recipe)
    {
        if (recipe == null || inventory == null) return false;
        int currentGold = gold != null ? gold.Gold : 0;
        return CraftingSystem.CanCraft(inventory, recipe, currentGold);
    }

    // =========================
    // PANEL DETALLE DE RECETA
    // =========================

    private void ShowCraftingDetail(CraftingRecipeData recipe, int recipeId)
    {
        selectedRecipe = recipe;
        selectedRecipeId = recipeId;

        var output = recipe.Output;
        if (craftingIcon != null)
        {
            craftingIcon.sprite = output != null ? output.Icon : null;
            craftingIcon.enabled = output != null && output.Icon != null;
        }
        RarityFrame.Apply(craftingIcon != null ? craftingIcon.transform : null, output);
        if (craftingName != null)
        {
            craftingName.text = output != null ? output.ItemName : "???";
            if (output != null)
                craftingName.color = output.Rarity == ItemRarity.Common && UITheme.Current != null
                    ? UITheme.Current.textAccent
                    : RarityFrame.ColorOf(output.Rarity);
        }
        // Misma presentacion que el detalle de item: tabla (rareza, stats, clase) y descripcion.
        string table = output != null ? BuildItemStats(output) : "";
        if (output != null && string.IsNullOrEmpty(table)) table = RarityLine(output);
        if (craftingDescription != null) craftingDescription.text = table;
        if (craftDescriptionLabel != null)
            craftDescriptionLabel.text = output != null ? output.Description : "";

        BuildIngredientList(recipe);

        if (goldCostText != null)
        {
            bool hasCost = recipe.GoldCost > 0;
            goldCostText.gameObject.SetActive(hasCost);
            if (hasCost)
            {
                int have = gold != null ? gold.Gold : 0;
                goldCostText.text = $"Oro<pos=62%><color=#{CountHex(have >= recipe.GoldCost)}>{have} / {recipe.GoldCost}</color>";
                goldCostText.color = UITheme.Current != null ? UITheme.Current.textPrimary : sufficientColor;
            }
        }

        bool canCraft = CanCraft(recipe);
        if (craftButton != null) craftButton.interactable = canCraft;
        if (craftButtonText != null) craftButtonText.text = "Craftear";

        foreach (var ui in recipeUIs)
            ui.SetSelected(ui.Recipe == recipe);

        UpdateDetailVisibility();

        
    }

    private void BuildIngredientList(CraftingRecipeData recipe)
    {
        foreach (var line in ingredientLineInstances) Destroy(line);
        ingredientLineInstances.Clear();

        if (ingredientListContainer == null) return;
        if (ingredientLineUIPrefab == null && ingredientLinePrefab == null) return;

        foreach (var ing in recipe.Ingredients)
        {
            if (ing.item == null) continue;

            int have = inventory.GetQuantity(ing.item);
            Color color = have >= ing.quantity ? sufficientColor : insufficientColor;

            if (ingredientLineUIPrefab != null)
            {
                // Línea con icono
                var lineUI = Instantiate(ingredientLineUIPrefab, ingredientListContainer);
                lineUI.Setup(ing.item, have, ing.quantity, color);
                ingredientLineInstances.Add(lineUI.gameObject);
            }
            else
            {
                const float countWidth = 50f;   // columna de la cantidad
                const float gap = 2f;          // separación entre nombre y cantidad

                // Nombre: deja libre la columna derecha y baja de renglón si no entra.
                var line = Instantiate(ingredientLinePrefab, ingredientListContainer);
                line.text = ing.item.ItemName;
                line.color = UITheme.Current != null ? UITheme.Current.textPrimary : sufficientColor;
                line.enableAutoSizing = true;
                line.fontSizeMin = 18f;
                line.fontSizeMax = 22f;
                line.fontSize = 22f;
                line.alignment = TextAlignmentOptions.TopLeft;
                line.textWrappingMode = TextWrappingModes.NoWrap;
                line.margin = new Vector4(0f, 0f, countWidth + gap, 6f);

                // Cantidad: texto aparte, pegado a la derecha.
                var count = Instantiate(ingredientLinePrefab, line.transform);
                count.text = $"<color=#{CountHex(have >= ing.quantity)}>{have} / {ing.quantity}</color>";
                count.fontSize = 22f;
                count.alignment = TextAlignmentOptions.TopRight;
                count.margin = Vector4.zero;

                var rect = count.rectTransform;
                rect.anchorMin = new Vector2(1f, 0f);
                rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(1f, 0.5f);
                rect.anchoredPosition = new Vector2(22f, 0f);// antes Vector2.zero
                rect.sizeDelta = new Vector2(countWidth, 0f);

                ingredientLineInstances.Add(line.gameObject);
            }
        }
    }

    private void ClearCraftingDetail()
    {
        selectedRecipe = null;
        selectedRecipeId = -1;
        UpdateDetailVisibility();
    }

    private void OnCraftButtonClicked()
    {
        if (selectedRecipe == null || selectedRecipeId < 0 || localPlayer == null) return;
        localPlayer.RequestCraft(selectedRecipeId);
    }

    private void HandleCraftResult(int recipeId, CraftResult result)
    {
        AudioManager.PlayUI(result == CraftResult.Success ? UISound.Craft : UISound.Error);

        if (craftFeedbackText != null)
        {
            craftFeedbackText.text = result switch
            {
                CraftResult.Success => "¡Crafteado con éxito!",
                CraftResult.MissingIngredients => "Faltan materiales.",
                CraftResult.MissingGold => "No tenés suficiente oro.",
                CraftResult.InventoryFull => "Inventario lleno.",
                _ => "No se pudo craftear."
            };
            craftFeedbackText.color = result == CraftResult.Success ? sufficientColor : insufficientColor;
            craftFeedbackText.gameObject.SetActive(true);
            feedbackTimer = feedbackDuration;
        }

        // El inventario/oro ya se sincronizan solos vía red (InventoryNetworkSync /
        // NetworkVariable de GoldController), lo cual dispara RefreshCraftableStates
        // por su cuenta. Acá solo refrescamos el detalle por si el jugador sigue
        // con la misma receta seleccionada (ej: quiere craftear una segunda vez).
        if (selectedRecipe != null)
            ShowCraftingDetail(selectedRecipe, selectedRecipeId);
    }
}