using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

public class Trajectory : MonoBehaviour
{
    [Header("Referências")]
    public Rigidbody shipRigidbody;
    public Rigidbody planetRigidbody;

    [Header("Configurações da Física")]
    public float G = 39.24f;
    [Tooltip("Raio do planeta. Ignorado se o planeta possuir um componente CelestialBody.")]
    public float planetRadius = 2000f;

    [Header("Configurações da Linha (Editor)")]
    [Tooltip("Passos mínimos de cálculo (usado para trajetórias de escape)")]
    public int steps = 1000; 
    [Tooltip("Salto de tempo por passo")]
    public float timeStep = 0.05f; 
    [Tooltip("Espessura da linha em pixels na tela")]
    public float lineWidth = 3f; 

    // --- Dados de Telemetria Orbital ---
    CelestialBody _celestialBody;
    float EffectivePlanetRadius => _celestialBody != null ? _celestialBody.radius : planetRadius;

    void Start()
    {
        if (planetRigidbody != null)
            _celestialBody = planetRigidbody.GetComponent<CelestialBody>();
    }

    private float periapsisAltitude;
    private float apoapsisAltitude;
    private float orbitalPeriod; // <-- Novo: Guarda o tempo de uma volta completa
    private bool isEscaping; 

    void FixedUpdate()
    {
        CalculateOrbitalElements(); 
    }

    void CalculateOrbitalElements()
    {
        if (shipRigidbody == null || planetRigidbody == null) return;

        float mu = G * planetRigidbody.mass;
        
        Vector3 rVec = shipRigidbody.position - planetRigidbody.position;
        Vector3 vVec = shipRigidbody.linearVelocity;

        float r = rVec.magnitude; 
        float v = vVec.magnitude; 

        if (r == 0) return; 

        float E = (v * v / 2f) - (mu / r);
        Vector3 hVec = Vector3.Cross(rVec, vVec);
        Vector3 eVec = (Vector3.Cross(vVec, hVec) / mu) - (rVec / r);
        float e = eVec.magnitude;
        float a = -mu / (2f * E);

        isEscaping = E >= 0;

        if (isEscaping)
        {
            float r_p = a * (1f - e);
            periapsisAltitude = r_p - EffectivePlanetRadius;
            apoapsisAltitude = float.PositiveInfinity;
            orbitalPeriod = 0f;
        }
        else
        {
            float r_p = a * (1f - e); 
            float r_a = a * (1f + e); 
            
            periapsisAltitude = r_p - EffectivePlanetRadius;
            apoapsisAltitude = r_a - EffectivePlanetRadius;
            
            // 3ª Lei de Kepler: Calcula o período orbital (Tempo de uma volta)
            orbitalPeriod = 2f * Mathf.PI * Mathf.Sqrt(Mathf.Pow(a, 3) / mu);
        }
    }

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        if (!Application.isPlaying || shipRigidbody == null || planetRigidbody == null) return;

        Vector3 simulatedPosition = shipRigidbody.position;
        Vector3 simulatedVelocity = shipRigidbody.linearVelocity;

        // --- Ajuste Inteligente de Simulação ---
        int currentSteps = steps;
        float currentDt = timeStep;

        if (!isEscaping && orbitalPeriod > 0)
        {
            // Calcula quantos passos precisamos para fechar EXATAMENTE uma órbita
            currentSteps = Mathf.CeilToInt(orbitalPeriod / timeStep);
            
            // Trava de Segurança: Se a órbita for gigante, limitamos a 4000 cálculos
            // e aumentamos o tempo de cada cálculo (Dt) para não congelar a Unity
            int maxEditorSteps = 4000; 
            if (currentSteps > maxEditorSteps)
            {
                currentSteps = maxEditorSteps;
                currentDt = orbitalPeriod / maxEditorSteps;
            }
        }

        Vector3[] points = new Vector3[currentSteps];
        points[0] = simulatedPosition;
        int validSteps = 1;

