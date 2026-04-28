using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class ShipController : MonoBehaviour
{
    [Header("Referências Orbitais")]
    [Tooltip("Necessário para calcular Radial e Normal")]
    public Transform centralBody; 

    [Header("Motor (Thrust)")]
    public float maxThrust = 50f;
    public float throttleSpeed = 50f; 
    private float currentThrottle = 0f; 

    [Header("Controles de Rotação (Direta)")]
    public float pitchSpeed = 90f; 
    public float yawSpeed = 90f;   
    public float rollSpeed = 120f; 

    [Header("Piloto Automático (SAS)")]
    public float autoRotateSpeed = 60f;

    private Rigidbody rb;

    // Modos expandidos como no KSP
    public enum SASMode 
    { 
        Manual, 
        Prograde, 
        Retrograde, 
        Normal, 
        AntiNormal, 
        Radial,       // Afastando do planeta
        AntiRadial    // Apontando para o planeta
    }
    private SASMode currentMode = SASMode.Manual;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        
        rb.linearDamping = 0f;
        rb.angularDamping = 0f;
        rb.maxLinearVelocity = 10000f; 

        rb.interpolation = RigidbodyInterpolation.Interpolate;
    }

    void Update()
    {
        HandleEngineInputs();
        HandleSASInputs();
    }

    void FixedUpdate()
    {
        ApplyThrust();
        ApplyRotation();
    }

    private void HandleEngineInputs()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb.zKey.wasPressedThisFrame) currentThrottle = 100f;
        if (kb.xKey.wasPressedThisFrame) currentThrottle = 0f;

        if (kb.leftShiftKey.isPressed) currentThrottle += throttleSpeed * Time.deltaTime;
        if (kb.leftCtrlKey.isPressed) currentThrottle -= throttleSpeed * Time.deltaTime;

        currentThrottle = Mathf.Clamp(currentThrottle, 0f, 100f);
    }

    private void HandleSASInputs()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb.pKey.wasPressedThisFrame) currentMode = SASMode.Prograde;
        if (kb.rKey.wasPressedThisFrame) currentMode = SASMode.Retrograde;
        if (kb.nKey.wasPressedThisFrame) currentMode = SASMode.Normal;
        if (kb.mKey.wasPressedThisFrame) currentMode = SASMode.AntiNormal;
        if (kb.oKey.wasPressedThisFrame) currentMode = SASMode.Radial;
        if (kb.iKey.wasPressedThisFrame) currentMode = SASMode.AntiRadial;
    }

    private void ApplyThrust()
    {
        float thrustOutput = (currentThrottle / 100f) * maxThrust;
        rb.AddRelativeForce(Vector3.forward * thrustOutput, ForceMode.Acceleration);
    }

    private void ApplyRotation()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        float pitchInput = (kb.sKey.isPressed ? 1f : 0f) - (kb.wKey.isPressed ? 1f : 0f);
        float yawInput = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
        float rollInput = (kb.qKey.isPressed ? 1f : 0f) - (kb.eKey.isPressed ? 1f : 0f);

        bool isManualInput = Mathf.Abs(pitchInput) > 0 || Mathf.Abs(yawInput) > 0 || Mathf.Abs(rollInput) > 0;

        if (isManualInput)
        {
            currentMode = SASMode.Manual; 

            Vector3 rotationDelta = new Vector3(pitchInput * pitchSpeed, yawInput * yawSpeed, rollInput * rollSpeed) * Time.fixedDeltaTime;
            
            Quaternion newRotation = rb.rotation * Quaternion.Euler(rotationDelta);
            rb.MoveRotation(newRotation);
            
            rb.angularVelocity = Vector3.zero; 
        }
        else if (currentMode != SASMode.Manual)
        {
            Vector3 targetDirection = Vector3.zero;
            Vector3 velocity = rb.linearVelocity;

            // 1. Eixos baseados apenas na velocidade
            if (currentMode == SASMode.Prograde) targetDirection = velocity;
            else if (currentMode == SASMode.Retrograde) targetDirection = -velocity;

            // 2. Eixos que dependem do planeta
            else if (centralBody != null)
            {
                // Vetor Radial: Aponta do centro do planeta em direção à nave
                Vector3 radialDirection = (transform.position - centralBody.position).normalized;
                
                // Vetor Normal: Perpendicular ao plano formado pela Velocidade e o Radial
                Vector3 normalDirection = Vector3.Cross(velocity, radialDirection).normalized;

                switch (currentMode)
                {
                    case SASMode.Radial:
                        targetDirection = radialDirection;
                        break;
                    case SASMode.AntiRadial:
                        targetDirection = -radialDirection;
                        break;
                    case SASMode.Normal:
                        targetDirection = normalDirection;
                        break;
                    case SASMode.AntiNormal:
                        targetDirection = -normalDirection;
                        break;
                }
            }
            else
            {
                Debug.LogWarning("SAS: Você tentou usar Normal/Radial, mas não arrastou o Planeta para a variável 'centralBody' no Inspector!");
                currentMode = SASMode.Manual;
            }

            // Aplica a rotação se tivermos um vetor válido e o objeto estiver se movendo
            if (targetDirection.sqrMagnitude > 0.001f && velocity.sqrMagnitude > 0.1f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(targetDirection);
                Quaternion smoothRotation = Quaternion.RotateTowards(rb.rotation, targetRotation, autoRotateSpeed * Time.fixedDeltaTime);
                rb.MoveRotation(smoothRotation);
                
                rb.angularVelocity = Vector3.zero;
            }
        }
        else
        {
            rb.angularVelocity = Vector3.zero;
        }
    }

    void OnGUI()
    {
        GUIStyle style = new GUIStyle();
        style.fontSize = 22;
        
        GUI.Box(new Rect(10, Screen.height - 130, 300, 120), "");
        
        style.normal.textColor = currentMode == SASMode.Manual ? Color.gray : Color.yellow;
        // Ajustei a string do enum para ficar com os nomes bonitos no HUD
        GUI.Label(new Rect(20, Screen.height - 120, 280, 30), $"SAS: {currentMode.ToString().ToUpper()}", style);
        
        style.normal.textColor = Color.cyan;
        GUI.Label(new Rect(20, Screen.height - 85, 280, 30), $"MOTOR: {currentThrottle:F0}%", style);
        
        float barWidth = (currentThrottle / 100f) * 260f;
        GUI.color = Color.green;
        GUI.DrawTexture(new Rect(20, Screen.height - 45, barWidth, 20), Texture2D.whiteTexture);
        GUI.color = Color.white; 
    }
}