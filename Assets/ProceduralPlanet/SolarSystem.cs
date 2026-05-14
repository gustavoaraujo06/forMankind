using UnityEngine;

[DefaultExecutionOrder(-200)]
public class SolarSystem : MonoBehaviour
{
    private static readonly int PlanetSunDirectionId = Shader.PropertyToID("_PlanetSunDirectionWS");
    private static readonly int PlanetSunColorId = Shader.PropertyToID("_PlanetSunColor");
    private static readonly int PlanetSunEnabledId = Shader.PropertyToID("_PlanetSunEnabled");
    private static readonly int PlanetSunWrapId = Shader.PropertyToID("_PlanetSunWrap");

    private const float DefaultExposure = 1f;
    private const float DefaultSunWrap = 0.35f;

    public PlanetSettings rootBody;
    public GameObject playerPrefab;
    public PlanetSettings playerSpawnBody;
    [Min(0f)] public float playerSpawnOffset = 30f;
    [Min(0f)] public float playerSpawnProbeHeight = 1000f;
    public LayerMask playerSpawnSurfaceMask = ~0;
    public bool generateOnStart = true;
    [Min(0f)] public float timeScale = 1f;
    public bool paused;

    public bool startPlayerInOrbit = false;

    [SerializeField, HideInInspector]
    private float simulationTime;

    [SerializeField, HideInInspector]
    private Transform generatedRoot;

    [SerializeField, HideInInspector]
    private GameObject spawnedPlayer;

    private SolarSystemBodyInstance rootInstance;
    private bool pendingPlayerSpawn;

    private void Start()
    {
        Universe.EnsureExists();
        UniversePresenter.EnsureExists();

        if (generateOnStart)
            Regenerate();
    }

    private void Update()
    {
        if (Application.isPlaying || rootInstance == null)
            return;

        rootInstance.Update(simulationTime, 0f);
        UpdateSunGlobals();
    }

    private void FixedUpdate()
    {
        if (!Application.isPlaying || rootInstance == null)
            return;

        if (!paused)
            simulationTime += Time.fixedDeltaTime * timeScale;

        rootInstance.Update(simulationTime, paused ? 0f : timeScale);
        UpdateSunGlobals();

        Physics.SyncTransforms();

        if (pendingPlayerSpawn)
        {
            pendingPlayerSpawn = false;
            SpawnPlayerAtSelectedBody();
        }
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

        Universe.EnsureExists();
        UniversePresenter.EnsureExists();

        rootInstance = new SolarSystemBodyInstance(this, rootBody, null, null, generatedRoot);
        rootInstance.Update(simulationTime, Application.isPlaying && !paused ? timeScale : 0f);
        UpdateSunGlobals();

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
        pendingPlayerSpawn = false;
        Shader.SetGlobalFloat(PlanetSunEnabledId, 0f);
        RenderSettings.sun = null;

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

        PlayerBody motor = spawnedPlayer.GetComponent<PlayerBody>();
        if (motor == null)
            motor = spawnedPlayer.AddComponent<PlayerBody>();

        // Build the spawn pose directly in the owner's rotating frame so the player co-rotates
        // with the planet for free. R_O bakes axial tilt, so the spin axis in the local frame
        // is Vector3.up — "east" is spinAxis × localUp.
        GravityBody owner = spawnBody.GravityBody;
        Universe universe = Universe.EnsureExists();
        Vector3d spawnUniversePosition = universe.UnprojectFromUnity(spawnPosition);
        Vector3d offsetWorld = spawnUniversePosition - owner.UniversePosition;
        Quaternion R_O = owner.SurfaceRotation;
        Vector3d localSpawnPos = Vector3d.RotateInverse(R_O, offsetWorld);

        Vector3 localUp = localSpawnPos.ToVector3().normalized;
        if (localUp.sqrMagnitude < 0.001f)
            localUp = Vector3.up;

        Vector3 localEast = Vector3.Cross(Vector3.up, localUp);
        if (localEast.sqrMagnitude < 1e-4f)
            localEast = Vector3.Cross(Vector3.right, localUp);
        localEast.Normalize();

        Quaternion localSpawnRot = Quaternion.LookRotation(localEast, localUp);

        motor.Initialize(owner, localSpawnPos, localSpawnRot);

        if (startPlayerInOrbit)
        {
            Vector3 orbitAxis = owner.SurfaceRotation * Vector3.up;
            motor.StartCircularOrbit(orbitAxis);
        }

        WirePlayerAtmosphereController(spawnedPlayer, spawnBody);

        float expectedMaxDistance = spawnBody.SurfaceRadius + playerSpawnOffset + playerSpawnProbeHeight + 10f;
        float spawnDistanceFromCenter = Vector3.Distance(spawnPosition, spawnBody.CenterTransform.position);
        if (spawnDistanceFromCenter > expectedMaxDistance)
        {
            Debug.LogWarning($"SolarSystem spawn distance looks unexpected for '{spawnBody.Settings.name}'. Center={spawnBody.CenterTransform.position}, Spawn={spawnPosition}, Distance={spawnDistanceFromCenter:F2}.", this);
        }
    }

