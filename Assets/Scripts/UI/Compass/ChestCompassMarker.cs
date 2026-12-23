using UnityEngine;

/// <summary>
/// Marcador de cofre: desaparece de la brujula cuando el cofre se abre.
/// Sirve para Chest y HybridChest. Va en cualquier objeto del prefab del cofre.
/// </summary>
public class ChestCompassMarker : CompassMarker
{
    private Chest chest;
    private HybridChest hybridChest;

    // El cofre reutilizable del Editor nunca queda "abierto": recordamos que se uso.
    private bool used;

    public override bool Hidden => used;

    private void Start()
    {
        chest = GetComponentInParent<Chest>();
        hybridChest = GetComponentInParent<HybridChest>();

        // En los prefabs el script del cofre esta en un hijo (el modelo).
        if (chest == null && hybridChest == null)
        {
            chest = GetComponentInChildren<Chest>(true);
            hybridChest = GetComponentInChildren<HybridChest>(true);
        }

        if (chest == null && hybridChest == null)
            Debug.LogWarning("[Brujula] ChestCompassMarker no encuentra el cofre.", this);
    }

    private void Update()
    {
        if (used) return;

        used = (chest != null && chest.IsOpened) ||
               (hybridChest != null && (hybridChest.IsOpened || hybridChest.IsBusy));
    }

    // Valores iniciales al agregar el componente.
    private void Reset() => maxDistance = 40f;
}
