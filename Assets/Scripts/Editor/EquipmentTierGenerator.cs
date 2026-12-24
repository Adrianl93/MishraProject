using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Menú Mishra > Generar equipo por calidades. Completa armaduras, anillos y amuletos
/// hasta Legendario, con sus recetas. Se puede ejecutar más de una vez sin duplicar.
/// </summary>
public static class EquipmentTierGenerator
{
    private const string ItemFolder = "Assets/Objects/Equipment/Generated";
    private const string RecipeFolder = "Assets/Objects/Recipes/Generated";

    // Índice = rareza (0 Común ... 4 Legendario).
    // Stats: la misma progresión de las espadas (31, 38, 45, 55).
    private static readonly float[] StatScale = { 25f, 31f, 38f, 45f, 55f };
    private static readonly string[] Suffix = { "", "de Aprendiz", "de Jade", "con Runas", "del Alba" };
    private static readonly int[] MaterialFactor = { 1, 1, 2, 3, 4 };
    private static readonly int[] GoldFactor = { 1, 1, 3, 6, 12 };
    private static readonly int[] Jade = { 0, 0, 1, 2, 2 };
    private static readonly int[] GoldIngot = { 0, 0, 0, 1, 2 };
    private static readonly int[] Diamond = { 0, 0, 0, 0, 1 };

    [MenuItem("Mishra/Generar equipo por calidades")]
    private static void Generate()
    {
        var items = FindSingle<ItemDatabase>();
        var recipes = FindSingle<CraftingRecipeDatabase>();
        ItemData jade = FindMaterial("Material_Jade");
        ItemData gold = FindMaterial("Material_GoldIngot");
        ItemData diamond = FindMaterial("Material_Diamond");

        if (items == null || recipes == null || jade == null || gold == null || diamond == null)
        {
            Debug.LogError("[Equipo] Faltan las bases de datos o los materiales (Jade, Oro, Diamante).");
            return;
        }

        EnsureFolder(ItemFolder);
        EnsureFolder(RecipeFolder);

        // Una "familia" = mismo slot y misma clase (ej: pecho de Guerrero).
        var families = items.GetAll()
            .OfType<EquipmentData>()
            .GroupBy(e => (e.Slot, Class: e.AllowedClasses.FirstOrDefault(c => c != null)))
            .ToList();

        int created = 0;

        foreach (var family in families)
        {
            var byRarity = family.GroupBy(e => (int)e.Rarity).ToDictionary(g => g.Key, g => g.First());
            var originals = byRarity.Values.OrderBy(e => (int)e.Rarity).ToList();

            for (int tier = 1; tier <= 4; tier++)
            {
                if (byRarity.ContainsKey(tier)) continue;

                EquipmentData source = originals.LastOrDefault(e => (int)e.Rarity < tier) ?? originals[0];
                EquipmentData item = CreateItem(source, tier);
                byRarity[tier] = item;
                Append(items, "allItems", item);
                created++;

                CraftingRecipeData baseRecipe = recipes.GetAll().FirstOrDefault(r => r != null && r.Output == source);
                if (baseRecipe == null)
                {
                    Debug.LogWarning($"[Equipo] '{source.ItemName}' no tiene receta: '{item.ItemName}' quedó sin receta.");
                    continue;
                }

                // Como en las armas: cada nivel pide el objeto del nivel anterior.
                var ingredients = new List<(ItemData item, int quantity)>();
                if (byRarity.TryGetValue(tier - 1, out EquipmentData previous))
                    ingredients.Add((previous, 1));

                foreach (var ingredient in baseRecipe.Ingredients)
                    if (!(ingredient.item is EquipmentData))
                        ingredients.Add((ingredient.item, ingredient.quantity * MaterialFactor[tier]));

                AddExtra(ingredients, jade, Jade[tier]);
                AddExtra(ingredients, gold, GoldIngot[tier]);
                AddExtra(ingredients, diamond, Diamond[tier]);

                Append(recipes, "allRecipes",
                       CreateRecipe(item, ingredients, Mathf.Max(10, baseRecipe.GoldCost) * GoldFactor[tier]));
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[Equipo] Listo: {created} objetos nuevos.");
    }

    private static EquipmentData CreateItem(EquipmentData source, int tier)
    {
        var item = Object.Instantiate(source);
        var serialized = new SerializedObject(item);
        serialized.FindProperty("itemName").stringValue = $"{source.ItemName} {Suffix[tier]}";
        serialized.FindProperty("rarity").enumValueIndex = tier;
        serialized.FindProperty("price").intValue = 0;

        float scale = StatScale[tier] / StatScale[(int)source.Rarity];
        var modifiers = serialized.FindProperty("modifiers");

        for (int i = 0; i < modifiers.arraySize; i++)
        {
            var modifier = modifiers.GetArrayElementAtIndex(i);
            var value = modifier.FindPropertyRelative("value");
            bool percent = modifier.FindPropertyRelative("percent").boolValue;
            float scaled = value.floatValue * scale;
            value.floatValue = percent ? Mathf.Round(scaled * 1000f) / 1000f : Mathf.Max(1f, Mathf.Round(scaled));
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.CreateAsset(item, $"{ItemFolder}/{source.name}_{(ItemRarity)tier}.asset");
        return item;
    }

    private static CraftingRecipeData CreateRecipe(ItemData output, List<(ItemData item, int quantity)> ingredients, int goldCost)
    {
        var recipe = ScriptableObject.CreateInstance<CraftingRecipeData>();
        var serialized = new SerializedObject(recipe);
        serialized.FindProperty("outputItem").objectReferenceValue = output;
        serialized.FindProperty("outputQuantity").intValue = 1;
        serialized.FindProperty("goldCost").intValue = goldCost;

        var list = serialized.FindProperty("ingredients");
        list.arraySize = ingredients.Count;

        for (int i = 0; i < ingredients.Count; i++)
        {
            var element = list.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("item").objectReferenceValue = ingredients[i].item;
            element.FindPropertyRelative("quantity").intValue = ingredients[i].quantity;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.CreateAsset(recipe, $"{RecipeFolder}/Recipe_{output.name}.asset");
        return recipe;
    }

    private static void AddExtra(List<(ItemData item, int quantity)> list, ItemData material, int amount)
    {
        if (amount <= 0) return;

        int index = list.FindIndex(i => i.item == material);
        if (index < 0) list.Add((material, amount));
        else list[index] = (material, list[index].quantity + amount);
    }

    // Siempre al final, para no cambiar los ID de lo que ya existía.
    private static void Append(Object database, string listName, Object entry)
    {
        var serialized = new SerializedObject(database);
        var list = serialized.FindProperty(listName);
        list.arraySize++;
        list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = entry;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(database);
    }

    private static T FindSingle<T>() where T : Object
        => AssetDatabase.FindAssets($"t:{typeof(T).Name}")
            .Select(g => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(g)))
            .FirstOrDefault(a => a != null);

    private static ItemData FindMaterial(string name)
        => AssetDatabase.FindAssets($"{name} t:ItemData")
            .Select(g => AssetDatabase.LoadAssetAtPath<ItemData>(AssetDatabase.GUIDToAssetPath(g)))
            .FirstOrDefault(a => a != null && a.name == name);

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        EnsureFolder(path.Substring(0, slash));
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
