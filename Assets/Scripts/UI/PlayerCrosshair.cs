
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gestiona la mira visual del jugador local.
/// Intenta mostrar un prefab UI y, si no es valido,
/// dibuja una mira basica centrada en la pantalla.
/// El apuntado se calcula desde el centro de la c�mara.
/// El offset modifica unicamente la posicion visual de la mira.
/// </summary>
public class PlayerCrosshair : NetworkBehaviour
{
    [Header("Crosshair Prefab")]
    [SerializeField] private GameObject crosshairPrefab;

    [Header("Visual Offset")]
    [Tooltip("Desplazamiento visual de la mira en pixeles. " +
             "X positivo mueve a la derecha e Y positivo hacia arriba.")]
    [SerializeField] private Vector2 visualOffset = Vector2.zero;

    [Header("Fallback Crosshair")]
    [SerializeField, Min(1f)] private float lineLength = 7f;
    [SerializeField, Min(1f)] private float lineThickness = 2f;
    [SerializeField, Min(0f)] private float centerGap = 4f;
    [SerializeField] private Color crosshairColor = Color.white;
    [SerializeField] private bool drawCenterDot = true;

    private GameObject crosshairInstance;
    private Image crosshairImage;
    private Texture2D fallbackTexture;
    private bool useFallback;
    private PlayerInputController inputController;
    private PlayerCombatController combatController;

    // ---- Hit marker (la X que aparece al golpear) ----
    private const float HitMarkerDuration = 0.28f;
    private const float DeniedFlashDuration = 0.45f;
    private float hitMarkerTimer;
    private Color hitMarkerColor = Color.white;

    /// <summary>Lo dispara HitFeedback en el cliente de quien golpeo: (mato, critico).</summary>
    public static event System.Action<bool, bool> OnLocalHit;

    public static void RaiseLocalHit(bool killed, bool crit)
    {
        OnLocalHit?.Invoke(killed, crit);
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (!IsOwner)
            return;

        inputController = GetComponent<PlayerInputController>();
        combatController = GetComponent<PlayerCombatController>();

        OnLocalHit += HandleLocalHit;
        EnsureTexture();

        InitializeCrosshair();
    }

    private void InitializeCrosshair()
    {
        useFallback = false;

        // Intentar crear la mira a partir del prefab.
        if (crosshairPrefab != null)
        {
            Canvas canvas = FindFirstObjectByType<Canvas>();

            if (canvas != null)
            {
                crosshairInstance = Instantiate(
                    crosshairPrefab,
                    canvas.transform,
                    false);

                crosshairImage =
                    crosshairInstance.GetComponent<Image>();

                // El prefab necesita un Image con un Sprite valido.
                if (crosshairImage != null &&
                    crosshairImage.sprite != null)
                {
                    RectTransform rectTransform =
                        crosshairImage.rectTransform;

                    rectTransform.anchorMin =
                        new Vector2(0.5f, 0.5f);

                    rectTransform.anchorMax =
                        new Vector2(0.5f, 0.5f);

                    rectTransform.pivot =
                        new Vector2(0.5f, 0.5f);

                    // El offset modifica solamente la posici�n visual.
                    rectTransform.anchoredPosition = visualOffset;

                    crosshairImage.enabled = true;
                    crosshairImage.raycastTarget = false;

                    Debug.Log(
                        "[PlayerCrosshair] Prefab de mira inicializado.");

                    return;
                }

                Debug.LogWarning(
                    "[PlayerCrosshair] El prefab no contiene un " +
                    "Image con Sprite v�lido. Se utilizar� la mira b�sica.");

                Destroy(crosshairInstance);
                crosshairInstance = null;
                crosshairImage = null;
            }
            else
            {
                Debug.LogWarning(
                    "[PlayerCrosshair] No se encontr� un Canvas. " +
                    "Se utilizar� la mira b�sica.");
            }
        }
        else
        {
            Debug.LogWarning(
                "[PlayerCrosshair] No hay prefab asignado. " +
                "Se utilizar� la mira b�sica.");
        }

        InitializeFallback();
    }