    private static void WirePlayerAtmosphereController(GameObject player, SolarSystemBodyInstance spawnBody)
    {
        if (player == null || spawnBody == null) return;

        CelestialBody body = spawnBody.SurfaceTransform != null
            ? spawnBody.SurfaceTransform.GetComponent<CelestialBody>()
            : null;
        if (body == null || body.atmosphere == null) return;

        Camera playerCamera = player.GetComponentInChildren<Camera>(true);
        if (playerCamera == null) return;

        AtmosphereController controller = playerCamera.GetComponent<AtmosphereController>();
        if (controller == null)
            controller = playerCamera.gameObject.AddComponent<AtmosphereController>();

        controller.SetCurrentBody(body);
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

    private void UpdateSunGlobals()
    {
        if (rootInstance == null || !rootInstance.TryFindFirstStar(out SolarSystemBodyInstance star) || star.StarLight == null)
        {
            Shader.SetGlobalFloat(PlanetSunEnabledId, 0f);
            RenderSettings.sun = null;
            return;
        }

        Light sunLight = star.StarLight;
        Vector3 sunPosition = star.CenterTransform.position;
        Vector3 targetPosition = GetSunAimTarget(star);
        Vector3 sunToTarget = targetPosition - sunPosition;
        if (sunToTarget.sqrMagnitude < 1e-6f)
            sunToTarget = Vector3.down;
        sunToTarget.Normalize();

        // Light shines along transform.forward; URP returns Light.direction = -forward (toward the sun).
        sunLight.transform.rotation = Quaternion.LookRotation(sunToTarget, Vector3.up);
        Vector3 sunDirection = -sunToTarget;

        RenderSettings.sun = sunLight;

        // Base render-space color: linear chromaticity × Light.intensity (artist-tuned).
        // AtmosphereController overrides this with a lux-driven value for bodies with atmosphere.
        Color linearColor = sunLight.color.linear;
        float multiplier = Mathf.Max(0f, sunLight.intensity) * DefaultExposure;
        Vector3 sunColor = new Vector3(linearColor.r, linearColor.g, linearColor.b) * multiplier;

        Shader.SetGlobalVector(PlanetSunDirectionId, new Vector4(sunDirection.x, sunDirection.y, sunDirection.z, 0f));
        Shader.SetGlobalVector(PlanetSunColorId, new Vector4(sunColor.x, sunColor.y, sunColor.z, 1f));
        Shader.SetGlobalFloat(PlanetSunEnabledId, sunLight.enabled ? 1f : 0f);
        Shader.SetGlobalFloat(PlanetSunWrapId, DefaultSunWrap);
    }

    private Vector3 GetSunAimTarget(SolarSystemBodyInstance star)
    {
        // Aim the directional light at the player's home body so its terminator lands correctly.
        // For a directional light, parallel rays make this approximation exact across the whole body.
        if (playerSpawnBody != null && rootInstance.TryFindInstance(playerSpawnBody, out SolarSystemBodyInstance spawnInstance) && spawnInstance != star)
            return spawnInstance.CenterTransform.position;

        return star.CenterTransform.position + Vector3.down;
    }
}
