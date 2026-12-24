using Unity.Netcode;

/// <summary>Pedidos a la tienda. El servidor valida distancia, oro e inventario.</summary>
public partial class Player
{
    public void RequestShopState()
    {
        if (IsOwner) ShopStateServerRpc();
    }

    public void RequestBuy(int itemId, bool fromUsed)
    {
        if (IsOwner) BuyServerRpc(itemId, fromUsed);
    }

    public void RequestSell(int itemId, int quantity)
    {
        if (IsOwner) SellServerRpc(itemId, quantity);
    }

    private bool CanTrade(MerchantNPC shop)
        => shop != null && !IsDead() && shop.IsInRange(this, 2f);

    [ServerRpc]
    private void ShopStateServerRpc()
    {
        MerchantNPC.Instance?.Broadcast();
    }

    [ServerRpc]
    private void BuyServerRpc(int itemId, bool fromUsed)
    {
        MerchantNPC shop = MerchantNPC.Instance;
        if (!CanTrade(shop)) return;

        bool ok = shop.TryBuy(this, itemId, fromUsed, out string message);
        Notify(message, ok);
        shop.Broadcast();
    }

    [ServerRpc]
    private void SellServerRpc(int itemId, int quantity)
    {
        MerchantNPC shop = MerchantNPC.Instance;
        ItemData item = ItemDatabase.Instance.Get(itemId);
        if (!CanTrade(shop) || item == null) return;

        quantity = UnityEngine.Mathf.Min(quantity, FreeQuantity(item));
        if (quantity <= 0 || !GetInventory().RemoveItem(item, quantity)) return;

        shop.AcceptSale(this, item, quantity);
        Notify($"Vendiste {item.ItemName} x{quantity}.", true);
        shop.Broadcast();
    }

    public void SendShopState(int[] stockIds, int[] stockQty, int[] usedIds, int[] usedQty, float secondsLeft)
    {
        if (IsServer) ShopStateClientRpc(stockIds, stockQty, usedIds, usedQty, secondsLeft);
    }

    [ClientRpc]
    private void ShopStateClientRpc(int[] stockIds, int[] stockQty, int[] usedIds, int[] usedQty, float secondsLeft)
    {
        ShopClientState.Apply(stockIds, stockQty, usedIds, usedQty, secondsLeft);
    }
}
