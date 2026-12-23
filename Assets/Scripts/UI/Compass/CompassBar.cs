using System.Collections.Generic;
using UnityEngine;
using TMPro;
using Unity.Netcode;
using UnityEngine.UI;

/// <summary>
/// Brujula horizontal estilo Skyrim, hecha solo con texto (sin arte):
/// N, NE, E, SE, S, SO, O, NO y marcas "|" cada 15 grados que se desplazan
/// segun hacia donde mira la camara del jugador local.
///
/// Montaje: este script va en un objeto con RectMask2D (el "viewport").
/// Dentro va un TMP_Text que sirve de plantilla; el script lo clona para
/// cada letra y marca. El Norte es el eje +Z del mundo (ver Norte Offset).
/// </summary>
public class CompassBar : MonoBehaviour
{
    private static readonly string[] Directions = { "N", "NE", "E", "SE", "S", "SO", "O", "NO" };

    [Header("Referencias")]
    [Tooltip("Objeto con RectMask2D. Puede ser este mismo.")]
    [SerializeField] private RectTransform viewport;
    [Tooltip("Texto TMP hijo del viewport. Se usa como molde y se desactiva.")]
    [SerializeField] private TMP_Text labelTemplate;

    [Header("Ajustes")]
    [Tooltip("Pixeles que se mueve el texto por cada grado de giro. Menos = brujula mas amplia.")]
    [SerializeField] private float pixelsPerDegree = 3f;
    [Tooltip("Pixeles en los bordes donde el texto se desvanece.")]
    [SerializeField] private float edgeFade = 120f;
    [Tooltip("Grados para rotar el Norte si el mapa no esta orientado a +Z.")]
    [SerializeField] private float northOffset = 0f;
    [SerializeField] private bool showTicks = true;

    [Header("Puntos de interes")]
    [Tooltip("Altura de los iconos respecto del centro de la brujula.")]
    [SerializeField] private float markerYOffset = 0f;
    [Tooltip("A esta distancia (o menos) el icono se ve con el tamano maximo.")]
    [SerializeField] private float nearDistance = 5f;
    [Tooltip("A esta distancia (o mas) el icono se ve con el tamano minimo.")]
    [SerializeField] private float farDistance = 60f;
    [SerializeField] private float farScale = 0.7f;
    [SerializeField] private float nearScale = 1.5f;

    private readonly Dictionary<CompassMarker, Image> markerIcons = new Dictionary<CompassMarker, Image>();
    private readonly List<CompassMarker> removed = new List<CompassMarker>();

    private class Item
    {
        public RectTransform rect;
        public TMP_Text text;
        public float angle;
        public float baseAlpha;
    }

    private readonly List<Item> items = new List<Item>();
    private Camera cam;

    private void Awake()
    {
        if (viewport == null) viewport = transform as RectTransform;
        Build();
    }

    private void Build()
    {
        if (labelTemplate == null || viewport == null)
        {
            Debug.LogWarning("[Brujula] Falta asignar Viewport o Label Template.", this);
            return;
        }

        var theme = UITheme.Current;

        Color north = theme != null ? theme.accent : labelTemplate.color;
        Color cardinal = theme != null ? theme.textAccent : labelTemplate.color;
        Color minor = theme != null ? theme.textMuted : labelTemplate.color;
        Color tick = minor;
        tick.a *= 0.6f;

        labelTemplate.gameObject.SetActive(false);

        for (int i = 0; i < Directions.Length; i++)
        {
            bool isCardinal = i % 2 == 0;
            Color color = i == 0 ? north : (isCardinal ? cardinal : minor);
            AddItem(Directions[i], i * 45f, isCardinal ? 1f : 0.7f, color);
        }

        if (showTicks)
        {
            for (int a = 0; a < 360; a += 15)
            {
                if (a % 45 == 0) continue;     // ahi ya hay una letra
                AddItem("|", a, 0.5f, tick);
            }
        }
    }

    private void AddItem(string text, float angle, float sizeScale, Color color)
    {
        // El clon nace inactivo (la plantilla esta desactivada). Si trae ThemedText,
        // aplicamos el estilo UNA vez y lo quitamos: si se quedara, cada vez que el
        // HUD se reactiva (al cerrar el inventario) su OnEnable volveria a pisar
        // el color y el tamano que fija esta brujula por letra.
        var label = Instantiate(labelTemplate, viewport);
        var themed = label.GetComponent<ThemedText>();
        if (themed != null)
        {
            themed.Apply();
            DestroyImmediate(themed);
        }
        label.gameObject.SetActive(true);

        label.text = text;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.fontSize *= sizeScale;
        label.color = color;

        var rect = label.rectTransform;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        // La plantilla puede venir con anclas estiradas (sizeDelta negativo) y al
        // pasar a anclas centradas el ancho queda <= 0, lo que parte "NO" en dos lineas.
        rect.sizeDelta = new Vector2(Mathf.Max(rect.sizeDelta.x, 20f), rect.sizeDelta.y);

        items.Add(new Item
        {
            rect = rect,
            text = label,
            angle = angle,
            baseAlpha = color.a
        });
    }

