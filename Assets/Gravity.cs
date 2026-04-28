using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Gravity : MonoBehaviour
{
    public static float GRAVITY_CONSTANT = 144.0f;

    [SerializeField]
    private Rigidbody body;

    private Rigidbody rb;

    public Rigidbody Attractor => body;

    public void SetBody(Rigidbody attractor)
    {
        body = attractor;
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        rb = GetComponent<Rigidbody>();
    }

    // Update is called once per frame
    void FixedUpdate()
    {
        if (body == null || rb == null)
            return;

        Vector3 offset = body.position - transform.position;
        float distanceSqr = offset.sqrMagnitude;
        if (distanceSqr > 0.0001f)
        {
            Vector3 direction = offset.normalized;

            float gravityMagnitude = (GRAVITY_CONSTANT * body.mass) / distanceSqr;
            
            rb.AddForce(gravityMagnitude * direction, ForceMode.Acceleration);
        }
    }
}