    private void InitializeFallback()
    {
        useFallback = true;
        EnsureTexture();
    }

    // La textura 1x1 tambien la usan el hit marker y la barra de carga (aunque la mira sea un prefab).
    private void EnsureTexture()
    {
        if (fallbackTexture != null)
            return;

        fallbackTexture = new Texture2D(
            1,
            1,
            TextureFormat.RGBA32,
            false);

        fallbackTexture.SetPixel(0, 0, Color.white);
        fallbackTexture.Apply();
        fallbackTexture.hideFlags = HideFlags.HideAndDontSave;
    }

    private void HandleLocalHit(bool killed, bool crit)
    {
        hitMarkerTimer = HitMarkerDuration;

        hitMarkerColor = killed
            ? new Color(1f, 0.25f, 0.2f, 1f)
            : (crit ? new Color(1f, 0.85f, 0.15f, 1f) : Color.white);
    }

    /// <summary>
    /// La mira se oculta cuando hay un menu abierto (inventario, pausa, misiones, mejoras...):
    /// en esos casos el input del jugador esta bloqueado y el cursor liberado.
    /// OnGUI se dibuja SIEMPRE por encima de cualquier Canvas, por eso hay que ocultarla a mano.
    /// </summary>
    private bool ShouldHide()
    {
        if (Cursor.lockState != CursorLockMode.Locked)
            return true;

        return inputController != null && inputController.IsInputBlocked;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint)
            return;

        if (!IsSpawned ||
            !IsOwner ||
            fallbackTexture == null ||
            ShouldHide())
        {
            return;
        }

        // OnGUI utiliza coordenadas con Y creciendo hacia abajo.
        // Por eso se resta el offset vertical positivo.
        float centerX =
            Screen.width * 0.5f + visualOffset.x;

        float centerY =
            Screen.height * 0.5f - visualOffset.y;

        if (useFallback)
        {
            // Contorno negro para mantener el contraste.
            DrawCrosshair(
                centerX,
                centerY,
                Color.black,
                lineThickness + 2f,
                lineLength + 2f,
                centerGap);

            DrawCrosshair(
                centerX,
                centerY,
                crosshairColor,
                lineThickness,
                lineLength,
                centerGap);

            if (drawCenterDot)
            {
                DrawRect(
                    centerX - 1f,
                    centerY - 1f,
                    2f,
                    2f,
                    Color.black);

                DrawRect(
                    centerX,
                    centerY,
                    1f,
                    1f,
                    crosshairColor);
            }
        }

