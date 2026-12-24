using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>Flash (en cada cliente) y retroceso corto (en el servidor) al recibir un golpe.</summary>
public class HitReaction : MonoBehaviour
{
    // Valores para ajustar la sensación del golpe.
    private const float FlashSeconds = 0.1f;
    private const float FlashBrightness = 2f;
    private const float LightDistance = 0.25f;
    private const float HeavyDistance = 0.5f;
    private const float KnockbackSeconds = 0.14f;
    private const float KnockbackCooldown = 0.35f; // evita que daño repetido arrastre al objetivo

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int LegacyColor = Shader.PropertyToID("_Color");

    private Renderer[] renderers;
    private MaterialPropertyBlock[][] saved;
    private Coroutine flashRoutine;
    private float nextKnockbackTime;

    public static HitReaction For(Component target)
        => target.TryGetComponent(out HitReaction reaction)
            ? reaction
            : target.gameObject.AddComponent<HitReaction>();

    public void Flash(bool heavy)
    {
        if (flashRoutine != null)
        {
            StopCoroutine(flashRoutine);
            Restore();
        }
        flashRoutine = StartCoroutine(FlashRoutine(heavy));
    }

    private IEnumerator FlashRoutine(bool heavy)
    {
        renderers = GetComponentsInChildren<Renderer>();
        saved = new MaterialPropertyBlock[renderers.Length][];
        var block = new MaterialPropertyBlock();
        float brightness = heavy ? FlashBrightness * 1.3f : FlashBrightness;

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (!(r is SkinnedMeshRenderer || r is MeshRenderer) || r.GetComponent<TMPro.TMP_Text>() != null)
                continue;

            Material[] materials = r.sharedMaterials;
            saved[i] = new MaterialPropertyBlock[materials.Length];

            for (int m = 0; m < materials.Length; m++)
            {
                Material material = materials[m];
                if (material == null) continue;

                int property = material.HasProperty(BaseColor) ? BaseColor
                             : material.HasProperty(LegacyColor) ? LegacyColor : 0;
                if (property == 0) continue;

                saved[i][m] = new MaterialPropertyBlock();
                r.GetPropertyBlock(saved[i][m], m);

                Color color = material.GetColor(property);
                var flash = new Color(
                    color.r * brightness + 0.35f,
                    color.g * brightness + 0.15f,
                    color.b * brightness + 0.15f,
                    color.a);

                r.GetPropertyBlock(block, m);
                block.SetColor(property, flash);
                r.SetPropertyBlock(block, m);
            }
        }

        yield return new WaitForSeconds(FlashSeconds);
        Restore();
        flashRoutine = null;
    }

    private void Restore()
    {
        if (renderers == null) return;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null || saved[i] == null) continue;
            for (int m = 0; m < saved[i].Length; m++)
                if (saved[i][m] != null)
                    renderers[i].SetPropertyBlock(saved[i][m].isEmpty ? null : saved[i][m], m);
        }
        renderers = null;
    }

    private void OnDisable()
    {
        Restore();
        flashRoutine = null;
    }

    /// <summary>Solo servidor: el movimiento llega a los clientes por la red.</summary>
    public void Knockback(Vector3 from, bool heavy, float multiplier)
    {
        if (multiplier <= 0f || Time.time < nextKnockbackTime) return;

        Vector3 direction = transform.position - from;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f) return;
        direction.Normalize();

        nextKnockbackTime = Time.time + KnockbackCooldown;
        float distance = (heavy ? HeavyDistance : LightDistance) * multiplier;

        if (TryGetComponent(out MovementController movement))
            movement.ApplyKnockback(direction, distance, KnockbackSeconds);
        else if (TryGetComponent(out NavMeshAgent agent))
            StartCoroutine(PushAgent(agent, direction, distance));
    }

    private IEnumerator PushAgent(NavMeshAgent agent, Vector3 direction, float distance)
    {
        float elapsed = 0f;
        while (elapsed < KnockbackSeconds && agent != null && agent.enabled && agent.isOnNavMesh)
        {
            float step = Mathf.Min(Time.deltaTime, KnockbackSeconds - elapsed);
            agent.Move(direction * (distance * step / KnockbackSeconds));
            elapsed += step;
            yield return null;
        }
    }
}
