using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

/// <summary>
/// Comerciante. En todas las máquinas maneja la interacción; en el servidor además
/// guarda el stock y los objetos vendidos.
/// </summary>
public class MerchantNPC : MonoBehaviour
{
    [SerializeField] private string npcName = "Comerciante";
    [SerializeField] private float interactionRange = 3f;
    [SerializeField] private Key interactKey = Key.E;

    [Header("Tienda")]
    [SerializeField, Min(10f)] private float rotationSeconds = 300f;
    [SerializeField, Min(1)] private int stockSize = 12;
    [Tooltip("Rareza máxima del equipo que vende. Lo superior solo se consigue jugando.")]
    [SerializeField, FormerlySerializedAs("maxWeaponRarity")]
    private ItemRarity maxEquipmentRarity = ItemRarity.Uncommon;

    public static MerchantNPC Instance { get; private set; }
    public string NpcName => npcName;

    private readonly Dictionary<int, int> stock = new(); // id -> cantidad
    private readonly Dictionary<int, int> used = new();
    private float nextRotation;

    private void Awake() => Instance = this;

    private void Update()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening) return;

        if (nm.IsServer && Time.time >= nextRotation && ItemDatabase.Instance != null)
        {
            Rotate();
            Broadcast();
        }

        NetworkObject playerObject = nm.LocalClient?.PlayerObject;
        if (playerObject != null && playerObject.TryGetComponent(out Player player))
            ShopUI.UpdateInteraction(this, player, interactKey, IsInRange(player, 0f));
    }

    public bool IsInRange(Player player, float margin)
    {
        Vector3 offset = player.transform.position - transform.position;
        offset.y = 0f;
        return offset.magnitude <= interactionRange + margin;
    }

    // ---------------- Servidor ----------------

    private void Rotate()
    {
        nextRotation = Time.time + rotationSeconds;
        stock.Clear();
        used.Clear();

        var pool = ItemDatabase.Instance.GetAll()
            .Where(i => i != null && !(i is IEquippable && i.Rarity > maxEquipmentRarity))
            .ToList();

        while (stock.Count < stockSize && pool.Count > 0)
        {
            // Sorteo ponderado: cada rareza es la mitad de probable que la anterior.
            float total = pool.Sum(Weight);
            float roll = Random.value * total;
            int index = 0;
            while (index < pool.Count - 1 && (roll -= Weight(pool[index])) > 0f) index++;

            ItemData item = pool[index];
            pool.RemoveAt(index);

            int quantity = item.ItemType == ItemType.Equipment ? 1 : Random.Range(3, 11);
            stock[ItemDatabase.Instance.GetId(item)] = quantity;
        }
    }

    private static float Weight(ItemData item) => 1f / (1 << (int)item.Rarity);

    public bool TryBuy(Player buyer, int itemId, bool fromUsed, out string message)
    {
        var source = fromUsed ? used : stock;
        ItemData item = ItemDatabase.Instance.Get(itemId);

        if (item == null || !source.TryGetValue(itemId, out int available) || available <= 0)
        {
            message = "Ese objeto ya no está disponible.";
            return false;
        }

        int price = fromUsed ? ShopPricing.UsedPrice(item) : ShopPricing.BuyPrice(item);

        if (!buyer.HasGold(price)) { message = "No tenés suficiente oro."; return false; }
        if (!buyer.GetInventory().CanAdd(item, 1)) { message = "Inventario lleno."; return false; }
        if (!buyer.RemoveGold(price)) { message = "No se pudo comprar."; return false; }

        buyer.GetInventory().AddItem(item, 1);

        if (available == 1) source.Remove(itemId);
        else source[itemId] = available - 1;

        message = $"Compraste {item.ItemName} por {price} de oro.";
        return true;
    }

    /// <summary>El jugador ya entregó los objetos: se le paga y pasan a "Vendidos".</summary>
    public void AcceptSale(Player seller, ItemData item, int quantity)
    {
        seller.AddGold(ShopPricing.SellPrice(item) * quantity);

        int id = ItemDatabase.Instance.GetId(item);
        used.TryGetValue(id, out int current);
        used[id] = current + quantity;
    }

    public void Broadcast()
    {
        NetworkManager nm = NetworkManager.Singleton;

        // Un ClientRpc desde cualquier jugador llega a todos los clientes.
        foreach (var client in nm.ConnectedClientsList)
        {
            if (client.PlayerObject == null || !client.PlayerObject.TryGetComponent(out Player player))
                continue;

            player.SendShopState(
                stock.Keys.ToArray(), stock.Values.ToArray(),
                used.Keys.ToArray(), used.Values.ToArray(),
                Mathf.Max(0f, nextRotation - Time.time));
            return;
        }
    }
}
