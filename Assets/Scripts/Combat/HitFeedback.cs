using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Feedback de impacto en el cliente: numeros de dano, particulas, hit marker del crosshair
/// y un micro hit-stop (frena un instante las animaciones; NO toca Time.timeScale, asi no afecta a la red).
/// Lo dispara DamageReceiver con un ClientRpc cada vez que alguien recibe dano.
/// </summary>
public class HitFeedback : MonoBehaviour
{
    private static HitFeedback instance;

    private static HitFeedback Instance
    {
        get
        {
            if (instance == null)
            {
                GameObject go = new GameObject("HitFeedback");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<HitFeedback>();
            }

            return instance;
        }
    }

    // ---- COLORES DE LOS NUMEROS DE DANO (cambiar aca) ----
    // Cada uno tiene un color de relleno y uno de contorno.
    private static readonly Color NormalColor   = new Color(1f, 0.92f, 0.45f, 1f);     // dano que hacés: amarillo calido
    private static readonly Color NormalOutline = new Color(0.12f, 0.06f, 0f, 1f);

    private static readonly Color CritColor     = new Color(1f, 0.55f, 0.1f, 1f);      // critico: naranja
    private static readonly Color CritOutline   = new Color(0.30f, 0.05f, 0f, 1f);

    private static readonly Color TakenColor    = new Color(1f, 0.3f, 0.3f, 1f);       // dano que recibís: rojo
    private static readonly Color TakenOutline  = new Color(0.20f, 0f, 0f, 1f);

    private readonly Stack<FloatingDamageNumber> pool = new Stack<FloatingDamageNumber>();
    private readonly HashSet<Animator> frozen = new HashSet<Animator>();

    // =========================================================
    // API
    // =========================================================

    public static void Play(
        Character victim,
        float damage,
        bool crit,
        bool heavy,
        bool killed,
        ulong attackerId,
        Vector3 point)
    {
        if (victim == null || Application.isBatchMode)
            return;

        NetworkManager nm = NetworkManager.Singleton;
        NetworkObject localPlayer =
            nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;

        bool attackerIsLocal = localPlayer != null && attackerId == localPlayer.NetworkObjectId;
        bool victimIsLocal = localPlayer != null && victim.NetworkObjectId == localPlayer.NetworkObjectId;

        Instance.Handle(victim, localPlayer, damage, crit, heavy, killed, attackerIsLocal, victimIsLocal, point);
    }

    // =========================================================
    // IMPLEMENTACION
    // =========================================================

    private void Handle(
        Character victim,
        NetworkObject localPlayer,
        float damage,
        bool crit,
        bool heavy,
        bool killed,
        bool attackerIsLocal,
        bool victimIsLocal,
        Vector3 point)
    {
        if (attackerIsLocal)
            PlayerCrosshair.RaiseLocalHit(killed, crit);

        // Solo los numeros que te importan: los que das y los que recibis.
        if (attackerIsLocal || victimIsLocal)
            SpawnNumber(point, damage, crit, victimIsLocal);

        SpawnImpact(point, crit, victimIsLocal);

        if (attackerIsLocal && (heavy || crit || killed))
            StartCoroutine(HitStop(victim, localPlayer, crit || killed ? 0.09f : 0.06f));
    }

    private void SpawnNumber(Vector3 point, float damage, bool crit, bool taken)
    {
        FloatingDamageNumber number = pool.Count > 0 ? pool.Pop() : CreateNumber();

        string value = Mathf.Max(1, Mathf.RoundToInt(damage)).ToString();

        if (crit)
            value += "!";

        Color color = taken ? TakenColor : (crit ? CritColor : NormalColor);
        Color outline = taken ? TakenOutline : (crit ? CritOutline : NormalOutline);
        float size = crit ? 7.5f : 5f;

        number.Begin(point + Vector3.up * 0.2f, value, color, outline, size, crit ? 1.0f : 0.8f);
    }

    private FloatingDamageNumber CreateNumber()
    {
        GameObject go = new GameObject("DamageNumber");
        go.transform.SetParent(transform, false);

        FloatingDamageNumber number = go.AddComponent<FloatingDamageNumber>();
        number.OnFinished = Release;

        return number;
    }

    private void Release(FloatingDamageNumber number)
    {
        number.gameObject.SetActive(false);
        pool.Push(number);
    }

    private static void SpawnImpact(Vector3 point, bool crit, bool taken)
    {
        Color color = taken ? TakenColor : (crit ? CritColor : new Color(1f, 0.95f, 0.8f, 1f));

        GameObject root = new GameObject("VFX_Hit");
        root.transform.position = point;

        ParticleSystem ps = SpecialAbilityVfx.CreateSystem(
            root.transform, "Sparks", Quaternion.identity, ParticleSystemRenderMode.Billboard);

        ParticleSystem.MainModule main = ps.main;
        main.duration = 0.2f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, crit ? 7f : 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, crit ? 0.26f : 0.18f);
        main.startColor = color;
        main.gravityModifier = 0.9f;
        main.maxParticles = 40;

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.1f;

        ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
        fade.enabled = true;

        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        SpecialAbilityVfx.SetBurst(ps, crit ? 20 : 10);

        ps.Play();

        Destroy(root, 1f);
    }

    private IEnumerator HitStop(Character victim, NetworkObject attacker, float seconds)
    {
        var animators = new List<Animator>(2);
        var originalSpeeds = new List<float>(2);

        Collect(victim != null ? victim.gameObject : null, animators, originalSpeeds);
        Collect(attacker != null ? attacker.gameObject : null, animators, originalSpeeds);

        yield return new WaitForSecondsRealtime(seconds);

        for (int i = 0; i < animators.Count; i++)
        {
            if (animators[i] == null)
                continue;

            animators[i].speed = originalSpeeds[i];
            frozen.Remove(animators[i]);
        }
    }

    private void Collect(GameObject go, List<Animator> animators, List<float> originalSpeeds)
    {
        if (go == null)
            return;

        Animator animator = go.GetComponentInChildren<Animator>();

        // Si ya esta congelado por otro golpe, se deja en paz (si no, se perderia su velocidad original).
        if (animator == null || !frozen.Add(animator))
            return;

        animators.Add(animator);
        originalSpeeds.Add(animator.speed);
        animator.speed = animator.speed * 0.05f;
    }
}
