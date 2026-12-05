using System.Collections;
using UnityEngine;
using Unity.Netcode;

/// <summary>
/// Combate de los ENEMIGOS / NPCs (el jugador usa PlayerCombatController).
/// El dano ya no se aplica al arrancar la animacion: espera el "windup" (momento del impacto
/// del clip, o un valor por defecto) y recien ahi busca el blanco. Si el jugador se aparta
/// durante el windup, el golpe falla. Los ataques pesados y especiales avisan con un circulo en el suelo.
/// </summary>
public class CombatController : NetworkBehaviour
{
    private Character character;
    private CharacterStats stats;
    private EquipmentController equipmentController;
    private CharacterAnimationController animationController;

    [Header("Fallback - sin arma equipada")]
    [SerializeField] private float heavyAttackMultiplier = 2f;
    [SerializeField] private float holdThreshold = 0.4f;

    [Header("Validacion de hit")]
    [SerializeField] private float attackConeAngle = 60f;
    [Tooltip("SIN USO: la validacion ahora es por distancia + linea de vision (el SphereCast fallaba a quemarropa). " +
             "Se deja el campo para no perder los valores guardados en los prefabs.")]
    [SerializeField] private float sphereCastRadius = 0.8f;
    [SerializeField] private LayerMask enemyLayer;
    [Tooltip("Metros extra de alcance al resolver el golpe (el blanco puede haberse movido durante el windup).")]
    [SerializeField] private float impactRangeTolerance = 1.5f;

    [Header("Windup (segundos hasta que el golpe conecta)")]
    [Tooltip("Se usan SOLO si el clip no tiene 'Momento del impacto' configurado en el Animation Set.")]
    [SerializeField] private float fallbackLightWindup = 0.3f;
    [SerializeField] private float fallbackHeavyWindup = 0.6f;
    [SerializeField] private float fallbackSpecialWindup = 0.7f;

    [Header("Telegraph")]
    [Tooltip("Circulo rojo en el suelo durante el windup de ataques pesados y especiales.")]
    [SerializeField] private bool telegraphHeavyAndSpecial = true;

    private float attackHeldTime = 0f;
    private bool isHoldingAttack = false;
    private bool heavyConsumed = false;

    // =========================
    // INIT
    // =========================

    public void Initialize(Character character)
    {
        this.character = character;
        this.stats = character.GetStats();
        equipmentController = character.GetEquipment();

        // Opcional: personajes sin animacion (ej: NPCs) simplemente no animan el ataque.
        var anim = character.GetComponent<CharacterAnimationController>();
        animationController = anim != null ? anim : null;
    }

    // =========================
    // HELPERS - arma actual
    // =========================

    private IWeaponBehavior GetCurrentBehavior()
    {
        var weapon = equipmentController?.GetEquippedWeapon();
        return WeaponBehaviorFactory.Create(weapon, transform);
    }

    private float GetEffectiveHoldThreshold()
    {
        var weapon = equipmentController?.GetEquippedWeapon();
        if (weapon == null || weapon.AttackSpeed <= 0f) return holdThreshold;
        return holdThreshold / weapon.AttackSpeed;
    }

    private float GetHeavyMultiplier()
    {
        var weapon = equipmentController?.GetEquippedWeapon();
        return weapon != null ? weapon.HeavyMultiplier : heavyAttackMultiplier;
    }

    /// <summary>
    /// Segundos entre que arranca la animacion y el golpe efectivo: el "Momento del impacto" del clip
    /// y, si no esta configurado, un valor por defecto segun el tipo de ataque.
    /// </summary>
    public float GetAttackWindup(AttackAnimKind kind)
    {
        float delay = animationController != null
            ? animationController.GetAttackHitDelay(kind)
            : 0f;

        if (delay > 0f)
            return delay;

        switch (kind)
        {
            case AttackAnimKind.Heavy: return fallbackHeavyWindup;
            case AttackAnimKind.Special: return fallbackSpecialWindup;
            default: return fallbackLightWindup;
        }
    }

    // =========================
    // API DE INPUT
    // =========================

    public void OnAttackPressed()
    {
        if (!IsServer) return;

        isHoldingAttack = true;
        attackHeldTime = 0f;
        heavyConsumed = false;
    }

    public void OnAttackHeld(float deltaTime)
    {
        if (!IsServer || !isHoldingAttack || heavyConsumed) return;

        attackHeldTime += deltaTime;

        if (attackHeldTime >= GetEffectiveHoldThreshold())
        {
            PerformAttack(heavy: true);
            heavyConsumed = true;
            isHoldingAttack = false;
        }
    }

    public void OnAttackReleased()
    {
        if (!IsServer || !isHoldingAttack) return;

        isHoldingAttack = false;

        if (!heavyConsumed)
            PerformAttack(heavy: false);
    }

    public void AttackDirect(bool heavy = false)
    {
        if (!IsServer) return;
        PlayAttackAnimation(heavy ? AttackAnimKind.Heavy : AttackAnimKind.Light);
        PerformAttack(heavy);
    }

