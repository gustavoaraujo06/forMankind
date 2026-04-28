using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class MeshBuilder
{
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<int> triangles = new List<int>();
    private readonly List<Vector3> normals = new List<Vector3>();
    private readonly List<Color> colors = new List<Color>();

    public int VertexCount => vertices.Count;

    public int TriangleCount => triangles.Count / 3;

    public int AddVertex(Vector3 vertex, Vector3 normal, Color color)
    {
        int index = vertices.Count;
        vertices.Add(vertex);
        normals.Add(normal.sqrMagnitude > 0.000001f ? normal.normalized : Vector3.up);
        colors.Add(color);
        return index;
    }

    public void AddTriangleIndices(int a, int b, int c)
    {
        if (a == b || b == c || c == a)
            return;

        triangles.Add(a);
        triangles.Add(b);
        triangles.Add(c);
    }

    public void AddQuadIndices(int a, int b, int c, int d)
    {
        AddTriangleIndices(a, b, c);
        AddTriangleIndices(a, c, d);
    }

    public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Color color)
    {
        Vector3 normal = Vector3.Cross(b - a, c - a);
        if (normal.sqrMagnitude <= 0.000001f)
            return;

        normal.Normalize();
        int baseIndex = vertices.Count;

        vertices.Add(a);
        vertices.Add(b);
        vertices.Add(c);

        normals.Add(normal);
        normals.Add(normal);
        normals.Add(normal);

        colors.Add(color);
        colors.Add(color);
        colors.Add(color);

        triangles.Add(baseIndex);
        triangles.Add(baseIndex + 1);
        triangles.Add(baseIndex + 2);
    }

    public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        AddTriangle(a, b, c, color);
        AddTriangle(a, c, d, color);
    }

    public void Transform(Matrix4x4 matrix)
    {
        for (int i = 0; i < vertices.Count; i++)
            vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);

        for (int i = 0; i < normals.Count; i++)
            normals[i] = matrix.MultiplyVector(normals[i]).normalized;
    }

    public Mesh BuildMesh(string name)
    {
        Mesh mesh = new Mesh
        {
            name = name,
            indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16
        };

        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.SetNormals(normals);
        mesh.SetColors(colors);
        mesh.RecalculateBounds();
        return mesh;
    }
}