    private void LateUpdate()
    {
        if (items.Count == 0) return;

        if (cam == null)
        {
            cam = Camera.main;
            if (cam == null) return;
        }

        float heading = GetHeading();
        float half = viewport.rect.width * 0.5f;

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];

            float delta = Mathf.DeltaAngle(heading, item.angle);
            float x = delta * pixelsPerDegree;

            item.rect.anchoredPosition = new Vector2(x, item.rect.anchoredPosition.y);

            float edge = edgeFade <= 0f
                ? 1f
                : Mathf.Clamp01((half - Mathf.Abs(x)) / edgeFade);

            item.text.alpha = item.baseAlpha * edge;
        }

        UpdateMarkers(heading, half);
    }

    private void UpdateMarkers(float heading, float half)
    {
        // Borrar los iconos de marcadores que ya no existen.
        removed.Clear();
        foreach (var marker in markerIcons.Keys)
            if (marker == null || !marker.isActiveAndEnabled) removed.Add(marker);

        foreach (var marker in removed)
        {
            if (markerIcons[marker] != null) Destroy(markerIcons[marker].gameObject);
            markerIcons.Remove(marker);
        }

        var nm = NetworkManager.Singleton;
        var player = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;

        foreach (var marker in CompassMarker.All)
        {
            bool isOwn = player != null && marker.transform.IsChildOf(player.transform);
            bool insideArea = marker.isPlace && player != null && marker.Contains(player.transform.position);
            if (insideArea) marker.MarkVisited();

            if (!markerIcons.TryGetValue(marker, out var image))
                markerIcons[marker] = image = CreateIcon(marker);

            Vector3 dir = marker.transform.position - cam.transform.position;
            dir.y = 0f;

            float angle = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg + northOffset;
            float x = Mathf.DeltaAngle(heading, angle) * pixelsPerDegree;
            // La distancia se mide desde el personaje; la direccion, desde la camara.
            Vector3 toMarker = marker.transform.position - (player != null ? player.transform.position : cam.transform.position);
            toMarker.y = 0f;
            float distance = toMarker.magnitude;

            float scale = Mathf.Lerp(nearScale, farScale, Mathf.InverseLerp(nearDistance, farDistance, distance));
            float limit = Mathf.Max(0f, half - marker.size * scale);

            bool inRange = marker.maxDistance <= 0f || distance <= marker.maxDistance;
            bool visible = !marker.Hidden && !isOwn && !insideArea && inRange && (marker.clampToEdge || Mathf.Abs(x) <= half);
            image.enabled = visible;
            if (!visible) continue;

            if (marker.clampToEdge) x = Mathf.Clamp(x, -limit, limit);
            image.rectTransform.anchoredPosition = new Vector2(x, markerYOffset);
            image.rectTransform.localScale = Vector3.one * scale;

            Color color = marker.CurrentColor;
            if (!marker.clampToEdge && edgeFade > 0f)
                color.a *= Mathf.Clamp01((half - Mathf.Abs(x)) / edgeFade);
            image.color = color;
        }
    }

    private Image CreateIcon(CompassMarker marker)
    {
        var go = new GameObject("Marker " + marker.name, typeof(RectTransform), typeof(Image));
        go.layer = viewport.gameObject.layer;

        var image = go.GetComponent<Image>();
        image.sprite = marker.icon;
        image.preserveAspect = true;
        image.raycastTarget = false;

        var rect = image.rectTransform;
        rect.SetParent(viewport, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);

        if (marker.icon != null)
        {
            rect.sizeDelta = Vector2.one * marker.size;
        }
        else
        {
            rect.sizeDelta = Vector2.one * (marker.size * 0.6f);
            rect.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }

        return image;
    }

    /// <summary>Rumbo de la camara en grados (0 = Norte, 90 = Este).</summary>
    private float GetHeading()
    {
        Vector3 f = cam.transform.forward;
        f.y = 0f;

        float yaw = f.sqrMagnitude < 0.0001f
            ? cam.transform.eulerAngles.y
            : Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;

        return Mathf.Repeat(yaw + northOffset, 360f);
    }
}