        // Estos dos se dibujan siempre, sea la mira un prefab o la basica.
        DrawHitMarker(centerX, centerY);
        DrawChargeBar(centerX, centerY);
    }

    /// <summary>X que se abre y se desvanece al golpear (blanca, amarilla si es critico, roja si mata).</summary>
    private void DrawHitMarker(float cx, float cy)
    {
        if (hitMarkerTimer <= 0f)
            return;

        float a = Mathf.Clamp01(hitMarkerTimer / HitMarkerDuration);
        float gap = 7f + (1f - a) * 5f;

        Color color = hitMarkerColor;
        color.a = a;

        Matrix4x4 previous = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, new Vector2(cx, cy));

        DrawCrosshair(cx, cy, new Color(0f, 0f, 0f, a), 4f, 10f, gap);
        DrawCrosshair(cx, cy, color, 2f, 8f, gap);

        GUI.matrix = previous;
    }

    /// <summary>
    /// Barra bajo la mira: cuanto falta para que el click sostenido sea ataque pesado.
    /// En ROJO (pulsando) y con cartel "SIN STAMINA / SIN MANA" si no alcanza el recurso para pagarlo;
    /// al llegar al final sin recursos, destella en rojo.
    /// </summary>
    private void DrawChargeBar(float cx, float cy)
    {
        if (combatController == null)
            return;

        float progress = combatController.HeavyChargeProgress;
        float sinceDenied = Time.time - combatController.LastHeavyDeniedTime;
        bool denied = sinceDenied >= 0f && sinceDenied < DeniedFlashDuration;

        // No aparece en un click rapido, solo cuando de verdad estas cargando (o justo tras un rechazo).
        if (progress <= 0.12f && !denied)
            return;

        bool canAfford = combatController.CanAffordHeavy;

        const float width = 60f;
        const float height = 5f;

        float x = cx - width * 0.5f;
        float y = cy + 28f;

        Color fill;
        float fillAmount = progress;

        if (denied)
        {
            // Destello: barra llena en rojo que se desvanece.
            fillAmount = 1f;
            fill = new Color(1f, 0.15f, 0.15f, 1f - sinceDenied / DeniedFlashDuration);
        }
        else if (!canAfford)
        {
            // Cargando pero no alcanza: rojo con pulso suave.
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.time * 12f);
            fill = new Color(0.95f, 0.15f, 0.15f, pulse);
        }
        else
        {
            fill = Color.Lerp(Color.white, new Color(1f, 0.55f, 0.1f, 1f), progress);
        }

        DrawRect(x - 1f, y - 1f, width + 2f, height + 2f, new Color(0f, 0f, 0f, 0.7f));
        DrawRect(x, y, width * fillAmount, height, fill);

        if (!canAfford)
            DrawWarningText("SIN " + combatController.HeavyResourceLabel, cx, y + height + 3f, denied ? fill.a : 1f);
    }

    private GUIStyle warningStyle;

    private void DrawWarningText(string text, float cx, float y, float alpha)
    {
        text = Loc.T(text); // IMGUI no pasa por TextMeshPro

        if (warningStyle == null)
        {
            warningStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperCenter,
                fontSize = 11,
                fontStyle = FontStyle.Bold
            };

            warningStyle.normal.textColor = Color.white;
        }

        Rect rect = new Rect(cx - 80f, y, 160f, 18f);
        Color previous = GUI.color;

        GUI.color = new Color(0f, 0f, 0f, alpha);
        GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, warningStyle);

        GUI.color = new Color(1f, 0.3f, 0.3f, alpha);
        GUI.Label(rect, text, warningStyle);

        GUI.color = previous;
    }

    private void DrawCrosshair(
        float x,
        float y,
        Color color,
        float thickness,
        float length,
        float gap)
    {
        DrawRect(
            x - length - gap,
            y - thickness * 0.5f,
            length,
            thickness,
            color);

        DrawRect(
            x + gap,
            y - thickness * 0.5f,
            length,
            thickness,
            color);

        DrawRect(
            x - thickness * 0.5f,
            y - length - gap,
            thickness,
            length,
            color);

        DrawRect(
            x - thickness * 0.5f,
            y + gap,
            thickness,
            length,
            color);
    }

    private void DrawRect(
        float x,
        float y,
        float width,
        float height,
        Color color)
    {
        Color previousColor = GUI.color;
        GUI.color = color;

        GUI.DrawTexture(
            new Rect(x, y, width, height),
            fallbackTexture);

        GUI.color = previousColor;
    }

    private void Update()
    {
        if (hitMarkerTimer > 0f)
            hitMarkerTimer -= Time.unscaledDeltaTime;

        // Mira basada en prefab (Canvas): se oculta igual que la basica.
        if (IsOwner && crosshairImage != null)
            crosshairImage.enabled = !ShouldHide();
    }

    public override void OnNetworkDespawn()
    {
        OnLocalHit -= HandleLocalHit;

        if (crosshairInstance != null)
        {
            Destroy(crosshairInstance);
            crosshairInstance = null;
        }

        crosshairImage = null;
        useFallback = false;

        if (fallbackTexture != null)
        {
            Destroy(fallbackTexture);
            fallbackTexture = null;
        }

        base.OnNetworkDespawn();
    }
}
