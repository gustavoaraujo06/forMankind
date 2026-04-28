using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class PerfectOrbitStarter : MonoBehaviour
{
    [Header("Referências")]
    public Rigidbody planetRigidbody;
    
    [Header("Configurações")]
    public float G = 39.24f;
    [Tooltip("Eixo ao redor do qual a nave vai orbitar. Up = órbita no equador.")]
    public Vector3 orbitAxis = Vector3.up;

    void Start()
    {
        Rigidbody rb = GetComponent<Rigidbody>();

        // 1. Descobre a distância real (r) do centro do planeta até a nave
        Vector3 offset = transform.position - planetRigidbody.position;
        float r = offset.magnitude;

        // 2. Aplica a fórmula da velocidade orbital circular
        float requiredSpeed = Mathf.Sqrt((G * planetRigidbody.mass) / r);

        // 3. Descobre a direção tangencial (perpendicular à gravidade)
        // Usamos o Produto Vetorial (Cross) entre a direção da gravidade e o eixo escolhido
        Vector3 gravityDirection = offset.normalized;
        Vector3 tangentDirection = Vector3.Cross(orbitAxis, gravityDirection).normalized;

        // 4. Injeta a velocidade instantaneamente
        rb.linearVelocity = tangentDirection * requiredSpeed;

        // 5. Opcional: Alinha o "bico" da nave para a direção da órbita
        transform.rotation = Quaternion.LookRotation(tangentDirection, gravityDirection);

        Debug.Log($"<color=cyan>Injeção Orbital Concluída!</color> Raio: {r:F1}m | Velocidade Injetada: {requiredSpeed:F2} m/s");
    }
}