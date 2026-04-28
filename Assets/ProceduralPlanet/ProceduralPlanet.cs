using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

#if UNITY_EDITOR
using UnityEditor;
#endif

public class ProceduralPlanet : MonoBehaviour
{
    private const string GeneratedRootName = "Generated Planet";
    private const string TerrainMaterialShaderName = "ForMankind/Procedural Planet Vertex Color";
    private const string WaterMaterialShaderName = "ForMankind/Procedural Planet Water";

    public PlanetSettings settings;

    [SerializeField, HideInInspector]
    private Transform generatedRoot;

    private readonly List<PlanetFace> faces = new List<PlanetFace>();
    private readonly PlanetMeshGenerator meshGenerator = new PlanetMeshGenerator();
    private Material fallbackTerrainMaterial;
    private Material fallbackWaterMaterial;
    private Rigidbody planetRigidbody;
    private CelestialBody celestialBody;

#if UNITY_EDITOR
    private bool editorRegenerationQueued;
#endif

    private void Start()
    {
        if (settings != null && settings.generateOnStart)
            Generate();
    }

    [ContextMenu("Generate Planet")]
    public void Generate()
    {
        if (settings == null)
        {
            Debug.LogWarning("ProceduralPlanet cannot generate without PlanetSettings.", this);
            return;
        }

        Clear();
        generatedRoot = new GameObject(GeneratedRootName).transform;
        generatedRoot.SetParent(transform, false);

        ConfigureWorldComponents();

        TerrainEvaluator terrainEvaluator = new TerrainEvaluator(settings.noise);
        GenerateTerrain(terrainEvaluator);

        if (settings.generateWater)
            GenerateWater();

        WireSceneReferences();
    }

    [ContextMenu("Clear Planet")]
    public void Clear()
    {
        faces.Clear();

        if (generatedRoot == null)
        {
            Transform existingRoot = transform.Find(GeneratedRootName);
            if (existingRoot != null)
                generatedRoot = existingRoot;
        }

        if (generatedRoot == null)
            return;

        DestroyGeneratedAssets();
        DestroyGeneratedObject(generatedRoot.gameObject);
        generatedRoot = null;
    }

    [ContextMenu("Regenerate Planet")]
    public void Regenerate()
    {
        Generate();
    }

    private void GenerateTerrain(TerrainEvaluator terrainEvaluator)
    {
        Material material = ResolveTerrainMaterial();
        Vector3[] faceNormals = PlanetMeshGenerator.CubeFaceNormals;

        for (int i = 0; i < faceNormals.Length; i++)
        {
            Vector3 faceNormal = faceNormals[i];
            PlanetFace face = CreateFace(faceNormal, i, material);
            PlanetMeshData meshData = meshGenerator.GenerateTerrainFace(
                faceNormal,
                Vector2.zero,
                Vector2.one,
                settings.terrainResolution,
                settings.radius,
                terrainEvaluator,
                settings);

            Mesh mesh = CreateMesh($"Planet Terrain Face {i}", meshData);
            face.MeshFilter.sharedMesh = mesh;
            ConfigureTerrainCollider(face, mesh);
            faces.Add(face);
        }
    }

    private void GenerateWater()
    {
        GameObject waterObject = new GameObject("Water");
        waterObject.transform.SetParent(generatedRoot, false);

        MeshFilter meshFilter = waterObject.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = waterObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = ResolveWaterMaterial();

        float waterRadius = settings.radius + settings.waterLevelOffset;
        PlanetMeshData meshData = meshGenerator.GenerateWaterSphere(settings.waterResolution, waterRadius);
        meshFilter.sharedMesh = CreateMesh("Planet Water", meshData);
    }

    private PlanetFace CreateFace(Vector3 faceNormal, int index, Material material)
    {
        GameObject faceObject = new GameObject($"Terrain Face {index} {faceNormal}");
        faceObject.transform.SetParent(generatedRoot, false);

        MeshFilter meshFilter = faceObject.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = faceObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;

        return new PlanetFace
        {
            FaceNormal = faceNormal,
            UvMin = Vector2.zero,
            UvMax = Vector2.one,
            LodLevel = 0,
            Resolution = settings.terrainResolution,
            GameObject = faceObject,
            MeshFilter = meshFilter,
            MeshRenderer = meshRenderer
        };
    }

    private void ConfigureWorldComponents()
    {
        if (!settings.configureCelestialBody)
            return;

        planetRigidbody = GetComponent<Rigidbody>();
        if (planetRigidbody == null)
            planetRigidbody = gameObject.AddComponent<Rigidbody>();

        planetRigidbody.mass = settings.bodyMass;
        planetRigidbody.useGravity = false;
        planetRigidbody.isKinematic = true;
        planetRigidbody.linearDamping = 0f;
        planetRigidbody.angularDamping = 0f;
        planetRigidbody.maxLinearVelocity = 10000f;

        celestialBody = GetComponent<CelestialBody>();
        if (celestialBody == null)
            celestialBody = gameObject.AddComponent<CelestialBody>();

        celestialBody.radius = settings.radius;
        celestialBody.atmosphere = settings.atmosphereProfile;
        celestialBody.RefreshBodyReference();
    }