        // Rastreadores para achar os pontos extremos durante o desenho
        float minSqDist = float.MaxValue;
        float maxSqDist = 0f;
        Vector3 pePos = simulatedPosition;
        Vector3 apPos = simulatedPosition;

        for (int i = 1; i < currentSteps; i++)
        {
            Vector3 offset = planetRigidbody.position - simulatedPosition;
            float sqrDst = offset.sqrMagnitude;

            if (sqrDst > 0.0001f)
            {
                Vector3 direction = offset.normalized;
                float gravityMagnitude = (G * planetRigidbody.mass) / sqrDst;
                simulatedVelocity += (direction * gravityMagnitude) * currentDt;
            }

            simulatedPosition += simulatedVelocity * currentDt;
            points[i] = simulatedPosition;
            validSteps++;

            // Registra a posição se for o ponto mais próximo (Pe) ou mais distante (Ap)
            if (sqrDst < minSqDist) { minSqDist = sqrDst; pePos = simulatedPosition; }
            if (sqrDst > maxSqDist) { maxSqDist = sqrDst; apPos = simulatedPosition; }

            // Bateu no chão
            if (sqrDst < (EffectivePlanetRadius * EffectivePlanetRadius)) break;
        }

        // --- Desenho da Linha ---
        Vector3[] finalTrajectory = new Vector3[validSteps];
        System.Array.Copy(points, finalTrajectory, validSteps);

        Handles.color = new Color(0.2f, 0.8f, 1f, 0.8f);
        Handles.DrawAAPolyLine(lineWidth, finalTrajectory);

        // --- Desenho dos Marcadores e Textos ---
        DrawMarker(shipRigidbody.position, " Nave", Color.white);
        DrawMarker(pePos, " Pe", Color.green);
        
        // Se a nave não estiver escapando do planeta, desenhamos o Apoapsis
        if (!isEscaping)
        {
            DrawMarker(apPos, " Ap", new Color(0.2f, 0.8f, 1f));
        }
    }

    // Função auxiliar para desenhar o ponto e o texto escaláveis
    private void DrawMarker(Vector3 position, string label, Color color)
    {
        Handles.color = color;
        
        // Mantém o tamanho do ponto consistente independente do zoom
        float size = HandleUtility.GetHandleSize(position) * 0.05f; 
        Handles.DotHandleCap(0, position, Quaternion.identity, size, EventType.Repaint);

        GUIStyle style = new GUIStyle();
        style.normal.textColor = color;
        style.fontSize = 14;
        style.fontStyle = FontStyle.Bold;

        Handles.Label(position, label, style);
    }
#endif

    void OnGUI()
    {
        if (shipRigidbody == null || planetRigidbody == null) return;

        float speed = shipRigidbody.linearVelocity.magnitude;
        float currentAltitude = Vector3.Distance(shipRigidbody.position, planetRigidbody.position) - EffectivePlanetRadius;

        GUIStyle style = new GUIStyle();
        style.fontSize = 20;

        GUI.Box(new Rect(10, 10, 500, 180), "");

        style.normal.textColor = Color.white;
        GUI.Label(new Rect(20, 20, 400, 30), $"Velocidade: {speed:F2} m/s", style);
        GUI.Label(new Rect(20, 50, 400, 30), $"Altitude Atual: {currentAltitude:F2} m", style);

        style.normal.textColor = new Color(0.2f, 0.8f, 1f); 
        string apoStr = isEscaping ? "ESCAPE (Infinita)" : $"{apoapsisAltitude:F2} m";
        GUI.Label(new Rect(20, 90, 480, 30), $"Apoapsis (Ap): {apoStr}", style);

        if (periapsisAltitude < 0)
        {
            style.normal.textColor = Color.red;
            GUI.Label(new Rect(20, 120, 480, 30), $"Periapsis (Pe): {periapsisAltitude:F2} m [COLISÃO / SUB-ORBITAL]", style);
        }
        else
        {
            style.normal.textColor = Color.green;
            GUI.Label(new Rect(20, 120, 480, 30), $"Periapsis (Pe): {periapsisAltitude:F2} m [ÓRBITA ESTÁVEL]", style);
        }
    }
}