    public void SpecialAttackDirect()
    {
        if (!IsServer) return;
        PlayAttackAnimation(AttackAnimKind.Special);
        PerformSpecialAttack();
    }

    // La animacion se dispara al decidir el ataque, antes de validar el golpe: si el
    // golpe no conecta igual se ve el swing. El ataque ligero de la IA no pasa por
    // aca sino por Enemy.OnAttackPressed (tambien lo usan los enemigos a distancia).
    private void PlayAttackAnimation(AttackAnimKind kind)
    {
        if (animationController != null)
            animationController.PlayAttack(kind);
    }

    // =========================
    // CORE COMBAT - servidor
    // =========================

    private void PerformAttack(bool heavy)
    {
        AttackAnimKind kind = heavy ? AttackAnimKind.Heavy : AttackAnimKind.Light;
        float windup = GetAttackWindup(kind);

        // Audio: avisa a todos los clientes para que suene el ataque (si el prefab tiene CharacterAudio).
        GetComponent<CharacterAudio>()?.PlayAttackOnAllClients(heavy ? AttackSoundKind.Heavy : AttackSoundKind.Light);

        if (heavy)
            ShowTelegraph(windup);

        StartCoroutine(ResolveAfterWindup(windup, heavy, special: false));
    }

    private void PerformSpecialAttack()
    {
        float windup = GetAttackWindup(AttackAnimKind.Special);

        // Audio: avisa a todos los clientes para que suene el ataque especial.
        GetComponent<CharacterAudio>()?.PlayAttackOnAllClients(AttackSoundKind.Special);

        // Solo se avisa si el especial realmente hace algo (hoy requiere un arma equipada);
        // si no, apareceria un circulo de peligro que no hace dano a nadie.
        if (equipmentController != null && equipmentController.GetEquippedWeapon() != null)
            ShowTelegraph(windup);

        StartCoroutine(ResolveAfterWindup(windup, heavy: false, special: true));
    }

    private IEnumerator ResolveAfterWindup(float windup, bool heavy, bool special)
    {
        if (windup > 0f)
            yield return new WaitForSeconds(windup);

        // Murio (o se despawneo) durante el windup: el golpe no sale.
        if (!IsAlive())
            yield break;

        Character target = ResolveTarget();

        if (target == null)
        {
            Debug.Log($"[Combat] {character.name}: el golpe no alcanzo a nadie (windup {windup:F2}s)");
            yield break;
        }

        IWeaponBehavior behavior = GetCurrentBehavior();

        if (special)
        {
            behavior.PerformSpecialAttack(character, target);
            Debug.Log($"[Combat] SPECIAL {character.name} -> {target.name}");
            yield break;
        }

        if (heavy)
            behavior.PerformHeavyAttack(character, target, GetHeavyMultiplier());
        else
            behavior.PerformAttack(character, target);

        Debug.Log($"[Combat] {character.name} -> {target.name} (heavy:{heavy})");
    }

    private bool IsAlive()
    {
        return this != null
            && IsSpawned
            && character != null
            && character.GetStats() != null
            && character.GetStats().CurrentHealth > 0f;
    }

    // =========================
    // TARGETING (se resuelve en el momento del impacto)
    // =========================

    private Character ResolveTarget()
    {
        Vector3 origin = transform.position + Vector3.up;
        float range = stats.AttackRange.Value + impactRangeTolerance;

        // 1) El blanco que la IA viene siguiendo.
        Character forced = character.GetComponent<TargetingController>()?.CurrentTarget;

        if (IsValidTarget(forced, origin, range))
            return forced;

        // 2) Cualquiera que este al alcance y al frente.
        var found = CombatUtil.FindMeleeTargets(
            character, origin, transform.forward, range, attackConeAngle, enemyLayer, 1);

        return found.Count > 0 ? found[0] : null;
    }

    private bool IsValidTarget(Character target, Vector3 origin, float range)
    {
        if (target == null ||
            target == character ||
            target.GetStats() == null ||
            target.GetStats().CurrentHealth <= 0f)
        {
            return false;
        }

        if (!CombatRules.CanDamage(character, target))
            return false;

        if (Vector3.Distance(transform.position, target.transform.position) > range)
            return false;

        return CombatUtil.HasLineOfSight(origin, target.transform.position + Vector3.up);
    }

    // =========================
    // TELEGRAPH
    // =========================

    private void ShowTelegraph(float duration)
    {
        if (!telegraphHeavyAndSpecial || duration <= 0.05f || stats == null)
            return;

        float radius = Mathf.Clamp(stats.AttackRange.Value, 1.5f, 8f);

        TelegraphClientRpc(transform.position, radius, duration);
    }

    [ClientRpc]
    private void TelegraphClientRpc(Vector3 center, float radius, float duration)
    {
        BossTelegraphVfx.PlayCircle(center, radius, duration);
    }

    // =========================
    // DEBUG
    // =========================

    private void OnDrawGizmosSelected()
    {
        if (stats == null) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, stats.AttackRange.Value);
    }

    // =========================
    // PUBLIC API - acceso externo limpio
    // =========================

    public void Attack() => AttackDirect(heavy: false);
    public void SpecialAttack() => SpecialAttackDirect();
}
