
using UnityEngine;
using Unity.Netcode;

/// <summary>
/// Crea la barra de vida flotante como hija del enemigo.
/// Cada cliente crea su propia representación visual.
/// </summary>
public class EnemyHealthBarSpawner : NetworkBehaviour
{
    [Header("Bar Position")]
    [SerializeField]
    private Vector2 barOffset = Vector2.zero;

    private EnemyOverheadBar instance;

    public override void OnNetworkSpawn()
    {
        if (!IsClient)
            return;

        CharacterStatsSyncController sync =
            GetComponent<CharacterStatsSyncController>();

        if (sync == null)
        {
            Debug.LogError(
                $"[{name}] Falta CharacterStatsSyncController");
            return;
        }

        instance = EnemyOverheadBar.Create(
            sync,
            transform,
            barOffset
        );
    }

    public override void OnNetworkDespawn()
    {
        DestroyBar();
    }

    public override void OnDestroy()
    {
        DestroyBar();
        base.OnDestroy();
    }

    private void DestroyBar()
    {
        if (instance != null)
        {
            Destroy(instance.gameObject);
            instance = null;
        }
    }
}
