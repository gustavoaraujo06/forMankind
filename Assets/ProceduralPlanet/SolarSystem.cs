using UnityEngine;

public class SolarSystem : MonoBehaviour
{
    private static readonly int GeneratedSunPositionId = Shader.PropertyToID("_GeneratedSunPositionWS");
    private static readonly int GeneratedSunColorId = Shader.PropertyToID("_GeneratedSunColor");
    private static readonly int GeneratedSunIntensityId = Shader.PropertyToID("_GeneratedSunIntensity");
    private static readonly int GeneratedSunEnabledId = Shader.PropertyToID("_GeneratedSunEnabled");

    public PlanetSettings rootBody;
    public GameObject playerPrefab;
    public PlanetSettings playerSpawnBody;
    [Min(0f)] public float playerSpawnOffset = 30f;
    [Min(0f)] public float playerSpawnProbeHeight = 1000f;
    public LayerMask playerSpawnSurfaceMask = ~0;
    public bool generateOnStart = true;
    [Min(0f)] public float timeScale = 1f;
    public bool paused;

    [SerializeField, HideInInspector]
    private float simulationTime;

    [SerializeField, HideInInspector]
    private Transform generatedRoot;

    [SerializeField, HideInInspector]
    private GameObject spawnedPlayer;

    private SolarSystemBodyInstance rootInstance;
    private SolarSystemBodyInstance trackedSpawnBody;
    private Rigidbody spawnedPlayerRigidbody;
    private bool pendingPlayerSpawn;
    private Vector3 lastTrackedBodyPosition;
    private bool skipTrackedBodyDeltaThisTick;

    private void Start()
    {
        if (generateOnStart)
            Regenerate();
    }

    private void Update()
    {
        if (Application.isPlaying || rootInstance == null)
            return;

        rootInstance.Update(simulationTime);
        UpdateGeneratedSunShaderGlobals();
    }

    private void FixedUpdate()
    {
        if (!Application.isPlaying || rootInstance == null)
            return;

        if (!paused)
            simulationTime += Time.fixedDeltaTime * timeScale;

        rootInstance.Update(simulationTime);
        UpdateGeneratedSunShaderGlobals();

        Physics.SyncTransforms();

        if (pendingPlayerSpawn)
        {
            pendingPlayerSpawn = false;
            SpawnPlayerAtSelectedBody();
            return;
        }

        if (trackedSpawnBody == null)
            return;

        if (skipTrackedBodyDeltaThisTick)
        {
            skipTrackedBodyDeltaThisTick = false;
            return;
        }

        Vector3 currentBodyPosition = trackedSpawnBody.CenterTransform.position;
        Vector3 orbitalTranslationDelta = currentBodyPosition - lastTrackedBodyPosition;
        lastTrackedBodyPosition = currentBodyPosition;

        if (orbitalTranslationDelta.sqrMagnitude <= 0f)
            return;

        if (spawnedPlayerRigidbody != null)
            spawnedPlayerRigidbody.MovePosition(spawnedPlayerRigidbody.position + orbitalTranslationDelta);
        else if (spawnedPlayer != null)
            spawnedPlayer.transform.position += orbitalTranslationDelta;

    }

    [ContextMenu("Generate Solar System")]
    public void Generate()
    {
        if (rootBody == null)
        {
            Debug.LogWarning("SolarSystem needs a root body asset.", this);
            return;
        }

        if (generatedRoot == null)
        {
            GameObject root = new GameObject("Generated Solar System");
            generatedRoot = root.transform;
            generatedRoot.SetParent(transform, false);
        }

        rootInstance = new SolarSystemBodyInstance(this, rootBody, null, generatedRoot);
        rootInstance.Update(simulationTime);
        UpdateGeneratedSunShaderGlobals();

        if (Application.isPlaying)
        {
            pendingPlayerSpawn = true;
        }
        else
        {
            Physics.SyncTransforms();
            SpawnPlayerAtSelectedBody();
        }
    }

    [ContextMenu("Clear Solar System")]
    public void Clear()
    {
        rootInstance = null;
        trackedSpawnBody = null;
        pendingPlayerSpawn = false;
        skipTrackedBodyDeltaThisTick = false;
        spawnedPlayerRigidbody = null;
        Shader.SetGlobalFloat(GeneratedSunEnabledId, 0f);

        if (spawnedPlayer != null)
        {
            if (Application.isPlaying)
                Destroy(spawnedPlayer);
            else
                DestroyImmediate(spawnedPlayer);

            spawnedPlayer = null;
        }

        if (generatedRoot == null)
        {
            Transform existingRoot = transform.Find("Generated Solar System");
            if (existingRoot != null)
                generatedRoot = existingRoot;
        }

        if (generatedRoot == null)
            return;

        if (Application.isPlaying)
            Destroy(generatedRoot.gameObject);
        else
            DestroyImmediate(generatedRoot.gameObject);

        generatedRoot = null;
    }

    [ContextMenu("Regenerate Solar System")]
    public void Regenerate()
    {
        Clear();
        Generate();
    }

    private void OnDrawGizmos()
    {
        if (rootBody == null)
            return;

        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);

        if (rootInstance != null)
        {
            rootInstance.DrawOrbitGizmos();
            return;
        }

