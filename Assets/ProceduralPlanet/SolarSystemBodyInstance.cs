using System;
using UnityEngine;
using UnityEngine.Rendering;

public class SolarSystemBodyInstance
{
    private const string UrpLitShaderName = "Universal Render Pipeline/Lit";
    private const string UrpUnlitShaderName = "Universal Render Pipeline/Unlit";

    private readonly PlanetSettings settings;
    private readonly OrbitalElements? orbit;
    private readonly SolarSystemBodyInstance parent;
    private readonly Transform translationNode;
    private readonly Transform visualRoot;
    private readonly GravityBody gravityBody;
    private readonly Light starLight;
    private readonly ProceduralPlanet proceduralPlanet;
    private readonly SolarSystemBodyInstance[] children;
    private readonly Vector3d rootUniversePosition;

    private Vector3d universePosition;
    private Vector3d universeVelocity;

    public PlanetSettings Settings => settings;
    public Transform TranslationNode => translationNode;
    public Transform CenterTransform => translationNode;
    public Transform SurfaceTransform => visualRoot;
    public GravityBody GravityBody => gravityBody;
    public Vector3d UniversePosition => universePosition;
    public Vector3d UniverseVelocity => universeVelocity;
    public float SurfaceRadius => GetSurfaceRadius();
    public float BodyMass => settings.bodyMass;
    public Rigidbody RockyBodyRigidbody => proceduralPlanet != null ? proceduralPlanet.GetComponent<Rigidbody>() : null;
    public bool IsStar => settings != null && settings.bodyKind == PlanetSettings.BodyKind.Star;
    public Light StarLight => starLight;

    public bool OwnsSurfaceCollider(Collider collider)
    {
        if (collider == null || visualRoot == null)
            return false;

        return collider.transform.IsChildOf(visualRoot);
    }

    public SolarSystemBodyInstance(SolarSystem system, PlanetSettings settings, OrbitalElements? orbit, SolarSystemBodyInstance parent, Transform generatedRoot)
    {
        this.settings = settings;
        this.orbit = orbit;
        this.parent = parent;
        rootUniversePosition = parent == null ? Universe.EnsureExists().UnprojectFromUnity(system.transform.position) : Vector3d.zero;

        GameObject bodyNodeObject = new GameObject(settings.name + " Body");
        translationNode = bodyNodeObject.transform;
        translationNode.SetParent(generatedRoot, false);

        gravityBody = bodyNodeObject.AddComponent<GravityBody>();

        GameObject visualRootObject = new GameObject("Visual Root");
        visualRoot = visualRootObject.transform;
        visualRoot.SetParent(translationNode, false);

        gravityBody.Configure(settings, visualRoot, GetSurfaceRadius(), settings.bodyMass);

        if (settings.bodyKind == PlanetSettings.BodyKind.RockyPlanet)
        {
            proceduralPlanet = visualRoot.gameObject.AddComponent<ProceduralPlanet>();
            proceduralPlanet.settings = settings;
            proceduralPlanet.autoGenerateOnStart = false;
            proceduralPlanet.configureGravityBody = false;

            AttachVegetation(visualRoot.gameObject, proceduralPlanet, settings);

            proceduralPlanet.Generate();
        }
        else
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Visual Sphere";
            sphere.transform.SetParent(visualRoot, false);
            float diameter = settings.displayRadius * 2f;
            sphere.transform.localScale = new Vector3(diameter, diameter, diameter);

            MeshRenderer renderer = sphere.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = settings.bodyKind == PlanetSettings.BodyKind.Star ? ShadowCastingMode.Off : ShadowCastingMode.On;
            renderer.sharedMaterial = CreateBodyMaterial(settings);

            if (settings.bodyKind == PlanetSettings.BodyKind.Star)
            {
                // Directional light parented to the star's translationNode so it follows the star
                // through universe shifts. GravityBody forces translationNode rotation to identity
                // each frame, so we drive this child's world rotation from SolarSystem instead.
                GameObject lightObject = new GameObject("Sun Directional Light");
                lightObject.transform.SetParent(translationNode, false);
                starLight = lightObject.AddComponent<Light>();
                starLight.type = LightType.Directional;
                starLight.color = settings.lightColor;
                starLight.intensity = settings.lightIntensity;
                starLight.shadows = LightShadows.Soft;
            }
        }

        ChildBodyDefinition[] childDefinitions = settings.childBodies;
        if (childDefinitions == null || childDefinitions.Length == 0)
        {
            children = Array.Empty<SolarSystemBodyInstance>();
            return;
        }

        int count = 0;
        for (int i = 0; i < childDefinitions.Length; i++)
        {
            if (childDefinitions[i] != null && childDefinitions[i].body != null)
                count++;
        }

