using System;
using System.Collections.Generic;
using Stopwatch = System.Diagnostics.Stopwatch;
using Unity.Collections;
using Unity.Jobs;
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
    public bool autoGenerateOnStart = true;
    public bool configureGravityBody = true;

    public event Action<ProceduralPlanet> Generated;
    public event Action<ProceduralPlanet> Cleared;

    public IReadOnlyList<PlanetFace> Faces => faces;
    public Transform GeneratedRoot => generatedRoot;

    [SerializeField, HideInInspector]
    private Transform generatedRoot;

    private readonly List<PlanetFace> faces = new List<PlanetFace>();
    private readonly PlanetMeshGenerator meshGenerator = new PlanetMeshGenerator();
    private Material fallbackTerrainMaterial;
    private Material fallbackWaterMaterial;
    private Rigidbody planetRigidbody;
    private CelestialBody celestialBody;
    private GravityBody gravityBody;

#if UNITY_EDITOR
    private bool editorRegenerationQueued;
#endif

    private void Start()
    {
        if (settings != null && autoGenerateOnStart && settings.generateOnStart && settings.bodyKind == PlanetSettings.BodyKind.RockyPlanet)
            Generate();
    }

    [ContextMenu("Generate Planet")]
    public void Generate()
    {
        Stopwatch totalStopwatch = Stopwatch.StartNew();

        if (settings == null)
        {
            Debug.LogWarning("ProceduralPlanet cannot generate without PlanetSettings.", this);
            return;
        }

        if (settings.bodyKind != PlanetSettings.BodyKind.RockyPlanet)
        {
            Debug.LogWarning("ProceduralPlanet can only generate RockyPlanet settings.", this);
            return;
        }

        Stopwatch stageStopwatch = Stopwatch.StartNew();
        Clear();
        double clearMilliseconds = stageStopwatch.Elapsed.TotalMilliseconds;

        stageStopwatch.Restart();
        generatedRoot = new GameObject(GeneratedRootName).transform;
        generatedRoot.SetParent(transform, false);

        ConfigureWorldComponents();
        double setupMilliseconds = stageStopwatch.Elapsed.TotalMilliseconds;

        PlanetMeshBuildStats terrainStats = GenerateTerrain(out double colliderMilliseconds);

        PlanetMeshBuildStats waterStats = default;
        bool waterGenerated = settings.generateWater;
        if (settings.generateWater)
            waterStats = GenerateWater();

        bool atmosphereConfigured = settings.atmosphereProfile != null;

        stageStopwatch.Restart();
        WireSceneReferences();
        double wiringMilliseconds = stageStopwatch.Elapsed.TotalMilliseconds;

        totalStopwatch.Stop();
        LogGenerationTimings(
            totalStopwatch.Elapsed.TotalMilliseconds,
            clearMilliseconds,
            setupMilliseconds,
            terrainStats,
            waterStats,
            waterGenerated,
            atmosphereConfigured,
            colliderMilliseconds,
            wiringMilliseconds);

        Generated?.Invoke(this);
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
        Cleared?.Invoke(this);
    }

    [ContextMenu("Regenerate Planet")]
    public void Regenerate()
    {
        Generate();
    }

    private PlanetMeshBuildStats GenerateTerrain(out double colliderMilliseconds)
    {
        Material material = ResolveTerrainMaterial();
        Vector3[] faceNormals = PlanetMeshGenerator.CubeFaceNormals;
        Mesh[] meshes = meshGenerator.GenerateTerrainFaceMeshes(
            settings.terrainResolution,
            settings.radius,
            settings,
            out PlanetMeshBuildStats stats);

        Stopwatch colliderStopwatch = Stopwatch.StartNew();

        PrebakeFaceColliderMeshes(meshes);

        for (int i = 0; i < faceNormals.Length; i++)
        {
            Vector3 faceNormal = faceNormals[i];
            PlanetFace face = CreateFace(faceNormal, i, material);
            Mesh mesh = meshes[i];
            face.MeshFilter.sharedMesh = mesh;
            ConfigureTerrainCollider(face, mesh);
            faces.Add(face);
        }

        colliderStopwatch.Stop();
        colliderMilliseconds = colliderStopwatch.Elapsed.TotalMilliseconds;
        return stats;
    }

    private void PrebakeFaceColliderMeshes(Mesh[] meshes)
    {
        if (!settings.addTerrainColliders || meshes == null || meshes.Length == 0)
            return;

        NativeArray<EntityId> meshIds = new NativeArray<EntityId>(meshes.Length, Allocator.TempJob);
        try
        {
            for (int i = 0; i < meshes.Length; i++)
                meshIds[i] = meshes[i] != null ? meshes[i].GetEntityId() : default;

            new BakeFaceColliderJob { MeshIds = meshIds }.Schedule(meshIds.Length, 1).Complete();
        }
        finally
        {
            meshIds.Dispose();
        }
    }

    private struct BakeFaceColliderJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<EntityId> MeshIds;

        public void Execute(int index)
        {
            EntityId meshId = MeshIds[index];
            if (!meshId.Equals(default(EntityId)))
                Physics.BakeMesh(meshId, false);
        }
    }

    private PlanetMeshBuildStats GenerateWater()
    {
        GameObject waterObject = new GameObject("Water");
        waterObject.transform.SetParent(generatedRoot, false);

        MeshFilter meshFilter = waterObject.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = waterObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = ResolveWaterMaterial();

        float waterRadius = settings.radius + settings.waterLevelOffset;
        meshFilter.sharedMesh = meshGenerator.GenerateWaterMesh(settings.waterResolution, waterRadius, out PlanetMeshBuildStats stats);
        return stats;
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

        if (configureGravityBody)
        {
            gravityBody = GetComponent<GravityBody>();
            if (gravityBody == null)
                gravityBody = gameObject.AddComponent<GravityBody>();

            Universe manager = Universe.EnsureExists();
            UniversePresenter.EnsureExists();
            Vector3d universePosition = manager.UnprojectFromUnity(transform.position);
            gravityBody.Configure(settings, transform, settings.radius, settings.bodyMass);
            gravityBody.ResetState(universePosition, Vector3d.zero, transform.rotation, Vector3d.zero);
        }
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

        if (gravityBody != null)
        {
            PlayerBody[] players = FindObjectsByType<PlayerBody>(FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i].Owner == null)
                    players[i].SetReferenceBody(gravityBody);
            }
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
        if (celestialBody == null || celestialBody.atmosphere == null)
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

    private void LogGenerationTimings(
        double totalMilliseconds,
        double clearMilliseconds,
        double setupMilliseconds,
        PlanetMeshBuildStats terrainStats,
        PlanetMeshBuildStats waterStats,
        bool waterGenerated,
        bool atmosphereConfigured,
        double colliderMilliseconds,
        double wiringMilliseconds)
    {
        string waterText = waterGenerated
            ? $"water setup: {waterStats.SetupMilliseconds:0.00} ms | water jobs: {waterStats.JobMilliseconds:0.00} ms | water apply: {waterStats.ApplyMilliseconds:0.00} ms"
            : "water: skipped";

        string atmosphereText = atmosphereConfigured
            ? "atmosphere: fullscreen volumetric"
            : "atmosphere: skipped";

        Debug.Log(
            $"Planet generated in {totalMilliseconds:0.00} ms | clear: {clearMilliseconds:0.00} ms | setup: {setupMilliseconds:0.00} ms | "
            + $"terrain setup: {terrainStats.SetupMilliseconds:0.00} ms | terrain jobs: {terrainStats.JobMilliseconds:0.00} ms | terrain apply: {terrainStats.ApplyMilliseconds:0.00} ms | "
            + $"{waterText} | {atmosphereText} | colliders: {colliderMilliseconds:0.00} ms | wiring: {wiringMilliseconds:0.00} ms",
            this);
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
            if (IsGeneratedPlanetMesh(meshFilters[i].sharedMesh))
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

    private bool IsGeneratedPlanetMesh(Mesh mesh)
    {
        return mesh != null
            && (mesh.name.StartsWith("Planet Terrain Face", StringComparison.Ordinal)
                || mesh.name == "Planet Water"
                || mesh.name == "Planet Atmosphere Shell");
    }

    private void DestroyGeneratedObject(UnityEngine.Object objectToDestroy)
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