    private void ConfigureTerrainCollider(PlanetFace face, Mesh mesh)
    {
        if (!settings.addTerrainColliders)
            return;

        face.GameObject.layer = settings.terrainLayer;

        MeshCollider meshCollider = face.GameObject.AddComponent<MeshCollider>();
        meshCollider.sharedMesh = mesh;
    }

    private void WireSceneReferences()
    {
        if (settings.configureAtmosphereControllers)
            ConfigureAtmosphereControllers();

        if (!settings.autoWireSceneReferences || planetRigidbody == null)
            return;

        PlanetWalker[] walkers = FindObjectsByType<PlanetWalker>(FindObjectsSortMode.None);
        for (int i = 0; i < walkers.Length; i++)
        {
            if (walkers[i].planet == null)
                walkers[i].planet = transform;
        }

        Gravity[] gravityReceivers = FindObjectsByType<Gravity>(FindObjectsSortMode.None);
        for (int i = 0; i < gravityReceivers.Length; i++)
        {
            if (gravityReceivers[i].gameObject != gameObject && gravityReceivers[i].Attractor == null)
                gravityReceivers[i].SetBody(planetRigidbody);
        }

        PerfectOrbitStarter[] orbitStarters = FindObjectsByType<PerfectOrbitStarter>(FindObjectsSortMode.None);
        for (int i = 0; i < orbitStarters.Length; i++)
        {
            if (orbitStarters[i].planetRigidbody == null)
                orbitStarters[i].planetRigidbody = planetRigidbody;
        }

        Trajectory[] trajectories = FindObjectsByType<Trajectory>(FindObjectsSortMode.None);
        for (int i = 0; i < trajectories.Length; i++)
        {
            if (trajectories[i].planetRigidbody == null)
                trajectories[i].planetRigidbody = planetRigidbody;
        }

        ShipController[] ships = FindObjectsByType<ShipController>(FindObjectsSortMode.None);
        for (int i = 0; i < ships.Length; i++)
        {
            if (ships[i].centralBody == null)
                ships[i].centralBody = transform;
        }
    }

    private void ConfigureAtmosphereControllers()
    {
        if (celestialBody == null)
            return;

        if (settings.addAtmosphereControllerToMainCamera && Camera.main != null)
        {
            AtmosphereController mainCameraController = Camera.main.GetComponent<AtmosphereController>();
            if (mainCameraController == null)
                mainCameraController = Camera.main.gameObject.AddComponent<AtmosphereController>();

            mainCameraController.SetCurrentBody(celestialBody);
        }

        AtmosphereController[] controllers = FindObjectsByType<AtmosphereController>(FindObjectsSortMode.None);
        for (int i = 0; i < controllers.Length; i++)
            controllers[i].SetCurrentBody(celestialBody);
    }

    private Mesh CreateMesh(string meshName, PlanetMeshData meshData)
    {
        Mesh mesh = new Mesh
        {
            name = meshName,
            indexFormat = meshData.Vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
        };

        mesh.vertices = meshData.Vertices;
        mesh.triangles = meshData.Triangles;
        mesh.normals = meshData.Normals;
        mesh.uv = meshData.UVs;
        mesh.colors = meshData.Colors;
        mesh.RecalculateBounds();
        return mesh;
    }

    private Material ResolveTerrainMaterial()
    {
        if (settings.terrainMaterial != null)
            return settings.terrainMaterial;

        Shader shader = Shader.Find(TerrainMaterialShaderName);
        if (shader == null)
            return null;

        fallbackTerrainMaterial = new Material(shader)
        {
            name = "Generated Procedural Planet Terrain Material"
        };
        return fallbackTerrainMaterial;
    }

    private Material ResolveWaterMaterial()
    {
        if (settings.waterMaterial != null)
            return settings.waterMaterial;

        Shader shader = Shader.Find(WaterMaterialShaderName);
        if (shader == null)
            return null;

        fallbackWaterMaterial = new Material(shader)
        {
            name = "Generated Procedural Planet Water Material"
        };
        return fallbackWaterMaterial;
    }

    private void DestroyGeneratedAssets()
    {
        MeshFilter[] meshFilters = generatedRoot.GetComponentsInChildren<MeshFilter>();
        for (int i = 0; i < meshFilters.Length; i++)
        {
            if (meshFilters[i].sharedMesh != null)
                DestroyGeneratedObject(meshFilters[i].sharedMesh);
        }

        if (fallbackTerrainMaterial != null)
        {
            DestroyGeneratedObject(fallbackTerrainMaterial);
            fallbackTerrainMaterial = null;
        }

        if (fallbackWaterMaterial != null)
        {
            DestroyGeneratedObject(fallbackWaterMaterial);
            fallbackWaterMaterial = null;
        }
    }

    private void DestroyGeneratedObject(Object objectToDestroy)
    {
        if (Application.isPlaying)
            Destroy(objectToDestroy);
        else
            DestroyImmediate(objectToDestroy);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying || settings == null || !settings.autoRegenerateInEditor || editorRegenerationQueued)
            return;

        editorRegenerationQueued = true;
        EditorApplication.delayCall += DelayedEditorRegenerate;
    }

    private void DelayedEditorRegenerate()
    {
        EditorApplication.delayCall -= DelayedEditorRegenerate;
        editorRegenerationQueued = false;

        if (this == null || Application.isPlaying || settings == null || !settings.autoRegenerateInEditor)
            return;

        Generate();
    }
#endif
}
