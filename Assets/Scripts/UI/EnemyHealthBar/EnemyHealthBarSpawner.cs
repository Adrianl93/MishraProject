
using UnityEngine;
using Unity.Netcode;

/// <summary>
/// Crea la barra de vida flotante como hija del enemigo.
/// Cada cliente crea su propia representación visual.
/// </summary>
public class EnemyHealthBarSpawner : NetworkBehaviour
{
    [Header("Bar Position")]
    [SerializeField]
    private Vector2 barOffset = Vector2.zero;

    [Header("Bar Size")]
    [Tooltip("Ancho de la barra. 0 = automático (130 normal, 260 jefe).")]
    [SerializeField, Range(0f, 400f)]
    private float barWidth = 0f;

    private EnemyOverheadBar instance;

    public override void OnNetworkSpawn()
    {
        if (!IsClient)
            return;

        CharacterStatsSyncController sync =
            GetComponent<CharacterStatsSyncController>();

        if (sync == null)
        {
            Debug.LogError(
                $"[{name}] Falta CharacterStatsSyncController");
            return;
        }

        instance = EnemyOverheadBar.Create(
            sync,
            transform,
            barOffset,
            barWidth
        );
    }

    public override void OnNetworkDespawn()
    {
        DestroyBar();
    }

    public override void OnDestroy()
    {
        DestroyBar();
        base.OnDestroy();
    }

#if UNITY_EDITOR
    // Vista previa en la ventana Scene (sin dar Play).
    private void OnDrawGizmos()
    {
        Camera view = Camera.current;
        if (Application.isPlaying || view == null) return;

        bool boss = GetComponent<DemiGodAIController>() != null;
        float width = barWidth > 0f
            ? barWidth
            : (boss ? EnemyOverheadBar.BossWidth : EnemyOverheadBar.NormalWidth);

        // Tamaño que tiene en el juego con la cámara a unos 9 metros.
        float unit = EnemyOverheadBar.PixelsToMeters * (boss ? 1.2f : 1f);

        Vector3 right = view.transform.right;
        Vector3 up = view.transform.up;
        Vector3 bottom = transform.position
                       + Vector3.up * EnemyOverheadBar.MeasureHeight(transform)
                       + right * barOffset.x
                       + up * barOffset.y;

        Vector3 half = right * (width * unit * 0.5f);
        Vector3 top = up * (EnemyOverheadBar.BarHeight * unit);

        UnityEditor.Handles.DrawSolidRectangleWithOutline(
            new[] { bottom - half, bottom - half + top, bottom + half + top, bottom + half },
            new Color(0.7f, 0.15f, 0.18f, 0.9f),
            new Color(0.66f, 0.47f, 0.23f, 1f));
    }
#endif

    private void DestroyBar()
    {
        if (instance != null)
        {
            Destroy(instance.gameObject);
            instance = null;
        }
    }
}
