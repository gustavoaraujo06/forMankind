using UnityEngine;

public class CelestialBody : MonoBehaviour
{
    [Header("Referências")]
    [Tooltip("Perfil de atmosfera deste corpo celeste. Deixe vazio para corpo sem atmosfera (lua, asteroide, etc.).")]
    public AtmosphereProfile atmosphere;

    [Header("Configurações")]
    [Tooltip("Raio do corpo celeste (metros). Usado para cálculo de altitude.")]
    public float radius = 2000f;

    public Rigidbody Body { get; private set; }

    void Awake()
    {
        Body = GetComponent<Rigidbody>();
    }
}
