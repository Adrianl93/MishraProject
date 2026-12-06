using UnityEngine;
using UnityEngine.AI;

public class OrcAttackState : EnemyStateAttack
{
    private float heavyAttackCooldown = 4f;
    private float heavyAttackTimer;

    // Margen extra de alcance para SALIR del estado de ataque (histeresis). Sin esto el orco
    // oscilaba Chase <-> Attack en el borde del rango y cada reentrada reiniciaba sus timers,
    // asi que corria detras del jugador sin llegar a golpear.
    private const float ExitRangeMargin = 0.75f;

    // Si vuelve a entrar al ataque en menos de este tiempo, conserva los timers de ataque.
    private const float QuickReentrySeconds = 1.5f;

    private float lastExitTime = -999f;
    private float savedAttackTimer;
    private float savedHeavyTimer;
    private float nextRangeLog;

    public OrcAttackState(Enemy enemy, EnemyAIController ai)
        : base(enemy, ai, attackCooldown: 1.8f)
    {
        heavyAttackTimer = heavyAttackCooldown;
    }

    public override void OnEnter()
    {
        base.OnEnter();

        if (!enemy.IsServer) return;

        // Reentrada rapida (el orco salio un instante y volvio): se conservan los timers.
        // Entrada "limpia": el pesado arranca de cero, como antes.
        if (Time.time - lastExitTime < QuickReentrySeconds)
        {
            attackTimer = savedAttackTimer;
            heavyAttackTimer = savedHeavyTimer;
        }
        else
        {
            heavyAttackTimer = 0f;
        }

        ai.Agent.angularSpeed = 80f;
        ai.Agent.speed = enemy.GetStats().Speed.Value;

        Debug.Log($"[Orc] {enemy.name} entra en estado ATTACK (Tank)");
    }

    public override void OnUpdate()
    {
        if (!enemy.IsServer) return;

        if (ShouldRetreat())
        {
            Debug.Log($"[Orc] {enemy.name} se retira (low HP)");

            ai.StateMachine.ChangeState(ai.FleeState);

            return;
        }

        if (ai.CurrentTarget == null)
        {
            Debug.LogWarning($"[Orc] {enemy.name} sin target");
            return;
        }

        // =========================
        // TARGET SYNC
        // =========================

        enemy.GetComponent<TargetingController>()
            ?.ForceTarget(ai.CurrentTarget);

        // =========================
        // POSICIONAMIENTO (TANK)
        // =========================

        Vector3 destination =
            CombatSlotManager.Instance != null
            ? CombatSlotManager.Instance.GetTankSlotPosition(
                ai,
                ai.CurrentTarget.transform)
            : ai.CurrentTarget.transform.position;

        // Distancia horizontal: es la misma que usa Chase para decidir entrar a Attack.
        // (Antes aca se media en 3D: con diferencia de altura entre pivots ambas decisiones se contradecian.)
        float distanceToTarget = HorizontalDistanceToTarget();

        if (distanceToTarget > enemy.GetStats().AttackRange.Value)
        {
            ai.Agent.SetDestination(destination);
        }
        else
        {
            ai.Agent.ResetPath();

            // ResetPath no frena en seco: con acceleration 8 el orco seguia deslizandose
            // unos metros con la animacion de correr. Se corta la inercia.
            if (ai.Agent.velocity.sqrMagnitude > 0.01f)
                ai.Agent.velocity = Vector3.zero;
        }

        // =========================
        // HEAVY ATTACK
        // =========================

        heavyAttackTimer += Time.deltaTime;

        if (heavyAttackTimer >= heavyAttackCooldown)
        {
            heavyAttackTimer = 0f;

            Debug.Log($"[Orc] {enemy.name} HEAVY ATTACK");

            enemy.GetComponent<CombatController>()
                ?.AttackDirect(heavy: true);

            return;
        }

        // =========================
        // ATAQUE BASE
        // =========================

        base.OnUpdate();
    }

    public override void OnExit()
    {
        if (!enemy.IsServer) return;

        savedAttackTimer = attackTimer;
        savedHeavyTimer = heavyAttackTimer;
        lastExitTime = Time.time;

        if (ai.CurrentTarget != null)
        {
            CombatSlotManager.Instance?.RemoveTank(
                ai,
                ai.CurrentTarget.transform);
        }

        ai.Agent.angularSpeed = 120f;

        Debug.Log($"[Orc] {enemy.name} sale de ATTACK");
    }

    protected override void PerformAttack()
    {
        if (!enemy.IsServer) return;

        if (ai.CurrentTarget == null)
        {
            Debug.LogWarning($"[Orc] PerformAttack sin target");
            return;
        }

        enemy.GetComponent<TargetingController>()
            ?.ForceTarget(ai.CurrentTarget);

        Debug.Log(
            $"[Orc] {enemy.name} LIGHT ATTACK → {ai.CurrentTarget.name}");

        enemy.OnAttackPressed();
        enemy.OnAttackReleased();
    }

    private float HorizontalDistanceToTarget()
    {
        Vector3 a = enemy.transform.position;
        Vector3 b = ai.CurrentTarget.transform.position;

        a.y = 0f;
        b.y = 0f;

        return Vector3.Distance(a, b);
    }

    // Rango para PERMANECER en Attack: el de ataque mas un margen (histeresis).
    protected override bool IsTargetInAttackRange()
    {
        if (ai.CurrentTarget == null)
            return false;

        float distance = HorizontalDistanceToTarget();
        float limit = enemy.GetStats().AttackRange.Value + ExitRangeMargin;

        bool inRange = distance <= limit;

        // Diagnostico (maximo 1 vez por segundo): si el orco vuelve a Chase, dice por que.
        if (!inRange && Time.time >= nextRangeLog)
        {
            nextRangeLog = Time.time + 1f;

            Debug.Log(
                $"[Orc] {enemy.name} sale de ATTACK por rango: " +
                $"distancia horizontal {distance:F2} > {limit:F2}");
        }

        return inRange;
    }

    private bool ShouldRetreat()
    {
        if (ai is not OrcAIController orc)
            return false;

        if (!orc.CanRetreat)
            return false;

        var stats = enemy.GetStats();

        if (stats == null)
            return false;

        float hpPercent =
            stats.CurrentHealth / stats.MaxHealth.Value;

        if (hpPercent > orc.RetreatThreshold)
            return false;

        Debug.Log(
            $"[Orc] HP bajo ({hpPercent:P0}) -> RETREAT");

        return true;
    }
}