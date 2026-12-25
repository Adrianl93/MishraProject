using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Detecta en qué zona está el jugador local y muestra el cartel.</summary>
public class AreaBanner : MonoBehaviour
{
    private const float FadeIn = 0.6f;
    private const float Hold = 2.5f;
    private const float FadeOut = 1.2f;
    private const float ExitMargin = 2f;    // evita parpadeos en el borde
    private const float RepeatDelay = 20f;  // no repetir enseguida el mismo cartel

    private static AreaBanner instance;

    private CanvasGroup group;
    private TextMeshProUGUI label;
    private AreaZone current, lastShown;
    private float lastShownTime;
    private float shownAt = -100f;
    private float nextCheck;

    public static void Ensure()
    {
        if (instance != null || !Application.isPlaying) return;
        instance = new GameObject("AreaBanner").AddComponent<AreaBanner>();
        instance.Build();
    }

    private void Update()
    {
        Animate();

        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 0.25f;

        NetworkManager network = NetworkManager.Singleton;
        NetworkObject player = network != null && network.IsListening ? network.LocalClient?.PlayerObject : null;
        if (player == null) return;

        AreaZone zone = FindZone(player.transform.position);
        if (zone == current) return;
        current = zone;

        if (zone == null || (zone == lastShown && Time.unscaledTime - lastShownTime < RepeatDelay))
            return;

        lastShown = zone;
        lastShownTime = shownAt = Time.unscaledTime;
        label.text = zone.DisplayName;
    }

    // Si hay zonas una dentro de otra, gana la más chica.
    private AreaZone FindZone(Vector3 position)
    {
        AreaZone best = null;
        foreach (AreaZone zone in AreaZone.All)
        {
            float margin = zone == current ? ExitMargin : 0f;
            if (zone.Contains(position, margin) && (best == null || zone.Volume < best.Volume))
                best = zone;
        }
        return best;
    }

    private void Animate()
    {
        float t = Time.unscaledTime - shownAt;
        group.alpha = t < FadeIn ? t / FadeIn
                    : t < FadeIn + Hold ? 1f
                    : Mathf.Clamp01(1f - (t - FadeIn - Hold) / FadeOut);
    }

    private void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 15;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;

        var go = new GameObject("Name", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        label = go.AddComponent<TextMeshProUGUI>();
        label.fontSize = 60f;
        label.fontStyle = FontStyles.SmallCaps | FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.color = UITheme.Current != null ? UITheme.Current.textAccent : Color.white;
        label.raycastTarget = false;

        label.outlineWidth = 0.2f; // para que se lea sobre fondos claros
        label.outlineColor = new Color32(0, 0, 0, 220);

        var rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.76f);
        rect.sizeDelta = new Vector2(1400f, 100f);
    }
}
