using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class ProceduralTreePreview : MonoBehaviour
{
    private const string GeneratedLodPrefix = "Generated Tree LOD";

    public TreeSettings settings;
    public int seed = 12345;
    public bool regenerateOnValidate = true;
    public bool generateLODGroup;
    [Min(0)] public int previewLOD;
    public bool logMeshStatistics = true;
    public Material material;

    private readonly List<Mesh> generatedMeshes = new List<Mesh>();
    private Material generatedMaterial;
    private TreeSettings fallbackSettings;

    private void OnEnable()
    {
        Generate();
    }

    private void OnValidate()
    {
        if (regenerateOnValidate && isActiveAndEnabled)
            Generate();
    }

    private void OnDisable()
    {
        DestroyGeneratedContent();
        DestroyGeneratedObject(generatedMaterial);
        DestroyGeneratedObject(fallbackSettings);
        generatedMaterial = null;
        fallbackSettings = null;
    }

    [ContextMenu("Generate Tree")]
    public void Generate()
    {
        DestroyGeneratedContent();

        TreeSettings activeSettings = GetActiveSettings();
        MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
        MeshFilter meshFilter = GetComponent<MeshFilter>();

        if (generateLODGroup)
        {
            Mesh[] lodMeshes = ProceduralTreeGenerator.GenerateLODMeshes(activeSettings, seed);
            generatedMeshes.AddRange(lodMeshes);
            LogMeshStatistics(activeSettings, lodMeshes);
            meshFilter.sharedMesh = null;
            meshRenderer.enabled = false;
            BuildLODGroup(activeSettings, lodMeshes);
        }
        else
        {
            Mesh[] lodMeshes = ProceduralTreeGenerator.GenerateLODMeshes(activeSettings, seed);
            generatedMeshes.AddRange(lodMeshes);
            LogMeshStatistics(activeSettings, lodMeshes);
            int lodIndex = Mathf.Clamp(previewLOD, 0, generatedMeshes.Count - 1);
            meshFilter.sharedMesh = generatedMeshes[lodIndex];
            meshRenderer.enabled = true;
            meshRenderer.sharedMaterial = ResolveMaterial(meshRenderer);
        }
    }

    [ContextMenu("Regenerate Random Seed")]
    public void RegenerateRandomSeed()
    {
        seed = Random.Range(1, int.MaxValue);
        Generate();
    }

    [ContextMenu("Clear Generated Tree")]
    public void ClearGeneratedTree()
    {
        DestroyGeneratedContent();
        MeshFilter meshFilter = GetComponent<MeshFilter>();
        MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
        meshFilter.sharedMesh = null;
        meshRenderer.enabled = true;
    }

    private void BuildLODGroup(TreeSettings activeSettings, Mesh[] lodMeshes)
    {
        if (lodMeshes == null || lodMeshes.Length == 0)
            return;

        LODGroup lodGroup = GetComponent<LODGroup>();
        if (lodGroup == null)
            lodGroup = gameObject.AddComponent<LODGroup>();

        LOD[] lods = new LOD[lodMeshes.Length];
        for (int i = 0; i < lodMeshes.Length; i++)
        {
            GameObject child = new GameObject($"{GeneratedLodPrefix}{i}");
            child.hideFlags = HideFlags.DontSave;
            child.transform.SetParent(transform, false);

            MeshFilter childFilter = child.AddComponent<MeshFilter>();
            MeshRenderer childRenderer = child.AddComponent<MeshRenderer>();
            childFilter.sharedMesh = lodMeshes[i];
            childRenderer.sharedMaterial = ResolveMaterial(GetComponent<MeshRenderer>());

            float transition = GetTransitionHeight(activeSettings, i);
            lods[i] = new LOD(transition, new Renderer[] { childRenderer });
        }

        lodGroup.SetLODs(lods);
        lodGroup.RecalculateBounds();
    }

    private TreeSettings GetActiveSettings()
    {
        if (settings != null)
            return settings;

        if (fallbackSettings == null)
            fallbackSettings = TreeSettings.CreateRuntimeDefault();

        return fallbackSettings;
    }

    private float GetTransitionHeight(TreeSettings activeSettings, int index)
    {
        if (activeSettings.lod == null || activeSettings.lod.levels == null || activeSettings.lod.levels.Length == 0)
            return Mathf.Lerp(0.55f, 0.04f, index / 3f);

        index = Mathf.Clamp(index, 0, activeSettings.lod.levels.Length - 1);
        TreeLODLevelSettings level = activeSettings.lod.levels[index];
        return level != null ? level.screenRelativeTransitionHeight : Mathf.Lerp(0.55f, 0.04f, index / 3f);
    }

    private void LogMeshStatistics(TreeSettings activeSettings, Mesh[] lodMeshes)
    {
        if (!logMeshStatistics || lodMeshes == null)
            return;

        for (int i = 0; i < lodMeshes.Length; i++)
        {
            Mesh mesh = lodMeshes[i];
            if (mesh == null)
                continue;

            TreeLODLevelSettings level = GetLODSettings(activeSettings, i);
            int triangleCount = mesh.triangles.Length / 3;
            int vertexCount = mesh.vertexCount;
            string lodName = level != null ? level.name : $"LOD{i}";

            if (level != null && level.maxTriangleBudget > 0 && triangleCount > level.maxTriangleBudget)
            {
                Debug.LogWarning(
                    $"{name} generated {lodName} over budget: {triangleCount} triangles / {vertexCount} vertices. Budget: {level.maxTriangleBudget} triangles.",
                    this);
            }
            else
            {
                Debug.Log($"{name} generated {lodName}: {triangleCount} triangles / {vertexCount} vertices.", this);
            }
        }
    }

    private TreeLODLevelSettings GetLODSettings(TreeSettings activeSettings, int index)
    {
        if (activeSettings == null || activeSettings.lod == null || activeSettings.lod.levels == null || activeSettings.lod.levels.Length == 0)
            return null;

        return activeSettings.lod.levels[Mathf.Clamp(index, 0, activeSettings.lod.levels.Length - 1)];
    }

    private Material ResolveMaterial(MeshRenderer meshRenderer)
    {
        if (material != null)
            return material;

        if (meshRenderer != null && meshRenderer.sharedMaterial != null)
            return meshRenderer.sharedMaterial;

        return GetOrCreateVertexColorMaterial();
    }

    private Material GetOrCreateVertexColorMaterial()
    {
        if (generatedMaterial != null)
            return generatedMaterial;

        Shader shader = Shader.Find("ForMankind/Procedural Planet Vertex Color");
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Lit");

        generatedMaterial = new Material(shader)
        {
            name = "Generated Tree Vertex Color Material",
            hideFlags = HideFlags.DontSave
        };
        return generatedMaterial;
    }

    private void DestroyGeneratedContent()
    {
        DestroyGeneratedLODChildren();

        for (int i = 0; i < generatedMeshes.Count; i++)
            DestroyGeneratedObject(generatedMeshes[i]);

        generatedMeshes.Clear();

        LODGroup lodGroup = GetComponent<LODGroup>();
        if (lodGroup != null)
            lodGroup.SetLODs(System.Array.Empty<LOD>());
    }

    private void DestroyGeneratedLODChildren()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.name.StartsWith(GeneratedLodPrefix))
                DestroyGeneratedObject(child.gameObject);
        }
    }

    private void DestroyGeneratedObject(Object target)
    {
        if (target == null)
            return;

        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }
}