        DrawAuthoringGizmos(rootBody, transform.position);
    }

    private void DrawAuthoringGizmos(PlanetSettings parentBody, Vector3 center)
    {
        if (parentBody == null || parentBody.childBodies == null)
            return;

        ChildBodyDefinition[] children = parentBody.childBodies;
        for (int i = 0; i < children.Length; i++)
        {
            ChildBodyDefinition child = children[i];
            if (child == null || child.body == null)
                continue;

            DrawAuthoringOrbit(center, child.orbit);
            Vector3 childCenter = center + child.orbit.EvaluatePosition(0f);
            DrawAuthoringGizmos(child.body, childCenter);
        }
    }

    private void DrawAuthoringOrbit(Vector3 center, OrbitalElements orbit)
    {
        orbit.Validate();
        const int segments = 96;
        Vector3 previous = center + orbit.EvaluatePosition(0f);

        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments;
            float sampleTime = orbit.orbitalPeriodSeconds * t;
            Vector3 next = center + orbit.EvaluatePosition(sampleTime);
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }

    private void SpawnPlayerAtSelectedBody()
    {
        if (playerPrefab == null || rootInstance == null)
            return;

        if (playerSpawnBody == null)
        {
            Debug.LogWarning("SolarSystem player prefab is set but no player spawn body is selected.", this);
            return;
        }

        if (!rootInstance.TryFindInstance(playerSpawnBody, out SolarSystemBodyInstance spawnBody))
        {
            Debug.LogWarning("SolarSystem could not find the selected player spawn body in generated instances.", this);
            return;
        }

        Vector3 spawnPosition = CalculateSpawnPosition(spawnBody);

        spawnedPlayer = Instantiate(playerPrefab);
        spawnedPlayer.name = playerPrefab.name;
        spawnedPlayer.transform.position = spawnPosition;
        spawnedPlayer.transform.localRotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);

        PlanetWalker walker = spawnedPlayer.GetComponent<PlanetWalker>();
        if (walker != null)
            walker.planet = spawnBody.CenterTransform;

        Gravity gravity = spawnedPlayer.GetComponent<Gravity>();
        if (gravity != null && spawnBody.RockyBodyRigidbody != null)
            gravity.SetBody(spawnBody.RockyBodyRigidbody);

        spawnedPlayerRigidbody = spawnedPlayer.GetComponent<Rigidbody>();
        if (spawnedPlayerRigidbody != null)
        {
            spawnedPlayerRigidbody.useGravity = false;
            spawnedPlayerRigidbody.linearVelocity = Vector3.zero;
            spawnedPlayerRigidbody.angularVelocity = Vector3.zero;
            spawnedPlayerRigidbody.freezeRotation = true;
            spawnedPlayerRigidbody.interpolation = RigidbodyInterpolation.Interpolate;
        }

        trackedSpawnBody = spawnBody;
        lastTrackedBodyPosition = spawnBody.CenterTransform.position;
        skipTrackedBodyDeltaThisTick = true;

        float expectedMaxDistance = spawnBody.SurfaceRadius + playerSpawnOffset + playerSpawnProbeHeight + 10f;
        float spawnDistanceFromCenter = Vector3.Distance(spawnPosition, spawnBody.CenterTransform.position);
        if (spawnDistanceFromCenter > expectedMaxDistance)
        {
            Debug.LogWarning($"SolarSystem spawn distance looks unexpected for '{spawnBody.Settings.name}'. Center={spawnBody.CenterTransform.position}, Spawn={spawnPosition}, Distance={spawnDistanceFromCenter:F2}.", this);
        }
    }

    private Vector3 CalculateSpawnPosition(SolarSystemBodyInstance spawnBody)
    {
        Physics.SyncTransforms();

        Vector3 bodyCenter = spawnBody.CenterTransform.position;
        Vector3 localUp = spawnBody.CenterTransform.up;
        float fallbackRadius = spawnBody.SurfaceRadius;

        float raycastStartDistance = Mathf.Max(fallbackRadius + playerSpawnOffset + 1f, fallbackRadius + playerSpawnProbeHeight);
        Vector3 rayStart = bodyCenter + localUp * raycastStartDistance;
        Vector3 rayDirection = -localUp;
        float rayLength = raycastStartDistance + playerSpawnProbeHeight;

        RaycastHit[] hits = Physics.RaycastAll(rayStart, rayDirection, rayLength, playerSpawnSurfaceMask, QueryTriggerInteraction.Ignore);
        if (hits != null && hits.Length > 0)
        {
            float closestDistance = float.MaxValue;
            Vector3 closestPoint = Vector3.zero;
            bool foundValidHit = false;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (!spawnBody.OwnsSurfaceCollider(hit.collider))
                    continue;

                if (hit.distance >= closestDistance)
                    continue;

                closestDistance = hit.distance;
                closestPoint = hit.point;
                foundValidHit = true;
            }

            if (foundValidHit)
                return closestPoint + localUp * playerSpawnOffset;
        }

        return bodyCenter + localUp * (fallbackRadius + playerSpawnOffset);
    }

    private void UpdateGeneratedSunShaderGlobals()
    {
        if (rootInstance == null || !rootInstance.TryFindFirstStar(out SolarSystemBodyInstance star) || star.StarLight == null)
        {
            Shader.SetGlobalFloat(GeneratedSunEnabledId, 0f);
            return;
        }

        Light sunLight = star.StarLight;
        Vector3 sunPosition = star.CenterTransform.position;
        Color sunColor = sunLight.color.linear;

        Shader.SetGlobalVector(GeneratedSunPositionId, new Vector4(sunPosition.x, sunPosition.y, sunPosition.z, 1f));
        Shader.SetGlobalVector(GeneratedSunColorId, new Vector4(sunColor.r, sunColor.g, sunColor.b, 1f));
        Shader.SetGlobalFloat(GeneratedSunIntensityId, Mathf.Max(0f, sunLight.intensity));
        Shader.SetGlobalFloat(GeneratedSunEnabledId, sunLight.enabled ? 1f : 0f);
    }
}
