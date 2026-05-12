using UnityEngine;
using UnityEngine.Rendering;

public class SolarSystemBodyInstance
{
    private const string UrpLitShaderName = "Universal Render Pipeline/Lit";
    private const string UrpUnlitShaderName = "Universal Render Pipeline/Unlit";

    private readonly SolarSystem system;
    private readonly PlanetSettings settings;
    private readonly OrbitalElements? orbit;
    private readonly Transform translationNode;
    private readonly Transform visualRoot;
    private readonly Light starLight;
    private readonly ProceduralPlanet proceduralPlanet;
    private readonly SolarSystemBodyInstance[] children;

    public PlanetSettings Settings => settings;
    public Transform TranslationNode => translationNode;
    public Transform CenterTransform => translationNode;
    public Transform SurfaceTransform => visualRoot;
    public float SurfaceRadius => GetSurfaceRadius();
    public Rigidbody RockyBodyRigidbody => proceduralPlanet != null ? proceduralPlanet.GetComponent<Rigidbody>() : null;
    public bool IsStar => settings != null && settings.bodyKind == PlanetSettings.BodyKind.Star;
    public Light StarLight => starLight;

    public bool OwnsSurfaceCollider(Collider collider)
    {
        if (collider == null || visualRoot == null)
            return false;

        return collider.transform.IsChildOf(visualRoot);
    }

    public SolarSystemBodyInstance(SolarSystem system, PlanetSettings settings, OrbitalElements? orbit, Transform parent)
    {
        this.system = system;
        this.settings = settings;
        this.orbit = orbit;

        GameObject bodyNodeObject = new GameObject(settings.name + " Body");
        translationNode = bodyNodeObject.transform;
        translationNode.SetParent(parent, false);

        GameObject visualRootObject = new GameObject("Visual Root");
        visualRoot = visualRootObject.transform;
        visualRoot.SetParent(translationNode, false);

        if (settings.bodyKind == PlanetSettings.BodyKind.RockyPlanet)
        {
            proceduralPlanet = visualRoot.gameObject.AddComponent<ProceduralPlanet>();
            proceduralPlanet.settings = settings;
            proceduralPlanet.autoGenerateOnStart = false;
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

            Material material = CreateBodyMaterial(settings);
            renderer.sharedMaterial = material;

            if (settings.bodyKind == PlanetSettings.BodyKind.Star)
            {
                starLight = translationNode.gameObject.AddComponent<Light>();
                starLight.type = LightType.Point;
                starLight.color = settings.lightColor;
                starLight.intensity = settings.lightIntensity;
                starLight.range = settings.lightRange;
            }
        }

        ChildBodyDefinition[] childDefinitions = settings.childBodies;
        if (childDefinitions == null || childDefinitions.Length == 0)
        {
            children = new SolarSystemBodyInstance[0];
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

            children[index++] = new SolarSystemBodyInstance(system, child.body, child.orbit, translationNode);
        }
    }

    public void Update(float simulationTime)
    {
        if (orbit.HasValue)
        {
            OrbitalElements orbitalElements = orbit.Value;
            translationNode.localPosition = orbitalElements.EvaluatePosition(simulationTime);
        }

        float spinAngle = 0f;
        if (settings.dayDurationSeconds > 0f)
            spinAngle = (simulationTime / settings.dayDurationSeconds) * 360f;

        visualRoot.localRotation = Quaternion.Euler(settings.axialTiltDegrees, spinAngle, 0f);

        for (int i = 0; i < children.Length; i++)
            children[i].Update(simulationTime);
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

    private float GetSurfaceRadius()
    {
        if (settings.bodyKind == PlanetSettings.BodyKind.RockyPlanet)
            return settings.radius;

        return settings.displayRadius;
    }
}
