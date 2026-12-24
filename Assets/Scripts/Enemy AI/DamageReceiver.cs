using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public class DamageReceiver : NetworkBehaviour
{
    private Character character;

    [Header("Feedback de impacto")]
    [Tooltip("Metros EXTRA de altura para los numeros de dano de este personaje. " +
             "Sirve para enemigos muy altos (ej: el Orco) cuyo cuerpo tapa el numero. " +
             "0 = altura automatica segun su collider (tope de 4 m).")]
    [SerializeField] private float feedbackExtraHeight = 0f;

    [Tooltip("Cuánto retrocede al recibir un golpe. 0 = no retrocede (útil para jefes).")]
    [SerializeField, Min(0f)] private float knockbackMultiplier = 1f;

    private Dictionary<Character, float> damageContributors
        = new Dictionary<Character, float>();

    public Dictionary<Character, float> GetDamageContributors()
    {
        return damageContributors;
    }

    public void Initialize(Character character)
    {
        this.character = character;
    }

    /// <summary>
    /// Unico punto de entrada del dano. Tira el critico del atacante, aplica el dano
    /// (defensa + dano minimo) y avisa a los clientes para el feedback de impacto.
    /// heavy = true para golpes pesados (solo cambia el feedback).
    /// </summary>
    public void TakeDamage(float amount, Character attacker, bool heavy = false)
    {
        if (!IsServer)
        {
            Debug.LogWarning("[DamageReceiver] Llamado en cliente (IGNORADO)");
            return;
        }

        if (character is Player player)
        {
            if (player.IsDead())
            {
                Debug.Log(
                    $"[DamageReceiver] {character.name} esta muerto. "
                    + "Dano ignorado."
                );

                return;
            }

            if (player.IsInvulnerable())
            {
                Debug.Log(
                    $"[DamageReceiver] {character.name} tiene invulnerabilidad "
                    + "post-respawn. Dano ignorado."
                );

                return;
            }
        }

        if (character.GetStats().CurrentHealth <= 0) return;

        // Critico: solo con atacante (el dano ambiental, ej. salirse del mapa, nunca es critico).
        bool crit = attacker != null && CombatRules.RollCrit(attacker.GetStats());

        if (crit)
            amount *= CombatRules.CritMultiplier;

        Debug.Log($"<color=red>[Damage] {character.name} recibe {amount}{(crit ? " (CRIT)" : "")} de {attacker?.name}</color>");

        if (attacker != null)
        {
            if (!damageContributors.ContainsKey(attacker))
                damageContributors[attacker] = 0f;

            damageContributors[attacker] += amount;
        }

        float dealt = character.GetResourceController().TakeDamage(amount);

        bool killed = character.GetStats().CurrentHealth <= 0;

        // Se avisa ANTES de HandleDamaged/HandleDeath: si el golpe mata y el objeto se despawnea,
        // el mensaje ya salio.
        SendFeedback(dealt, crit, heavy, killed, attacker);

        character.HandleDamaged(attacker);

        if (!killed && attacker != null)
            HitReaction.For(character).Knockback(attacker.transform.position, heavy, knockbackMultiplier);

        if (killed)
        {
            Debug.Log($"<color=magenta>[Damage] {character.name} MURIO</color>");
            character.HandleDeath();
        }
    }

    // =========================
    // FEEDBACK DE IMPACTO
    // =========================

    private void SendFeedback(float dealt, bool crit, bool heavy, bool killed, Character attacker)
    {
        ulong attackerId = attacker != null && attacker.IsSpawned
            ? attacker.NetworkObjectId
            : ulong.MaxValue;

        DamageFeedbackClientRpc(dealt, crit, heavy, killed, attackerId, GetFeedbackPoint());
    }

    // Punto de impacto aproximado: a la altura de la cabeza del collider.
    private Vector3 GetFeedbackPoint()
    {
        Collider col = GetComponentInChildren<Collider>();

        float height = col != null
            ? Mathf.Clamp(col.bounds.size.y, 1.2f, 4f)
            : 1.8f;

        return transform.position + Vector3.up * (height + feedbackExtraHeight);
    }

    [ClientRpc]
    private void DamageFeedbackClientRpc(
        float dealt,
        bool crit,
        bool heavy,
        bool killed,
        ulong attackerId,
        Vector3 point)
    {
        if (character != null && !Application.isBatchMode)
            HitReaction.For(character).Flash(heavy);

        HitFeedback.Play(character, dealt, crit, heavy, killed, attackerId, point);
    }
}
