using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Menú de clic con la rueda (Soltar / Enviar) y avisos cortos. Se arma por código.</summary>
public class InventoryContextMenu : MonoBehaviour
{
    private static InventoryContextMenu instance;

    private RectTransform canvasRect;
    private GameObject blocker;
    private RectTransform panel;
    private TextMeshProUGUI toast;
    private RectTransform hint;
    private float toastUntil;

    private static InventoryContextMenu Instance
    {
        get
        {
            if (instance == null)
            {
                var go = new GameObject("InventoryContextMenu");
                instance = go.AddComponent<InventoryContextMenu>();
                instance.Build();
            }
            return instance;
        }
    }

    public static void Show(Player player, ItemData item, int quantity)
    {
        Instance.Open(player, item, quantity);
    }

    /// <summary>Ayuda flotante al pasar el mouse por un objeto.</summary>
    public static void ShowHint()
    {
        var menu = Instance;
        if (menu.blocker.activeSelf) return;
        menu.hint.gameObject.SetActive(true);
        menu.FollowMouse();
    }

    public static void HideHint()
    {
        if (instance != null && instance.hint != null) instance.hint.gameObject.SetActive(false);
    }

    private void FollowMouse()
    {
        if (Mouse.current == null) return;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            canvasRect, Mouse.current.position.ReadValue(), null, out Vector2 local);

        // Abajo a la derecha del cursor; del otro lado si no entra.
        bool flipX = local.x + hint.rect.width + 20f > canvasRect.rect.xMax;
        bool flipY = local.y - hint.rect.height - 20f < canvasRect.rect.yMin;
        hint.pivot = new Vector2(flipX ? 1f : 0f, flipY ? 0f : 1f);
        hint.anchoredPosition = local + new Vector2(flipX ? -20f : 20f, flipY ? 20f : -20f);
    }

    public static void Hide()
    {
        if (instance == null) return;
        instance.blocker.SetActive(false);
    }

    public static void Toast(string message, bool ok)
    {
        var menu = Instance;
        menu.toast.text = message;
        menu.toast.color = ok ? Color.white : new Color(1f, 0.45f, 0.45f);
        menu.toast.gameObject.SetActive(true);
        menu.toastUntil = Time.unscaledTime + 2.5f;
    }

    private void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        gameObject.AddComponent<GraphicRaycaster>();
        canvasRect = (RectTransform)transform;

        // Fondo invisible: un clic afuera cierra el menú.
        blocker = NewImage("Blocker", transform, new Color(0f, 0f, 0f, 0f));
        var blockerRect = (RectTransform)blocker.transform;
        blockerRect.anchorMin = Vector2.zero;
        blockerRect.anchorMax = Vector2.one;
        blockerRect.offsetMin = blockerRect.offsetMax = Vector2.zero;
        blocker.AddComponent<Button>().onClick.AddListener(Hide);

        var panelObject = NewImage("Panel", blocker.transform, new Color(0.08f, 0.07f, 0.06f, 0.97f));
        panel = (RectTransform)panelObject.transform;
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        var layout = panelObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(8, 8, 8, 8);
        layout.spacing = 4f;
        layout.childControlHeight = layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        var fitter = panelObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        panel.sizeDelta = new Vector2(380f, 0f);
        blocker.SetActive(false);

        var hintObject = NewImage("Hint", transform, new Color(0.08f, 0.07f, 0.06f, 0.95f));
        hintObject.GetComponent<Image>().raycastTarget = false; // no tapa el objeto
        hint = (RectTransform)hintObject.transform;
        hint.anchorMin = hint.anchorMax = new Vector2(0.5f, 0.5f);
        hint.sizeDelta = new Vector2(310f, 70f);
        var hintText = NewText("Text", hint, "Clic izquierdo: ver info\nClic derecho: soltar / enviar", 20f);
        hintText.rectTransform.anchorMin = Vector2.zero;
        hintText.rectTransform.anchorMax = Vector2.one;
        hintText.rectTransform.offsetMin = hintText.rectTransform.offsetMax = Vector2.zero;
        hintObject.SetActive(false);

        toast = NewText("Toast", transform, "", 30f);
        var toastRect = toast.rectTransform;
        toastRect.anchorMin = toastRect.anchorMax = new Vector2(0.5f, 0.2f);
        toastRect.sizeDelta = new Vector2(1000f, 60f);
        toast.gameObject.SetActive(false);
    }

    private void Open(Player player, ItemData item, int quantity)
    {
        for (int i = panel.childCount - 1; i >= 0; i--)
            Destroy(panel.GetChild(i).gameObject);

        int id = ItemDatabase.Instance.GetId(item);
        if (id < 0) return;

        NewText("Title", panel, item.ItemName, 24f).gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;

        var amounts = new List<int> { 1 };
        if (quantity > 1) amounts.Add(quantity);

        foreach (int amount in amounts)
            AddOption($"Soltar {amount}", () => player.RequestDropItem(id, amount));

        foreach (Player other in FindObjectsByType<Player>(FindObjectsSortMode.None))
        {
            if (other == player || !other.IsSpawned) continue;

            ulong targetId = other.NetworkObjectId;
            string label = other.ClassData != null ? other.ClassData.DisplayName : "Compañero";

            foreach (int amount in amounts)
                AddOption($"Enviar {amount} a {label} (J{other.OwnerClientId + 1})",
                          () => player.RequestSendItem(id, amount, targetId));
        }

        blocker.SetActive(true);
        HideHint();

        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            canvasRect, Mouse.current.position.ReadValue(), null, out Vector2 local);

        // Que el panel no se salga de la pantalla.
        LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
        panel.pivot = new Vector2(
            local.x + panel.rect.width > canvasRect.rect.xMax ? 1f : 0f,
            local.y - panel.rect.height < canvasRect.rect.yMin ? 0f : 1f);
        panel.anchoredPosition = local;
    }

    private void AddOption(string label, Action action)
    {
        var option = NewImage("Option", panel, new Color(0.22f, 0.18f, 0.12f, 1f));
        option.AddComponent<LayoutElement>().preferredHeight = 44f;
        option.AddComponent<Button>().onClick.AddListener(() =>
        {
            action();
            Hide();
        });

        var text = NewText("Label", option.transform, label, 22f);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
    }

    private void Update()
    {
        if (hint.gameObject.activeSelf)
            FollowMouse();

        if (toast.gameObject.activeSelf && Time.unscaledTime >= toastUntil)
            toast.gameObject.SetActive(false);
    }

    private static GameObject NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = color;
        return go;
    }

    private static TextMeshProUGUI NewText(string name, Transform parent, string value, float size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var text = go.AddComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }
}
