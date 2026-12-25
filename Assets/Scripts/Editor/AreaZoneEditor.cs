using UnityEditor;

/// <summary>Muestra solo los campos de tamaño de la forma elegida.</summary>
[CustomEditor(typeof(AreaZone))]
[CanEditMultipleObjects]
public class AreaZoneEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        SerializedProperty shape = serializedObject.FindProperty("shape");
        bool mixed = shape.hasMultipleDifferentValues;
        bool isCircle = shape.enumValueIndex == (int)AreaZone.ZoneShape.Circle;

        SerializedProperty property = serializedObject.GetIterator();
        for (bool children = true; property.NextVisible(children); children = false)
        {
            if (property.name == "m_Script") continue;
            if (property.name == "radius" && !mixed && !isCircle) continue;
            if ((property.name == "width" || property.name == "length") && !mixed && isCircle) continue;

            EditorGUILayout.PropertyField(property, true);
        }

        serializedObject.ApplyModifiedProperties();
    }
}
