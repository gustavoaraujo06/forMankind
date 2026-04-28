using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class CelestialBody : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Atmosphere profile for this celestial body. Leave empty for airless bodies.")]
    public AtmosphereProfile atmosphere;

    [Header("Settings")]
    [Tooltip("Body radius in world units. Used for altitude calculations.")]
    public float radius = 2000f;

    [SerializeField, HideInInspector]
    private Rigidbody body;

    public Rigidbody Body
    {
        get
        {
            if (body == null)
                body = GetComponent<Rigidbody>();

            return body;
        }
    }

    void Awake()
    {
        RefreshBodyReference();
    }

    public void RefreshBodyReference()
    {
        body = GetComponent<Rigidbody>();
    }
}
