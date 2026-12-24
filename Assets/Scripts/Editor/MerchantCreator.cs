using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Menú Mishra > Crear comerciante: copia a Bartó y lo convierte en vendedor.</summary>
public static class MerchantCreator
{
    [MenuItem("Mishra/Crear comerciante")]
    private static void Create()
    {
        if (Object.FindFirstObjectByType<MerchantNPC>(FindObjectsInactive.Include) != null)
        {
            Debug.LogWarning("[Tienda] La escena ya tiene un comerciante.");
            return;
        }

        var giver = Object.FindFirstObjectByType<QuestGiverNPC>(FindObjectsInactive.Include);
        if (giver == null)
        {
            Debug.LogWarning("[Tienda] Abrí la escena donde está Bartó.");
            return;
        }

        GameObject source = giver.gameObject;
        GameObject copy = Object.Instantiate(source, source.transform.parent);
        copy.name = "Comerciante";
        copy.transform.position += source.transform.right * 3f;

        Object.DestroyImmediate(copy.GetComponent<QuestGiverNPC>());
        foreach (var behaviour in copy.GetComponentsInChildren<NetworkBehaviour>(true))
            Object.DestroyImmediate(behaviour);
        foreach (var networkObject in copy.GetComponentsInChildren<NetworkObject>(true))
            Object.DestroyImmediate(networkObject);

        copy.AddComponent<MerchantNPC>();

        Undo.RegisterCreatedObjectUndo(copy, "Crear comerciante");
        EditorSceneManager.MarkSceneDirty(copy.scene);
        Selection.activeGameObject = copy;
    }
}
