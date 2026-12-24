using Unity.Netcode;
using UnityEditor;
using UnityEngine;

/// <summary>Crea una sola vez el prefab genérico que se usa para los objetos soltados.</summary>
public static class DroppedPickupPrefabCreator
{
    private const string Path = "Assets/Resources/Pickup_Dropped.prefab";

    [InitializeOnLoadMethod]
    private static void Schedule() => EditorApplication.delayCall += Create;

    private static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(Path) != null) return;

        var go = new GameObject("Pickup_Dropped");
        go.AddComponent<NetworkObject>();
        go.AddComponent<SphereCollider>().isTrigger = true;
        go.AddComponent<ItemPickup>();
        PrefabUtility.SaveAsPrefabAsset(go, Path);
        Object.DestroyImmediate(go);
        Debug.Log($"[Drop] Prefab creado en {Path}");
    }
}
