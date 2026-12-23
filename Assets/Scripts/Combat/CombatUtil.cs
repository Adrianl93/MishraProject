using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Busqueda y validacion de blancos melee, compartida por el jugador (PlayerCombatController)
/// y los enemigos (CombatController).
/// </summary>
public static class CombatUtil
{
    // Se acorta un poco el rayo para no chocar con el propio collider del blanco.
    private const float LineOfSightEndTolerance = 0.3f;

    private static readonly RaycastHit[] losBuffer = new RaycastHit[24];

    /// <summary>
    /// false si hay geometria solida (pared, terreno, roca) entre los dos puntos.
    /// Los personajes, drops y proyectiles no bloquean.
    /// </summary>
    public static bool HasLineOfSight(Vector3 origin, Vector3 targetPoint)
    {
        Vector3 delta = targetPoint - origin;
        float fullDistance = delta.magnitude;
        float distance = fullDistance - LineOfSightEndTolerance;

        if (distance <= 0.05f)
            return true;

        int count = Physics.RaycastNonAlloc(
            origin,
            delta / fullDistance,
            losBuffer,
            distance,
            ~0,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider col = losBuffer[i].collider;

            if (col.GetComponentInParent<Character>() != null) continue;
            if (col.GetComponentInParent<ItemPickup>() != null) continue;
            if (col.GetComponentInParent<NetworkProjectile>() != null) continue;

            return false;
        }

        return true;
    }

    /// <summary>Angulo en el plano horizontal (mirar un poco arriba/abajo no saca blancos del golpe).</summary>
    public static float HorizontalAngle(Vector3 forward, Vector3 toTarget)
    {
        forward.y = 0f;
        toTarget.y = 0f;

        if (forward.sqrMagnitude < 0.0001f || toTarget.sqrMagnitude < 0.0001f)
            return 0f;

        return Vector3.Angle(forward, toTarget);
    }

    /// <summary>
    /// Blancos melee dentro de un arco frontal, ordenados de mejor a peor (mas centrados y cercanos primero).
    /// - La distancia se mide al punto mas cercano del collider: enemigos grandes y pegados cuentan.
    /// - No usa SphereCast (no detecta colliders que ya solapan la esfera, y fallaba a quemarropa).
    /// - Comprueba que no haya una pared en el medio.
    /// </summary>
    public static List<Character> FindMeleeTargets(
        Character attacker,
        Vector3 origin,
        Vector3 aimDirection,
        float range,
        float coneAngle,
        LayerMask mask,
        int maxTargets)
    {
        var result = new List<Character>();

        if (attacker == null || range <= 0f || maxTargets <= 0)
            return result;

        Collider[] hits = Physics.OverlapSphere(
            origin,
            range + 2f,
            CombatRules.AttackMask(attacker, mask),
            QueryTriggerInteraction.Collide);

        var scores = new Dictionary<Character, float>();

        foreach (Collider hit in hits)
        {
            Character candidate = hit.GetComponentInParent<Character>();

            if (candidate == null ||
                candidate == attacker ||
                candidate.GetStats() == null ||
                candidate.GetStats().CurrentHealth <= 0f)
            {
                continue;
            }

            if (!CombatRules.CanDamage(attacker, candidate))
                continue;

            Vector3 closest = hit.bounds.ClosestPoint(origin);
            Vector3 toTarget = closest - origin;
            float distance = toTarget.magnitude;

            if (distance > range)
                continue;

            // Pegado al jugador (el origen esta dentro del collider): siempre dentro del arco.
            float angle = distance < 0.01f
                ? 0f
                : HorizontalAngle(aimDirection, toTarget);

            if (angle > coneAngle)
                continue;

            if (!HasLineOfSight(origin, candidate.transform.position + Vector3.up))
                continue;

            float score = angle * 2f + distance;

            if (!scores.TryGetValue(candidate, out float previous) || score < previous)
                scores[candidate] = score;
        }

        var ordered = new List<KeyValuePair<Character, float>>(scores);
        ordered.Sort((a, b) => a.Value.CompareTo(b.Value));

        int take = Mathf.Min(maxTargets, ordered.Count);

        for (int i = 0; i < take; i++)
            result.Add(ordered[i].Key);

        return result;
    }
}
