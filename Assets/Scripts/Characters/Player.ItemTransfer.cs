using Unity.Netcode;
using UnityEngine;

/// <summary>Soltar objetos al suelo y enviarlos a un compañero. El servidor valida todo.</summary>
public partial class Player
{
    private const string DropPrefabPath = "Pickup_Dropped";

    public event System.Action<string, bool> OnTransferMessage;

    public void RequestDropItem(int itemId, int quantity)
    {
        if (IsOwner) DropItemServerRpc(itemId, quantity);
    }

    public void RequestSendItem(int itemId, int quantity, ulong targetObjectId)
    {
        if (IsOwner) SendItemServerRpc(itemId, quantity, targetObjectId);
    }

    /// <summary>Cantidad que no está equipada (lo equipado no se puede soltar ni enviar).</summary>
    private int FreeQuantity(ItemData item)
    {
        int free = GetInventory().GetQuantity(item);
        foreach (EquipmentSlot slot in System.Enum.GetValues(typeof(EquipmentSlot)))
            if (GetEquipment().GetEquipped(slot) is ItemData equipped && equipped == item)
                free--;
        return free;
    }

    [ServerRpc]
    private void DropItemServerRpc(int itemId, int quantity)
    {
        ItemData item = ItemDatabase.Instance.Get(itemId);
        if (IsDead() || item == null) return;

        quantity = Mathf.Min(quantity, FreeQuantity(item));
        if (quantity <= 0) return;

        GameObject prefab = Resources.Load<GameObject>(DropPrefabPath);
        if (prefab == null)
        {
            Notify("Falta el prefab Resources/Pickup_Dropped.", false);
            return;
        }

        Vector3 origin = transform.position + Vector3.up;
        Vector3 forward = transform.forward;

        // Si hay una pared adelante, el objeto cae a los pies del jugador.
        float distance = Physics.Raycast(origin, forward, 1.6f, ~0, QueryTriggerInteraction.Ignore) ? 0f : 1.4f;
        Vector3 position = origin + forward * distance;

        if (Physics.Raycast(position + Vector3.up, Vector3.down, out RaycastHit ground, 10f, ~0, QueryTriggerInteraction.Ignore))
            position = ground.point + Vector3.up * 0.7f;

        if (!GetInventory().RemoveItem(item, quantity)) return;

        GameObject dropped = Instantiate(prefab, position, Quaternion.identity);
        dropped.GetComponent<ItemPickup>().SetupDrop(item, quantity, this);
        dropped.GetComponent<NetworkObject>().Spawn(true);

        Notify($"Soltaste {item.ItemName} x{quantity}.", true);
    }

    [ServerRpc]
    private void SendItemServerRpc(int itemId, int quantity, ulong targetObjectId)
    {
        ItemData item = ItemDatabase.Instance.Get(itemId);
        if (IsDead() || item == null) return;

        if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetObjectId, out NetworkObject targetObject) ||
            !targetObject.TryGetComponent(out Player target) || target == this)
        {
            Notify("Ese compañero ya no está disponible.", false);
            return;
        }

        quantity = Mathf.Min(quantity, FreeQuantity(item));
        if (quantity <= 0) return;

        if (!target.GetInventory().CanAdd(item, quantity))
        {
            Notify("El inventario de tu compañero está lleno.", false);
            return;
        }

        if (!GetInventory().RemoveItem(item, quantity)) return;
        target.GetInventory().AddItem(item, quantity);

        Notify($"Enviaste {item.ItemName} x{quantity}.", true);
        target.Notify($"Recibiste {item.ItemName} x{quantity}.", true);
    }

    private void Notify(string message, bool ok)
    {
        TransferMessageClientRpc(message, ok, OwnerOnly());
    }

    [ClientRpc]
    private void TransferMessageClientRpc(string message, bool ok, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner) return;
        InventoryContextMenu.Toast(message, ok);
        OnTransferMessage?.Invoke(message, ok);
    }
}
