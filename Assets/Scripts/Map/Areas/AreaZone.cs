using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Zona con nombre. Al entrar, el jugador local ve un cartel unos segundos.
/// Puede ser redonda (radio) o cuadrada (ancho y largo, girable en Y). La escala no influye.
/// </summary>
public class AreaZone : MonoBehaviour
{
    public enum ZoneShape { Circle, Box }

    [Header("Nombre")]
    [SerializeField] private string zoneName = "Nueva zona";
    [Tooltip("Opcional. Si está vacío se usa el nombre de arriba.")]
    [SerializeField] private string englishName = "";

    [Header("Tamaño (metros)")]
    [SerializeField] private ZoneShape shape = ZoneShape.Circle;
    [SerializeField, Min(1f)] private float radius = 20f;
    [Tooltip("Ancho (eje X) de la zona cuadrada.")]
    [SerializeField, Min(1f)] private float width = 30f;
    [Tooltip("Largo (eje Z) de la zona cuadrada.")]
    [SerializeField, Min(1f)] private float length = 30f;
    [Tooltip("Alto total, centrado en el objeto.")]
    [SerializeField, Min(1f)] private float height = 20f;

    [Header("Gizmo")]
    [SerializeField] private Color gizmoColor = new Color(0.3f, 0.8f, 1f, 1f);

    public static readonly List<AreaZone> All = new();

    public string DisplayName =>
        Loc.IsEnglish && !string.IsNullOrWhiteSpace(englishName) ? englishName : zoneName;

    public float Volume => height * (shape == ZoneShape.Circle
        ? Mathf.PI * radius * radius
        : width * length);

    public bool Contains(Vector3 position, float margin = 0f)
    {
        Vector3 offset = position - transform.position;
        if (Mathf.Abs(offset.y) > height * 0.5f + margin) return false;

        if (shape == ZoneShape.Circle)
        {
            float reach = radius + margin;
            return offset.x * offset.x + offset.z * offset.z <= reach * reach;
        }

        // Cuadrada: solo se tiene en cuenta el giro sobre el eje Y.
        Vector3 local = Quaternion.Inverse(Yaw) * offset;
        return Mathf.Abs(local.x) <= width * 0.5f + margin
            && Mathf.Abs(local.z) <= length * 0.5f + margin;
    }

    private Quaternion Yaw => Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

    private void OnEnable()
    {
        All.Add(this);
        AreaBanner.Ensure();
    }

    private void OnDisable() => All.Remove(this);

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        Vector3 half = Vector3.up * (height * 0.5f);
        Vector3 center = transform.position;

        if (shape == ZoneShape.Box)
        {
            var size = new Vector3(width, height, length);
            Gizmos.matrix = Matrix4x4.TRS(center, Yaw, Vector3.one);
            Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 0.08f);
            Gizmos.DrawCube(Vector3.zero, size);
            Gizmos.color = gizmoColor;
            Gizmos.DrawWireCube(Vector3.zero, size);
            Gizmos.matrix = Matrix4x4.identity;

            UnityEditor.Handles.Label(center, zoneName);
            return;
        }

        UnityEditor.Handles.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 0.08f);
        UnityEditor.Handles.DrawSolidDisc(center, Vector3.up, radius);

        UnityEditor.Handles.color = gizmoColor;
        UnityEditor.Handles.DrawWireDisc(center, Vector3.up, radius);
        UnityEditor.Handles.DrawWireDisc(center + half, Vector3.up, radius);
        UnityEditor.Handles.DrawWireDisc(center - half, Vector3.up, radius);

        foreach (Vector3 side in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
            UnityEditor.Handles.DrawLine(center + side * radius - half, center + side * radius + half);

        UnityEditor.Handles.Label(center, zoneName);
    }

    [UnityEditor.MenuItem("GameObject/Mishra/Zona con nombre", false, 10)]
    private static void CreateZone()
    {
        var go = new GameObject("Zona", typeof(AreaZone));
        var view = UnityEditor.SceneView.lastActiveSceneView;
        if (view != null) go.transform.position = view.pivot;

        UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Crear zona");
        UnityEditor.Selection.activeGameObject = go;
    }
#endif
}
