using System.Collections;
using UnityEngine;
using Unity.Netcode;

public abstract class EnemyStateAttack : EnemyState
{
    protected float attackCooldown;
    protected float attackTimer;

    // true mientras hay un disparo a distancia esperando su momento de impacto.
    // Mientras tanto no se arranca otro ataque (si no, la animacion se reiniciaba y se desincronizaba).
    protected bool attackPending;

    public EnemyStateAttack(
        Enemy enemy,
        EnemyAIController ai,
        float attackCooldown)
        : base(enemy, ai)
    {
        this.attackCooldown = attackCooldown;

        // Cooldown propio de los enemigos a distancia (EnemyData > Ranged Attack Cooldown).
        EnemyData data = enemy != null ? enemy.Data : null;

        if (data != null &&
            data.AttackType != EnemyAttackType.Melee &&
            data.RangedAttackCooldown > 0f)
        {
            this.attackCooldown = data.RangedAttackCooldown;
        }
    }

    public override void OnEnter()
    {
        if (!enemy.IsServer) return;

        // Arranca a mitad del cooldown: al entrar en combate el primer golpe no sale al instante.
        attackTimer = attackCooldown * 0.5f;
        attackPending = false;

        Debug.Log($"[{enemy.name}] Attack State ENTER");
    }

    public override void OnUpdate()
    {
        if (!enemy.IsServer) return;

        // =========================
        // FLEE
        // =========================

        if (ai.ShouldFlee && ai.FleeState != null)
        {
            ai.StateMachine.ChangeState(ai.FleeState);
            return;
        }

        // =========================
        // TARGET
        // =========================

        if (ai.CurrentTarget == null)
        {
            Debug.Log($"[{enemy.name}] Sin target -> Idle");

            ai.StateMachine.ChangeState(ai.IdleState);

            return;
        }

        // =========================
        // FORCE TARGET
        // =========================

        enemy.GetComponent<TargetingController>()
            ?.ForceTarget(ai.CurrentTarget);

        // =========================
        // VALIDACIÓN DE RANGO
        // =========================

        if (!IsTargetInAttackRange())
        {
            Debug.Log(
                $"[{enemy.name}] Target fuera de rango -> Chase");

            ai.StateMachine.ChangeState(ai.ChaseState);

            return;
        }

        // =========================
        // MIRAR TARGET
        // =========================

        FaceTarget();

        // =========================
        // ATTACK TIMER
        // =========================

        attackTimer += Time.deltaTime;

        if (attackTimer >= attackCooldown && !attackPending)
        {
            attackTimer = 0f;

            Debug.Log($"[{enemy.name}] Ejecutando ataque");

            PerformAttack();
        }
    }

    // =========================
    // RANGE VALIDATION
    // =========================

    protected virtual bool IsTargetInAttackRange()
    {
        if (ai.CurrentTarget == null)
            return false;

        float distance = Vector3.Distance(
            enemy.transform.position,
            ai.CurrentTarget.transform.position);

        float attackRange =
            enemy.GetStats().AttackRange.Value;

        return distance <= attackRange;
    }

    // =========================
    // FACE TARGET
    // =========================

    private void FaceTarget()
    {
        if (ai.CurrentTarget == null)
            return;

        Vector3 direction =
            ai.CurrentTarget.transform.position
            - enemy.transform.position;

        direction.y = 0f;

        if (direction.sqrMagnitude <= 0.001f)
            return;

        enemy.transform.rotation =
            Quaternion.LookRotation(direction.normalized);
    }

    // =========================
    // ATTACK
    // =========================

    // =========================
    // DATOS Y WINDUP (helpers para los estados)
    // =========================

    /// <summary>Cooldown del ataque liviano segun el EnemyData; si no hay dato usa el valor por defecto.</summary>
    protected static float CooldownFromData(Enemy e, float fallback)
    {
        EnemyData d = e != null ? e.Data : null;
        return d != null && d.AttackCooldown > 0f ? d.AttackCooldown : fallback;
    }

    /// <summary>Cooldown del ataque pesado segun el EnemyData; si no hay dato usa el valor por defecto.</summary>
    protected static float HeavyCooldownFromData(Enemy e, float fallback)
    {
        EnemyData d = e != null ? e.Data : null;
        return d != null && d.HeavyAttackCooldown > 0f ? d.HeavyAttackCooldown : fallback;
    }

    /// <summary>Reproduce la animacion de ataque y devuelve los segundos hasta el impacto.</summary>
    protected float BeginAttackWindup(AttackAnimKind kind)
    {
        enemy.PlayAttackAnimation(kind);

        EnemyData data = enemy.Data;

        // Windup configurado a mano en el EnemyData; si es 0, el del clip (o el valor por defecto).
        float windup = data != null && data.RangedWindup > 0f
            ? data.RangedWindup
            : enemy.GetAttackWindup(kind);

        // El cooldown nunca baja de windup + un margen: un disparo no puede pisar al anterior.
        attackCooldown = Mathf.Max(attackCooldown, windup + 0.25f);

        attackPending = true;

        return windup;
    }

    /// <summary>Ejecuta la accion tras el windup, solo si el enemigo sigue vivo.</summary>
    protected void RunAfterWindup(float delay, System.Action action)
    {
        if (delay <= 0f)
        {
            attackPending = false;
            action();
            return;
        }

        enemy.StartCoroutine(RunAfterWindupRoutine(delay, action));
    }

    private IEnumerator RunAfterWindupRoutine(float delay, System.Action action)
    {
        yield return new WaitForSeconds(delay);

        attackPending = false;

        if (enemy == null || !enemy.IsSpawned || enemy.GetStats().CurrentHealth <= 0f)
            yield break;

        action();
    }

    protected abstract void PerformAttack();
}