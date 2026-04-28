using UnityEngine;

public static class TreePrimitiveFactory
{
    public static void AddCylinder(
        MeshBuilder builder,
        Vector3 baseCenter,
        float height,
        float bottomRadius,
        float topRadius,
        int segments,
        Color color,
        float rotationDegrees = 0f)
    {
        segments = Mathf.Max(3, segments);
        height = Mathf.Max(0.01f, height);
        bottomRadius = Mathf.Max(0.001f, bottomRadius);
        topRadius = Mathf.Max(0.001f, topRadius);

        Vector3 topCenter = baseCenter + Vector3.up * height;
        float angleStep = 360f / segments;

        for (int i = 0; i < segments; i++)
        {
            float angleA = rotationDegrees + i * angleStep;
            float angleB = rotationDegrees + (i + 1) * angleStep;

            Vector3 bottomA = baseCenter + Radial(angleA, bottomRadius);
            Vector3 bottomB = baseCenter + Radial(angleB, bottomRadius);
            Vector3 topA = topCenter + Radial(angleA, topRadius);
            Vector3 topB = topCenter + Radial(angleB, topRadius);

            builder.AddQuad(bottomB, bottomA, topA, topB, color);
            builder.AddTriangle(baseCenter, bottomA, bottomB, color);
            builder.AddTriangle(topCenter, topB, topA, color);
        }
    }

    public static void AddCone(
        MeshBuilder builder,
        Vector3 baseCenter,
        float height,
        float radius,
        int segments,
        Color color,
        float rotationDegrees = 0f,
        bool addBaseCap = true)
    {
        segments = Mathf.Max(3, segments);
        height = Mathf.Max(0.01f, height);
        radius = Mathf.Max(0.001f, radius);

        Vector3 tip = baseCenter + Vector3.up * height;
        float angleStep = 360f / segments;

        for (int i = 0; i < segments; i++)
        {
            float angleA = rotationDegrees + i * angleStep;
            float angleB = rotationDegrees + (i + 1) * angleStep;
            Vector3 baseA = baseCenter + Radial(angleA, radius);
            Vector3 baseB = baseCenter + Radial(angleB, radius);

            builder.AddTriangle(baseB, baseA, tip, color);

            if (addBaseCap)
                builder.AddTriangle(baseCenter, baseA, baseB, color);
        }
    }

    public static void AddPyramid(
        MeshBuilder builder,
        Vector3 baseCenter,
        float height,
        float radius,
        Color color,
        float rotationDegrees = 45f,
        bool addBaseCap = true)
    {
        AddCone(builder, baseCenter, height, radius, 4, color, rotationDegrees, addBaseCap);
    }

    public static void AddCube(
        MeshBuilder builder,
        Vector3 center,
        Vector3 size,
        Color color,
        float yawDegrees = 0f)
    {
        Vector3 half = size * 0.5f;
        Quaternion rotation = Quaternion.Euler(0f, yawDegrees, 0f);

        Vector3 Local(float x, float y, float z)
        {
            return center + rotation * new Vector3(x * half.x, y * half.y, z * half.z);
        }

        Vector3 lbf = Local(-1f, -1f, 1f);
        Vector3 rbf = Local(1f, -1f, 1f);
        Vector3 rtf = Local(1f, 1f, 1f);
        Vector3 ltf = Local(-1f, 1f, 1f);
        Vector3 lbb = Local(-1f, -1f, -1f);
        Vector3 rbb = Local(1f, -1f, -1f);
        Vector3 rtb = Local(1f, 1f, -1f);
        Vector3 ltb = Local(-1f, 1f, -1f);

        builder.AddQuad(lbf, rbf, rtf, ltf, color);
        builder.AddQuad(rbb, lbb, ltb, rtb, color);
        builder.AddQuad(rbf, rbb, rtb, rtf, color);
        builder.AddQuad(lbb, lbf, ltf, ltb, color);
        builder.AddQuad(ltf, rtf, rtb, ltb, color);
        builder.AddQuad(lbb, rbb, rbf, lbf, color);
    }

    private static Vector3 Radial(float degrees, float radius)
    {
        float radians = degrees * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(radians) * radius, 0f, Mathf.Sin(radians) * radius);
    }
}