        children = new SolarSystemBodyInstance[count];
        int index = 0;
        for (int i = 0; i < childDefinitions.Length; i++)
        {
            ChildBodyDefinition child = childDefinitions[i];
            if (child == null || child.body == null)
                continue;

            children[index++] = new SolarSystemBodyInstance(system, child.body, child.orbit, this, generatedRoot);
        }
    }

    public void Update(float simulationTime, float velocityScale)
    {
        double time = simulationTime;
        Vector3d relativePosition = Vector3d.zero;
        Vector3d relativeVelocity = Vector3d.zero;

        if (orbit.HasValue)
        {
            OrbitalElements orbitalElements = orbit.Value;
            relativePosition = orbitalElements.EvaluatePositionD(time);
            relativeVelocity = orbitalElements.EvaluateVelocityD(time) * velocityScale;
        }

        if (parent != null)
        {
            universePosition = parent.universePosition + relativePosition;
            universeVelocity = parent.universeVelocity + relativeVelocity;
        }
        else
        {
            universePosition = rootUniversePosition + relativePosition;
            universeVelocity = relativeVelocity;
        }

        float spinAngle = 0f;
        float angularSpeed = 0f;
        if (settings.dayDurationSeconds > 0f)
        {
            spinAngle = (simulationTime / settings.dayDurationSeconds) * 360f;
            angularSpeed = ((Mathf.PI * 2f) / settings.dayDurationSeconds) * velocityScale;
        }

        Quaternion surfaceRotation = Quaternion.Euler(settings.axialTiltDegrees, spinAngle, 0f);
        Vector3 spinAxis = (Quaternion.Euler(settings.axialTiltDegrees, 0f, 0f) * Vector3.up).normalized;
        Vector3d angularVelocity = Vector3d.FromVector3(spinAxis) * angularSpeed;

        gravityBody.SetState(universePosition, universeVelocity, surfaceRotation, angularVelocity);

        for (int i = 0; i < children.Length; i++)
            children[i].Update(simulationTime, velocityScale);
    }

    public void DrawOrbitGizmos()
    {
        for (int i = 0; i < children.Length; i++)
        {
            SolarSystemBodyInstance child = children[i];
            child.DrawSingleOrbitGizmo(translationNode.position);
            child.DrawOrbitGizmos();
        }
    }

    public bool TryFindInstance(PlanetSettings target, out SolarSystemBodyInstance instance)
    {
        if (target == null)
        {
            instance = null;
            return false;
        }

        if (settings == target)
        {
            instance = this;
            return true;
        }

        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].TryFindInstance(target, out instance))
                return true;
        }

        instance = null;
        return false;
    }

    public bool TryFindFirstStar(out SolarSystemBodyInstance instance)
    {
        if (IsStar)
        {
            instance = this;
            return true;
        }

        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].TryFindFirstStar(out instance))
                return true;
        }

        instance = null;
        return false;
    }

    private void DrawSingleOrbitGizmo(Vector3 center)
    {
        if (!orbit.HasValue)
            return;

        OrbitalElements orbitalElements = orbit.Value;
        orbitalElements.Validate();

        const int segments = 96;
        Vector3 previous = center + EvaluateOrbitPoint(orbitalElements, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector3 next = center + EvaluateOrbitPoint(orbitalElements, t);
            Gizmos.DrawLine(previous, next);
            previous = next;
        }
    }

    private static Vector3 EvaluateOrbitPoint(OrbitalElements orbit, float normalizedPosition)
    {
        float time = normalizedPosition * orbit.orbitalPeriodSeconds;
        return orbit.EvaluatePosition(time);
    }

    private static Material CreateBodyMaterial(PlanetSettings bodySettings)
    {
        if (bodySettings.bodyMaterial != null)
            return bodySettings.bodyMaterial;

        Shader shader = Shader.Find(UrpLitShaderName);
        if (shader == null)
            shader = Shader.Find(UrpUnlitShaderName);
        if (shader == null)
            return null;

        Material material = new Material(shader)
        {
            color = bodySettings.bodyColor,
            name = bodySettings.name + " Runtime Body Material"
        };

        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", bodySettings.bodyColor);

        if (bodySettings.bodyKind == PlanetSettings.BodyKind.Star)
        {
            material.EnableKeyword("_EMISSION");
            Color emission = bodySettings.emissiveColor * bodySettings.emissiveIntensity;
            if (material.HasProperty("_EmissionColor"))
                material.SetColor("_EmissionColor", emission);
        }

        return material;
    }

    private static void AttachVegetation(GameObject host, ProceduralPlanet planet, PlanetSettings settings)
    {
        if (settings.generateGrass && settings.grassProfile != null)
        {
            PlanetGrassSystem grass = host.AddComponent<PlanetGrassSystem>();
            grass.planet = planet;
            grass.ApplyProfile(settings.grassProfile);
        }

        if (settings.generateTrees && settings.treeProfile != null)
        {
            PlanetTreeSystem trees = host.AddComponent<PlanetTreeSystem>();
            trees.planet = planet;
            trees.ApplyProfile(settings.treeProfile);
        }
    }

    private float GetSurfaceRadius()
    {
        if (settings.bodyKind == PlanetSettings.BodyKind.RockyPlanet)
            return settings.radius;

        return settings.displayRadius;
    }
}
