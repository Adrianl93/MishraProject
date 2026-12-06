using TMPro;
using UnityEngine;

/// <summary>
/// Numero de dano flotante (TextMeshPro 3D). Lo crea y recicla HitFeedback.
/// </summary>
public class FloatingDamageNumber : MonoBehaviour
{
    private TextMeshPro text;
    private Color baseColor;
    private Color outlineColor;
    private Vector3 velocity;
    private float age;
    private float lifetime;
    private float baseScale;

    public System.Action<FloatingDamageNumber> OnFinished;

    private void Awake()
    {
        text = gameObject.AddComponent<TextMeshPro>();
        text.alignment = TextAlignmentOptions.Center;
        text.fontStyle = FontStyles.Bold;
        text.sortingOrder = 200;
        text.outlineWidth = 0.32f;                       // grosor del contorno (0 = sin contorno)
        text.outlineColor = new Color32(0, 0, 0, 255);
        text.raycastTarget = false;
    }

    public void Begin(Vector3 position, string value, Color color, Color outline, float size, float seconds)
    {
        transform.position = position;
        transform.localScale = Vector3.one;

        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.outlineColor = outline;

        baseColor = color;
        outlineColor = outline;
        baseScale = 1f;
        age = 0f;
        lifetime = Mathf.Max(0.2f, seconds);
        velocity = new Vector3(Random.Range(-0.5f, 0.5f), 1.8f, Random.Range(-0.2f, 0.2f));

        gameObject.SetActive(true);
    }

    private void LateUpdate()
    {
        age += Time.deltaTime;

        if (age >= lifetime)
        {
            OnFinished?.Invoke(this);
            return;
        }

        float t = age / lifetime;

        // Sube frenando.
        velocity.y = Mathf.Max(0.3f, velocity.y - 3.5f * Time.deltaTime);
        transform.position += velocity * Time.deltaTime;

        // Se desvanece en el ultimo tramo.
        float alpha = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
        text.color = new Color(baseColor.r, baseColor.g, baseColor.b, alpha);

        // El contorno tambien se desvanece (si no, queda una sombra negra cuando el numero ya se apago).
        text.outlineColor = new Color(outlineColor.r, outlineColor.g, outlineColor.b, alpha);

        Camera cam = Camera.main;

        if (cam != null)
        {
            transform.rotation = cam.transform.rotation;

            // Misma legibilidad a cualquier distancia, con un pequeno "pop" al aparecer.
            float distance = Vector3.Distance(cam.transform.position, transform.position);
            float pop = t < 0.12f ? Mathf.Lerp(0.6f, 1.25f, t / 0.12f) : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((t - 0.12f) * 4f));

            transform.localScale = Vector3.one * (Mathf.Clamp(distance * 0.07f, 0.8f, 3f) * pop * baseScale);
        }
    }
}
