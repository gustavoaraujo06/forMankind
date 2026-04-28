using UnityEngine;
using UnityEngine.InputSystem;

public class OrbitalCamera : MonoBehaviour
{
    [Header("Alvo")]
    public Transform target; // Arraste a sua nave para cá no Inspector

    [Header("Configurações de Zoom")]
    public float distance = 15f;
    public float minDistance = 5f;
    public float maxDistance = 100f;
    public float zoomSpeed = 2f;

    [Header("Configurações de Rotação")]
    public float orbitSpeed = 0.3f;
    
    // Guarda o ângulo atual da câmera
    private float currentX = 0f;
    private float currentY = 0f;

    void Start()
    {
        // Se a câmera já estiver com um ângulo no Inspector, tenta capturar para não dar um "pulo" no começo
        Vector3 angles = transform.eulerAngles;
        currentX = angles.y;
        currentY = angles.x;
    }

    // Usamos LateUpdate para a Câmera para garantir que a física da nave já calculou a nova posição dela neste frame
    void LateUpdate()
    {
        if (target == null) return;

        var mouse = Mouse.current;
        if (mouse != null)
        {
            // --- ZOOM (Scroll do Mouse) ---
            // A leitura do scroll na Unity nova pode retornar números grandes, ajustamos com um multiplicador
            float scroll = mouse.scroll.y.ReadValue();
            distance -= scroll * zoomSpeed * 0.01f;
            distance = Mathf.Clamp(distance, minDistance, maxDistance);

            // --- ROTAÇÃO (Segurar Botão Direito do Mouse) ---
            if (mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                currentX += delta.x * orbitSpeed;
                currentY -= delta.y * orbitSpeed;
                
                // Trava o Y para a câmera não dar "cambalhotas" sobre o próprio eixo
                currentY = Mathf.Clamp(currentY, -89f, 89f);
            }
        }

        // Calcula a nova rotação e posição
        Quaternion rotation = Quaternion.Euler(currentY, currentX, 0);
        
        // Multiplica a rotação por um vetor para trás (Vector3.back) para empurrar a câmera para trás do alvo
        Vector3 position = target.position + (rotation * new Vector3(0.0f, 0.0f, -distance));

        // Aplica na Transform da Câmera
        transform.rotation = rotation;
        transform.position = position;
    }
}