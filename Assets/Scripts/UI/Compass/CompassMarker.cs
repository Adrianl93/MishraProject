using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

/// <summary>
/// Punto de interes en la brujula. Se agrega a cualquier objeto del mundo (portal, cofre, NPC...).
/// Al desactivar o destruir el objeto, el icono desaparece solo.
/// </summary>
public class CompassMarker : MonoBehaviour
{
    public static readonly List<CompassMarker> All = new List<CompassMarker>();

    [Tooltip("Icono a mostrar. Si queda vacio se dibuja un rombo.")]
    public Sprite icon;
    public Color color = Color.white;
    public float size = 20f;

    [Tooltip("Distancia maxima a la que se ve, en metros. 0 = siempre.")]
    public float maxDistance = 80f;

    [Tooltip("Si esta fuera del campo de la brujula, se queda pegado al borde (util para objetivos).")]
    public bool clampToEdge = false;

    [Header("Lugar a visitar")]
    [Tooltip("Marcar para lugares: se ven en gris hasta que el jugador llega.")]
    public bool isPlace;
    [Tooltip("Radio del area del lugar. Dentro cuenta como visitado y el icono se oculta.")]
    public float visitRadius = 8f;
    [Tooltip("Area rectangular (ancho X, largo Z). Si ambos son mayores a 0, reemplaza al radio.")]
    public Vector2 areaSize = Vector2.zero;
    public Color unvisitedColor = new Color(0.55f, 0.55f, 0.55f, 0.85f);
    public Color visitedColor = new Color(0.95f, 0.82f, 0.5f, 1f);

    // Se recuerda durante la partida, aunque se recargue la escena.
    private static readonly HashSet<string> visitedPlaces = new HashSet<string>();
    private string placeId;

    /// <summary>Permite que un marcador especial se oculte (por ejemplo, un cofre abierto).</summary>
    public virtual bool Hidden => false;

    public bool Visited => visitedPlaces.Contains(placeId);
    public Color CurrentColor => !isPlace ? color : (Visited ? visitedColor : unvisitedColor);

    public void MarkVisited() => visitedPlaces.Add(placeId);

    /// <summary>True si la posicion esta dentro del area del lugar (ignora la altura).</summary>
    public bool Contains(Vector3 position)
    {
        Vector3 offset = position - transform.position;
        offset.y = 0f;

        if (areaSize.x <= 0f || areaSize.y <= 0f)
            return offset.magnitude <= visitRadius;

        Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, transform.eulerAngles.y, 0f)) * offset;
        return Mathf.Abs(local.x) <= areaSize.x * 0.5f && Mathf.Abs(local.z) <= areaSize.y * 0.5f;
    }

    // Dibuja el area en la vista Scene al seleccionar el objeto.
    private void OnDrawGizmosSelected()
    {
        if (!isPlace) return;

        Gizmos.color = Color.yellow;
        Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), Vector3.one);

        if (areaSize.x > 0f && areaSize.y > 0f)
        {
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(areaSize.x, 0.1f, areaSize.y));
        }
        else
        {
            Gizmos.matrix *= Matrix4x4.Scale(new Vector3(1f, 0.01f, 1f));
            Gizmos.DrawWireSphere(Vector3.zero, visitRadius);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        visitedPlaces.Clear();
        SceneManager.sceneLoaded -= ForgetIfDisconnected;
        SceneManager.sceneLoaded += ForgetIfDisconnected;
    }

    // Al volver al menu (sin conexion) la proxima partida empieza de cero.
    private static void ForgetIfDisconnected(Scene scene, LoadSceneMode mode)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            visitedPlaces.Clear();
    }

    private void Awake() => placeId = $"{gameObject.scene.name}/{name}/{Vector3Int.RoundToInt(transform.position)}";

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);
}
