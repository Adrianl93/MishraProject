using UnityEngine;

/// <summary>
/// Reglas comunes de combate en un solo lugar (formula de dano, critico, fuego amigo).
/// Todo lo "tuneable" esta aca arriba para ajustarlo sin buscar por el proyecto.
/// </summary>
public static class CombatRules
{
    // ---- Dano ----

    /// <summary>
    /// Dano minimo como fraccion del ataque. Evita que un golpe haga 0 contra mucha defensa
    /// (la defensa resta dano plano, y escala con el nivel del enemigo).
    /// </summary>
    public const float MinDamageFraction = 0.10f;

    // ---- Critico ----

    /// <summary>Multiplicador de dano de un golpe critico.</summary>
    public const float CritMultiplier = 1.5f;

    /// <summary>Tope de probabilidad de critico (0.75 = 75%).</summary>
    public const float MaxCritChance = 0.75f;

    /// <summary>Puntos porcentuales de critico que aporta cada punto de Luck.</summary>
    public const float CritPercentPerLuck = 0.1f;

    // ---- Fuego amigo ----

    /// <summary>
    /// true = los jugadores se danan entre si (proyectiles, melee y especiales), como estaba antes.
    /// Poner en false para co-op sin fuego amigo.
    /// Los enemigos NUNCA se danan entre si.
    /// </summary>
    public static bool PlayerFriendlyFire = false;

    /// <summary>
    /// Capas que puede alcanzar un ataque. Con fuego amigo activo, a los ataques de un
    /// jugador se les suma la capa de los jugadores (la del propio atacante).
    /// </summary>
    public static LayerMask AttackMask(Character attacker, LayerMask baseMask)
    {
        if (PlayerFriendlyFire && attacker is Player)
            baseMask.value |= 1 << attacker.gameObject.layer;

        return baseMask;
    }

    public static bool CanDamage(Character attacker, Character target)
    {
        if (target == null)
            return false;

        // Dano ambiental (sin atacante).
        if (attacker == null)
            return true;

        if (attacker == target)
            return false;

        if (attacker is Enemy && target is Enemy)
            return false;

        if (attacker is Player && target is Player)
            return PlayerFriendlyFire;

        return true;
    }

    /// <summary>
    /// Tira el critico. El stat CriticalChance se interpreta en PORCENTAJE
    /// (0.5 = 0.5%, 10 = 10%), mas Luck x CritPercentPerLuck.
    /// </summary>
    public static bool RollCrit(CharacterStats attackerStats)
    {
        if (attackerStats == null)
            return false;

        float percent =
            attackerStats.CriticalChance.Value +
            attackerStats.Luck.Value * CritPercentPerLuck;

        float chance = Mathf.Clamp(percent / 100f, 0f, MaxCritChance);

        return chance > 0f && Random.value < chance;
    }
}
