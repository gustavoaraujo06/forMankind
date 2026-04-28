using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ProceduralPlanet))]
public class ProceduralPlanetEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        ProceduralPlanet planet = (ProceduralPlanet)target;

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Generate"))
                planet.Generate();

            if (GUILayout.Button("Clear"))
                planet.Clear();

            if (GUILayout.Button("Regenerate"))
                planet.Regenerate();
        }
    }
}
