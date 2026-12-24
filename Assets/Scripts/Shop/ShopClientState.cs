using System.Collections.Generic;
using UnityEngine;

/// <summary>Copia local de la tienda, tal como la envió el servidor.</summary>
public static class ShopClientState
{
    public static readonly List<(int id, int quantity)> Stock = new();
    public static readonly List<(int id, int quantity)> Used = new();
    public static float RotatesAt { get; private set; }
    public static event System.Action Changed;

    public static void Apply(int[] stockIds, int[] stockQty, int[] usedIds, int[] usedQty, float secondsLeft)
    {
        Fill(Stock, stockIds, stockQty);
        Fill(Used, usedIds, usedQty);
        RotatesAt = Time.unscaledTime + secondsLeft;
        Changed?.Invoke();
    }

    private static void Fill(List<(int, int)> list, int[] ids, int[] quantities)
    {
        list.Clear();
        for (int i = 0; i < ids.Length; i++)
            list.Add((ids[i], quantities[i]));
    }
}
