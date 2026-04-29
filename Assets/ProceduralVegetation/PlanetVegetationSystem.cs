using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class PlanetVegetationSystem : MonoBehaviour
{
    private const string VertexColorShaderName = "ForMankind/Procedural Planet Vertex Color";
    private const int MaxInstancedMatrices = 1023;

    public ProceduralPlanet planet;
    public VegetationSettings settings;
    public Camera targetCamera;
    public bool generateOnPlanetGenerated = true;
    public bool renderVegetation = true;
    public bool logGenerationDiagnostics = true;
    public bool drawDebugGizmos;
    [Min(0.1f)] public float debugGizmoRadius = 10f;

    private readonly TreeVariationLibrary treeLibrary = new TreeVariationLibrary();
    private readonly List<VegetationChunk> chunks = new List<VegetationChunk>();
    private readonly List<VegetationInstanceData> allInstances = new List<VegetationInstanceData>();
    private readonly Dictionary<VegetationBatchKey, List<Matrix4x4>> renderBatches = new Dictionary<VegetationBatchKey, List<Matrix4x4>>();
    private readonly Matrix4x4[] drawMatrices = new Matrix4x4[MaxInstancedMatrices];
    private readonly List<UnityEngine.Object> runtimeFallbackObjects = new List<UnityEngine.Object>();

    private Material fallbackMaterial;
    private Material runtimeInstancedMaterial;
    private Material instancingSourceMaterial;
    private VegetationSettings runtimeFallbackSettings;
    private int vegetationSeed;
    private VegetationGenerationStats generationStats;

    public int InstanceCount => allInstances.Count;
    public int ChunkCount => chunks.Count;

    private void Awake()
    {
        if (planet == null)
            planet = GetComponent<ProceduralPlanet>();
    }

    private void OnEnable()
    {
        if (planet == null)
            planet = GetComponent<ProceduralPlanet>();

        SubscribeToPlanet();
    }

    private void OnDisable()
    {
        UnsubscribeFromPlanet();
        ClearVegetation();
        DestroyRuntimeFallbackObjects();
    }

    private void Start()
    {
        if (!generateOnPlanetGenerated || allInstances.Count > 0)
            return;

        if (planet == null)
            planet = GetComponent<ProceduralPlanet>();

        if (planet != null && planet.GeneratedRoot != null)
            GenerateVegetation();
    }

    private void Update()
    {
        if (renderVegetation && allInstances.Count > 0)
            RenderVegetation();
    }

    [ContextMenu("Generate Vegetation")]
    public void GenerateVegetation()
    {
        if (planet == null)
            planet = GetComponent<ProceduralPlanet>();

        if (planet == null || planet.settings == null)
        {
            Debug.LogWarning("PlanetVegetationSystem cannot generate without a ProceduralPlanet and PlanetSettings.", this);
            return;
        }

        VegetationSettings activeSettings = GetGenerationSettings();
        if (!HasUsableRules(activeSettings))
        {
            Debug.LogWarning("PlanetVegetationSystem has no usable vegetation rules. Assign at least one VegetationRuleSet in VegetationSettings.rules.", this);
            return;
        }

        ClearVegetation();
        generationStats = default;

        Material material = ResolveMaterial(activeSettings);
        if (material == null)
        {
            Debug.LogWarning("PlanetVegetationSystem could not resolve a vegetation material.", this);
            return;
        }

        vegetationSeed = VegetationHash.Combine(planet.settings.noise.seed, activeSettings.vegetationSeedOffset);
        treeLibrary.Generate(activeSettings.rules, vegetationSeed, material);

        PlanetSurfaceSampler sampler = new PlanetSurfaceSampler(planet.transform, planet.settings, activeSettings.normalSampleStep);
        GenerateChunks(activeSettings, sampler);

        if (logGenerationDiagnostics)
            LogGenerationDiagnostics();
    }

    [ContextMenu("Clear Vegetation")]
    public void ClearVegetation()
    {
        chunks.Clear();
        allInstances.Clear();
        renderBatches.Clear();
        treeLibrary.Clear();
    }

    [ContextMenu("Log Nearest Vegetation Instance")]
    public void LogNearestVegetationInstance()
    {
        if (allInstances.Count == 0)
        {
            Debug.Log("No vegetation instances have been generated.", this);
            return;
        }

        Camera activeCamera = targetCamera != null ? targetCamera : Camera.main;
        Vector3 referencePosition = activeCamera != null ? activeCamera.transform.position : transform.position;
        int nearestIndex = 0;
        float nearestDistanceSqr = float.MaxValue;

        for (int i = 0; i < allInstances.Count; i++)
        {
            float distanceSqr = (allInstances[i].Position - referencePosition).sqrMagnitude;
            if (distanceSqr >= nearestDistanceSqr)
                continue;

            nearestDistanceSqr = distanceSqr;
            nearestIndex = i;
        }

        VegetationInstanceData nearest = allInstances[nearestIndex];
        Debug.Log(
            $"Nearest vegetation instance: index {nearestIndex}, style {nearest.Style}, position {nearest.Position}, "
            + $"distance {Mathf.Sqrt(nearestDistanceSqr):0.00}, radius {nearest.Radius:0.00}, scale {nearest.Scale.x:0.00}.",
            this);
    }

    private void SubscribeToPlanet()
    {
        if (planet == null)
            return;

        planet.Generated -= HandlePlanetGenerated;
        planet.Cleared -= HandlePlanetCleared;
        planet.Generated += HandlePlanetGenerated;
        planet.Cleared += HandlePlanetCleared;
    }

    private void UnsubscribeFromPlanet()
    {
        if (planet == null)
            return;

        planet.Generated -= HandlePlanetGenerated;
        planet.Cleared -= HandlePlanetCleared;
    }

    private void HandlePlanetGenerated(ProceduralPlanet generatedPlanet)
    {
        planet = generatedPlanet;

        if (generateOnPlanetGenerated)
            GenerateVegetation();
    }

    private void HandlePlanetCleared(ProceduralPlanet clearedPlanet)
    {
        if (clearedPlanet == planet)
            ClearVegetation();
    }

    private void GenerateChunks(VegetationSettings activeSettings, PlanetSurfaceSampler sampler)
    {
        int chunksPerFace = Mathf.Max(1, activeSettings.chunksPerFace);
        int samplesPerAxis = Mathf.Max(1, activeSettings.samplesPerChunkAxis);
        int maxTreesTotal = Mathf.Max(1, activeSettings.maxTreesTotal);
        int maxTreesPerChunk = Mathf.Max(1, activeSettings.maxTreesPerChunk);
        int faceCount = PlanetMeshGenerator.CubeFaceNormals.Length;

        for (int faceIndex = 0; faceIndex < faceCount && allInstances.Count < maxTreesTotal; faceIndex++)
        {
            for (int chunkY = 0; chunkY < chunksPerFace && allInstances.Count < maxTreesTotal; chunkY++)
            {
                for (int chunkX = 0; chunkX < chunksPerFace && allInstances.Count < maxTreesTotal; chunkX++)
                {
                    VegetationChunk chunk = CreateChunk(faceIndex, chunkX, chunkY, chunksPerFace);
                    GenerateChunk(activeSettings, sampler, chunk, samplesPerAxis, maxTreesPerChunk, maxTreesTotal);

                    if (chunk.Instances.Count > 0)
                    {
                        chunk.Bounds = CalculateChunkBounds(chunk);
                        chunks.Add(chunk);
                    }
                }
            }
        }
    }

    private VegetationChunk CreateChunk(int faceIndex, int chunkX, int chunkY, int chunksPerFace)
    {
        float chunkSize = 1f / chunksPerFace;
        Vector2 uvMin = new Vector2(chunkX * chunkSize, chunkY * chunkSize);

        return new VegetationChunk
        {
            FaceIndex = faceIndex,
            Coord = new Vector2Int(chunkX, chunkY),
            UvMin = uvMin,
            UvMax = uvMin + Vector2.one * chunkSize
        };
    }

    private void GenerateChunk(
        VegetationSettings activeSettings,
        PlanetSurfaceSampler sampler,
        VegetationChunk chunk,
        int samplesPerAxis,
        int maxTreesPerChunk,
        int maxTreesTotal)
    {
        Vector2 uvSize = chunk.UvMax - chunk.UvMin;
        Vector2 cellSize = uvSize / samplesPerAxis;

        for (int y = 0; y < samplesPerAxis && chunk.Instances.Count < maxTreesPerChunk && allInstances.Count < maxTreesTotal; y++)
        {
            for (int x = 0; x < samplesPerAxis && chunk.Instances.Count < maxTreesPerChunk && allInstances.Count < maxTreesTotal; x++)
            {
                int sampleSeed = VegetationHash.Combine(vegetationSeed, chunk.FaceIndex, chunk.Coord.x, chunk.Coord.y, x, y);
                Vector2 jitter = VegetationHash.Jitter2D(sampleSeed);
                Vector2 uv = chunk.UvMin + new Vector2(x + jitter.x, y + jitter.y) * cellSize;
                Vector3 direction = sampler.CubeSphereDirection(chunk.FaceIndex, uv);
                PlanetSurfaceSample sample = sampler.Sample(direction);
                generationStats.Candidates++;

                if (!TryCreateInstance(activeSettings, sample, sampleSeed, out VegetationInstanceData instance))
                    continue;

                chunk.Instances.Add(instance);
                allInstances.Add(instance);
                generationStats.Accepted++;
            }
        }
    }

    private bool TryCreateInstance(
        VegetationSettings activeSettings,
        PlanetSurfaceSample sample,
        int sampleSeed,
        out VegetationInstanceData instance)
    {
        instance = default;

        if (!TrySelectRule(activeSettings, sample, sampleSeed, out VegetationRuleSet rule, out int selectedRuleIndex))
            return false;

        int variationIndex = VegetationHash.Range(VegetationHash.Combine(sampleSeed, selectedRuleIndex, 197), 0, Mathf.Max(1, rule.variationCount));
        TreeVariation variation = treeLibrary.GetVariation(rule.style, variationIndex);
        if (variation == null)
        {
            generationStats.RejectedNoVariation++;
            return false;
        }

        float scaleValue = VegetationHash.Range(VegetationHash.Combine(sampleSeed, 331), rule.minScale, rule.maxScale)
            * Mathf.Max(0.01f, activeSettings.globalScaleMultiplier);
        Vector3 position = sample.Position + sample.Normal * activeSettings.surfaceOffset;

        if (!HasEnoughSpacing(position, rule.minSpacing))
        {
            generationStats.RejectedSpacing++;
            return false;
        }

        float yaw = VegetationHash.Range(VegetationHash.Combine(sampleSeed, 557), 0f, 360f);
        Quaternion align = Quaternion.FromToRotation(Vector3.up, sample.Normal);
        Quaternion twist = Quaternion.AngleAxis(yaw, sample.Normal);

        instance = new VegetationInstanceData
        {
            Style = rule.style,
            VariationIndex = variationIndex,
            Position = position,
            Rotation = twist * align,
            Scale = Vector3.one * scaleValue,
            Radius = variation.Radius * scaleValue,
            Seed = sampleSeed
        };

        return true;
    }

    private bool TrySelectRule(
        VegetationSettings activeSettings,
        PlanetSurfaceSample sample,
        int sampleSeed,
        out VegetationRuleSet selectedRule,
        out int selectedRuleIndex)
    {
        selectedRule = null;
        selectedRuleIndex = -1;

        float totalWeight = 0f;
        float[] weights = new float[activeSettings.rules.Length];

        for (int i = 0; i < activeSettings.rules.Length; i++)
        {
            VegetationRuleSet rule = activeSettings.rules[i];
            if (rule == null || !IsValidForRule(sample, rule, false))
                continue;

            float densityMultiplier = EvaluateDensityMultiplier(activeSettings, sample.Direction, sampleSeed, i);
            float weight = Mathf.Clamp01(rule.density) * densityMultiplier;
            weights[i] = weight;
            totalWeight += weight;
        }

        if (totalWeight <= 0f)
        {
            CountRuleRejectReason(activeSettings, sample);
            return false;
        }

        float probabilityRoll = VegetationHash.Random01(VegetationHash.Combine(sampleSeed, 809));
        if (probabilityRoll > Mathf.Clamp01(totalWeight))
        {
            generationStats.RejectedDensity++;
            return false;
        }

        float selectionRoll = VegetationHash.Random01(VegetationHash.Combine(sampleSeed, 811)) * totalWeight;
        float cumulative = 0f;
        for (int i = 0; i < weights.Length; i++)
        {
            cumulative += weights[i];
            if (selectionRoll > cumulative)
                continue;

            selectedRule = activeSettings.rules[i];
            selectedRuleIndex = i;
            return selectedRule != null;
        }

        return false;
    }

    private bool IsValidForRule(PlanetSurfaceSample sample, VegetationRuleSet rule, bool countRejectReason)
    {
        if (!sample.IsLand)
        {
            if (countRejectReason)
                generationStats.RejectedOcean++;
            return false;
        }

        if (sample.Elevation < rule.minElevation || sample.Elevation > rule.maxElevation)
        {
            if (countRejectReason)
                generationStats.RejectedElevation++;
            return false;
        }

        if (sample.Slope01 > rule.maxSlope01 || sample.SlopeAngle > rule.maxSlopeAngle)
        {
            if (countRejectReason)
                generationStats.RejectedSlope++;
            return false;
        }

        if (!rule.AllowsBiome(sample.BiomeId))
        {
            if (countRejectReason)
                generationStats.RejectedBiome++;
            return false;
        }

        if (sample.Moisture01 < rule.minMoisture01 || sample.Moisture01 > rule.maxMoisture01)
        {
            if (countRejectReason)
                generationStats.RejectedMoisture++;
            return false;
        }

        if (sample.Temperature01 < rule.minTemperature01 || sample.Temperature01 > rule.maxTemperature01)
        {
            if (countRejectReason)
                generationStats.RejectedTemperature++;
            return false;
        }

        return true;
    }

    private void CountRuleRejectReason(VegetationSettings activeSettings, PlanetSurfaceSample sample)
    {
        if (activeSettings.rules == null || activeSettings.rules.Length == 0)
        {
            generationStats.RejectedNoRule++;
            return;
        }

        for (int i = 0; i < activeSettings.rules.Length; i++)
        {
            VegetationRuleSet rule = activeSettings.rules[i];
            if (rule == null)
                continue;

            IsValidForRule(sample, rule, true);
            return;
        }

        generationStats.RejectedNoRule++;
    }

    private float EvaluateDensityMultiplier(VegetationSettings activeSettings, Vector3 direction, int sampleSeed, int ruleIndex)
    {
        int forestSeed = VegetationHash.Combine(vegetationSeed, ruleIndex, 1223);
        int detailSeed = VegetationHash.Combine(sampleSeed, ruleIndex, 3251);
        float forestNoise = Noise01(direction, activeSettings.forestNoiseScale, forestSeed);
        float detailNoise = Noise01(direction, activeSettings.detailNoiseScale, detailSeed);
        float densityNoise = forestNoise * 0.75f + detailNoise * 0.25f;
        return Mathf.InverseLerp(activeSettings.densityThreshold, 1f, densityNoise);
    }

    private float Noise01(Vector3 direction, float scale, int seed)
    {
        float3 offset = new float3(seed * 0.01317f, seed * 0.03791f, seed * 0.09143f);
        float3 point = new float3(direction.x, direction.y, direction.z) * scale + offset;
        return math.saturate(noise.snoise(point) * 0.5f + 0.5f);
    }

    private bool HasEnoughSpacing(Vector3 position, float minSpacing)
    {
        if (minSpacing <= 0f)
            return true;

        float minSqr = minSpacing * minSpacing;
        for (int i = 0; i < allInstances.Count; i++)
        {
            if ((allInstances[i].Position - position).sqrMagnitude < minSqr)
                return false;
        }

        return true;
    }

    private Bounds CalculateChunkBounds(VegetationChunk chunk)
    {
        Bounds bounds = new Bounds(chunk.Instances[0].Position, Vector3.one * Mathf.Max(1f, chunk.Instances[0].Radius * 2f));
        for (int i = 1; i < chunk.Instances.Count; i++)
        {
            VegetationInstanceData instance = chunk.Instances[i];
            bounds.Encapsulate(new Bounds(instance.Position, Vector3.one * Mathf.Max(1f, instance.Radius * 2f)));
        }

        return bounds;
    }

    private void RenderVegetation()
    {
        Camera activeCamera = targetCamera != null ? targetCamera : Camera.main;
        Vector3 cameraPosition = activeCamera != null ? activeCamera.transform.position : transform.position;
        Plane[] frustumPlanes = activeCamera != null ? GeometryUtility.CalculateFrustumPlanes(activeCamera) : null;
        VegetationSettings activeSettings = GetActiveSettings();

        renderBatches.Clear();

        for (int chunkIndex = 0; chunkIndex < chunks.Count; chunkIndex++)
        {
            VegetationChunk chunk = chunks[chunkIndex];
            if (frustumPlanes != null && !GeometryUtility.TestPlanesAABB(frustumPlanes, chunk.Bounds))
                continue;

            for (int instanceIndex = 0; instanceIndex < chunk.Instances.Count; instanceIndex++)
                AddInstanceToRenderBatches(activeSettings, chunk.Instances[instanceIndex], cameraPosition);
        }

        foreach (KeyValuePair<VegetationBatchKey, List<Matrix4x4>> batch in renderBatches)
            DrawBatch(activeSettings, batch.Key, batch.Value);
    }

    private void AddInstanceToRenderBatches(VegetationSettings activeSettings, VegetationInstanceData instance, Vector3 cameraPosition)
    {
        TreeVariation variation = treeLibrary.GetVariation(instance.Style, instance.VariationIndex);
        if (variation == null || variation.LodMeshes == null || variation.LodMeshes.Length == 0 || variation.Material == null)
            return;

        float distance = Vector3.Distance(cameraPosition, instance.Position);
        int lodIndex = Mathf.Clamp(SelectLod(activeSettings, distance), 0, variation.LodMeshes.Length - 1);
        Mesh mesh = variation.LodMeshes[lodIndex];
        if (mesh == null)
            return;

        VegetationBatchKey key = new VegetationBatchKey(mesh, variation.Material, lodIndex);
        if (!renderBatches.TryGetValue(key, out List<Matrix4x4> matrices))
        {
            matrices = new List<Matrix4x4>();
            renderBatches.Add(key, matrices);
        }

        matrices.Add(Matrix4x4.TRS(instance.Position, instance.Rotation, instance.Scale));
    }

    private int SelectLod(VegetationSettings activeSettings, float distance)
    {
        if (distance < activeSettings.lod0Distance)
            return 0;

        if (distance < activeSettings.lod1Distance)
            return 1;

        if (distance < activeSettings.lod2Distance)
            return 2;

        return 3;
    }

    private void DrawBatch(VegetationSettings activeSettings, VegetationBatchKey key, List<Matrix4x4> matrices)
    {
        ShadowCastingMode shadowMode = activeSettings.castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;

        for (int start = 0; start < matrices.Count; start += MaxInstancedMatrices)
        {
            int count = Mathf.Min(MaxInstancedMatrices, matrices.Count - start);
            for (int i = 0; i < count; i++)
                drawMatrices[i] = matrices[start + i];

            Graphics.DrawMeshInstanced(
                key.Mesh,
                0,
                key.Material,
                drawMatrices,
                count,
                null,
                shadowMode,
                activeSettings.receiveShadows);
        }
    }

    private Material ResolveMaterial(VegetationSettings activeSettings)
    {
        if (activeSettings.treeMaterial != null)
            return ResolveInstancedMaterial(activeSettings.treeMaterial);

        if (fallbackMaterial != null)
            return fallbackMaterial;

        Shader shader = Shader.Find(VertexColorShaderName);
        if (shader == null)
            shader = Shader.Find("Universal Render Pipeline/Lit");

        if (shader == null)
            return null;

        fallbackMaterial = new Material(shader)
        {
            name = "Generated Vegetation Vertex Color Material",
            hideFlags = HideFlags.DontSave,
            enableInstancing = true
        };

        return fallbackMaterial;
    }

    private Material ResolveInstancedMaterial(Material sourceMaterial)
    {
        if (sourceMaterial.enableInstancing)
            return sourceMaterial;

        if (runtimeInstancedMaterial != null && instancingSourceMaterial == sourceMaterial)
            return runtimeInstancedMaterial;

        if (runtimeInstancedMaterial != null)
            DestroyGeneratedObject(runtimeInstancedMaterial);

        instancingSourceMaterial = sourceMaterial;
        runtimeInstancedMaterial = new Material(sourceMaterial)
        {
            name = $"{sourceMaterial.name} (Vegetation Instanced)",
            hideFlags = HideFlags.DontSave,
            enableInstancing = true
        };

        return runtimeInstancedMaterial;
    }

    private VegetationSettings GetActiveSettings()
    {
        if (settings != null)
            return settings;

        if (runtimeFallbackSettings != null)
            return runtimeFallbackSettings;

        runtimeFallbackSettings = ScriptableObject.CreateInstance<VegetationSettings>();
        runtimeFallbackSettings.hideFlags = HideFlags.HideAndDontSave;
        runtimeFallbackSettings.chunksPerFace = 6;
        runtimeFallbackSettings.samplesPerChunkAxis = 10;
        runtimeFallbackSettings.maxTreesPerChunk = 96;
        runtimeFallbackSettings.maxTreesTotal = 5000;
        runtimeFallbackSettings.densityThreshold = 0.08f;
        runtimeFallbackSettings.globalScaleMultiplier = 3f;
        runtimeFallbackSettings.rules = new[]
        {
            CreateRuntimeRule(TreeStyle.Pine, new[] { VegetationBiomeIds.WetPlains, VegetationBiomeIds.DryPlains, VegetationBiomeIds.Plateau, VegetationBiomeIds.Mountain }, 0.95f, 0.05f, 1f, 40f),
            CreateRuntimeRule(TreeStyle.Broadleaf, new[] { VegetationBiomeIds.WetPlains, VegetationBiomeIds.DryPlains }, 0.85f, 0.18f, 1f, 34f)
        };
        runtimeFallbackObjects.Add(runtimeFallbackSettings);
        return runtimeFallbackSettings;
    }

    private VegetationSettings GetGenerationSettings()
    {
        if (settings == null)
            return GetActiveSettings();

        if (HasUsableRules(settings))
            return settings;

        Debug.LogWarning(
            "Assigned VegetationSettings has a Rules list, but none of its entries are assigned. Using runtime fallback forest rules. "
            + "To customize vegetation, create VegetationRuleSet assets and assign them to VegetationSettings.rules.",
            this);

        return GetRuntimeFallbackSettings();
    }

    private bool HasUsableRules(VegetationSettings vegetationSettings)
    {
        if (vegetationSettings == null || vegetationSettings.rules == null || vegetationSettings.rules.Length == 0)
            return false;

        for (int i = 0; i < vegetationSettings.rules.Length; i++)
        {
            if (vegetationSettings.rules[i] != null)
                return true;
        }

        return false;
    }

    private VegetationSettings GetRuntimeFallbackSettings()
    {
        VegetationSettings assignedSettings = settings;
        settings = null;
        VegetationSettings fallbackSettings = GetActiveSettings();
        settings = assignedSettings;
        return fallbackSettings;
    }

    private VegetationRuleSet CreateRuntimeRule(
        TreeStyle style,
        int[] biomeIds,
        float density,
        float minMoisture,
        float maxMoisture,
        float maxSlopeAngle)
    {
        TreeSettings treeSettings = TreeSettings.CreateRuntimeDefault(style);
        VegetationRuleSet rule = ScriptableObject.CreateInstance<VegetationRuleSet>();
        rule.hideFlags = HideFlags.HideAndDontSave;
        rule.style = style;
        rule.treeSettings = treeSettings;
        rule.variationCount = 5;
        rule.allowedBiomeIds = biomeIds;
        rule.density = density;
        rule.minMoisture01 = minMoisture;
        rule.maxMoisture01 = maxMoisture;
        rule.maxSlopeAngle = maxSlopeAngle;
        rule.maxSlope01 = 0.55f;
        rule.minElevation = 0.5f;
        rule.maxElevation = 950f;
        rule.minSpacing = style == TreeStyle.Broadleaf ? 18f : 14f;

        runtimeFallbackObjects.Add(treeSettings);
        runtimeFallbackObjects.Add(rule);
        return rule;
    }

    private void LogGenerationDiagnostics()
    {
        Debug.Log(
            $"Generated {allInstances.Count} vegetation instances in {chunks.Count} chunks. "
            + $"Candidates: {generationStats.Candidates}, accepted: {generationStats.Accepted}, "
            + $"no rule: {generationStats.RejectedNoRule}, density: {generationStats.RejectedDensity}, spacing: {generationStats.RejectedSpacing}, "
            + $"ocean: {generationStats.RejectedOcean}, elevation: {generationStats.RejectedElevation}, slope: {generationStats.RejectedSlope}, "
            + $"biome: {generationStats.RejectedBiome}, moisture: {generationStats.RejectedMoisture}, temperature: {generationStats.RejectedTemperature}, "
            + $"no variation: {generationStats.RejectedNoVariation}.",
            this);

        if (allInstances.Count == 0)
        {
            Debug.LogWarning(
                "Vegetation generated zero instances. Check whether the component received the planet generation event, whether assigned VegetationSettings has rules, and which rejection counter dominates above.",
                this);
        }
    }

    private void DestroyRuntimeFallbackObjects()
    {
        for (int i = 0; i < runtimeFallbackObjects.Count; i++)
            DestroyGeneratedObject(runtimeFallbackObjects[i]);

        runtimeFallbackObjects.Clear();
        runtimeFallbackSettings = null;

        if (fallbackMaterial != null)
        {
            DestroyGeneratedObject(fallbackMaterial);
            fallbackMaterial = null;
        }

        if (runtimeInstancedMaterial != null)
        {
            DestroyGeneratedObject(runtimeInstancedMaterial);
            runtimeInstancedMaterial = null;
            instancingSourceMaterial = null;
        }
    }

    private void DestroyGeneratedObject(UnityEngine.Object target)
    {
        if (target == null)
            return;

        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawDebugGizmos)
            return;

        Gizmos.color = new Color(0.1f, 0.9f, 0.2f, 0.35f);
        for (int i = 0; i < chunks.Count; i++)
            Gizmos.DrawWireCube(chunks[i].Bounds.center, chunks[i].Bounds.size);

        Gizmos.color = new Color(0.2f, 1f, 0.2f, 0.8f);
        for (int i = 0; i < allInstances.Count; i++)
            Gizmos.DrawSphere(allInstances[i].Position, Mathf.Max(debugGizmoRadius, allInstances[i].Radius * 0.35f));
    }

    private readonly struct VegetationBatchKey : IEquatable<VegetationBatchKey>
    {
        public readonly Mesh Mesh;
        public readonly Material Material;
        public readonly int LodIndex;

        public VegetationBatchKey(Mesh mesh, Material material, int lodIndex)
        {
            Mesh = mesh;
            Material = material;
            LodIndex = lodIndex;
        }

        public bool Equals(VegetationBatchKey other)
        {
            return Mesh == other.Mesh && Material == other.Material && LodIndex == other.LodIndex;
        }

        public override bool Equals(object obj)
        {
            return obj is VegetationBatchKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Mesh != null ? Mesh.GetInstanceID() : 0;
                hash = (hash * 397) ^ (Material != null ? Material.GetInstanceID() : 0);
                hash = (hash * 397) ^ LodIndex;
                return hash;
            }
        }
    }
}
