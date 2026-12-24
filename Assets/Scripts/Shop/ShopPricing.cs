using UnityEngine;

/// <summary>Precios de la tienda. Un ItemData con Price en 0 usa el precio automático.</summary>
public static class ShopPricing
{
    private const float SellRate = 0.4f;  // lo que te pagan al vender
    private const float UsedRate = 0.6f;  // lo que cuesta un objeto de "Vendidos"

    public static int BuyPrice(ItemData item)
    {
        if (item.Price > 0) return item.Price;

        int basePrice = item.ItemType == ItemType.Equipment ? 100
                      : item.ItemType == ItemType.Consumable ? 25
                      : 15;
        return basePrice << (int)item.Rarity; // cada rareza duplica el precio
    }

    public static int SellPrice(ItemData item) => Mathf.Max(1, Mathf.RoundToInt(BuyPrice(item) * SellRate));
    public static int UsedPrice(ItemData item) => Mathf.Max(1, Mathf.RoundToInt(BuyPrice(item) * UsedRate));
}
