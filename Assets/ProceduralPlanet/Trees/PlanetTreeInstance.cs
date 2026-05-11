using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlanetTreeInstance : MonoBehaviour
{
    public PlanetTreeSystem TreeSystem { get; private set; }
    public ProceduralPlanet Planet { get; private set; }
    public int InstanceId { get; private set; } = -1;
    public int DefinitionIndex { get; private set; } = -1;
    public int VariantIndex { get; private set; } = -1;
    public string DefinitionName { get; private set; }
    public Color GroundColor { get; private set; }
    public Color LeafColor { get; private set; }
    public Color TrunkColor { get; private set; }

    public void Initialize(
        PlanetTreeSystem treeSystem,
        ProceduralPlanet planet,
        int instanceId,
        int definitionIndex,
        int variantIndex,
        string definitionName,
        Color groundColor,
        Color leafColor,
        Color trunkColor)
    {
        TreeSystem = treeSystem;
        Planet = planet;
        InstanceId = instanceId;
        DefinitionIndex = definitionIndex;
        VariantIndex = variantIndex;
        DefinitionName = definitionName;
        GroundColor = groundColor;
        LeafColor = leafColor;
        TrunkColor = trunkColor;
    }

    public void RemoveFromPlanet()
    {
        if (TreeSystem != null && InstanceId >= 0)
            TreeSystem.RemoveTreeInstance(InstanceId);
    }
}
