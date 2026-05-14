using System;
using UnityEngine;

[Serializable]
public readonly struct Vector3d
{
    public static readonly Vector3d zero = new Vector3d(0d, 0d, 0d);
    public static readonly Vector3d one = new Vector3d(1d, 1d, 1d);
    public static readonly Vector3d up = new Vector3d(0d, 1d, 0d);
    public static readonly Vector3d right = new Vector3d(1d, 0d, 0d);
    public static readonly Vector3d forward = new Vector3d(0d, 0d, 1d);

    public readonly double x;
    public readonly double y;
    public readonly double z;

    public Vector3d(double x, double y, double z)
    {
        this.x = x;
        this.y = y;
        this.z = z;
    }

    public double SqrMagnitude => x * x + y * y + z * z;
    public double Magnitude => Math.Sqrt(SqrMagnitude);
    public bool IsFinite => IsFiniteValue(x) && IsFiniteValue(y) && IsFiniteValue(z);

    public Vector3d Normalized
    {
        get
        {
            double magnitude = Magnitude;
            return magnitude > 1e-12d ? this / magnitude : zero;
        }
    }

    public Vector3 ToVector3()
    {
        return new Vector3((float)x, (float)y, (float)z);
    }

    public override string ToString()
    {
        return $"({x:F3}, {y:F3}, {z:F3})";
    }

    public static Vector3d FromVector3(Vector3 value)
    {
        return new Vector3d(value.x, value.y, value.z);
    }

    public static double Dot(Vector3d a, Vector3d b)
    {
        return a.x * b.x + a.y * b.y + a.z * b.z;
    }

    public static Vector3d Cross(Vector3d a, Vector3d b)
    {
        return new Vector3d(
            a.y * b.z - a.z * b.y,
            a.z * b.x - a.x * b.z,
            a.x * b.y - a.y * b.x);
    }

    public static double Distance(Vector3d a, Vector3d b)
    {
        return (a - b).Magnitude;
    }

    public static Vector3d Rotate(Quaternion rotation, Vector3d value)
    {
        double qx = rotation.x;
        double qy = rotation.y;
        double qz = rotation.z;
        double qw = rotation.w;

        double tx = 2d * (qy * value.z - qz * value.y);
        double ty = 2d * (qz * value.x - qx * value.z);
        double tz = 2d * (qx * value.y - qy * value.x);

        return new Vector3d(
            value.x + qw * tx + (qy * tz - qz * ty),
            value.y + qw * ty + (qz * tx - qx * tz),
            value.z + qw * tz + (qx * ty - qy * tx));
    }

    public static Vector3d RotateInverse(Quaternion rotation, Vector3d value)
    {
        return Rotate(Quaternion.Inverse(rotation), value);
    }

    public static Vector3d operator +(Vector3d a, Vector3d b)
    {
        return new Vector3d(a.x + b.x, a.y + b.y, a.z + b.z);
    }

    public static Vector3d operator -(Vector3d a, Vector3d b)
    {
        return new Vector3d(a.x - b.x, a.y - b.y, a.z - b.z);
    }

    public static Vector3d operator -(Vector3d value)
    {
        return new Vector3d(-value.x, -value.y, -value.z);
    }

    public static Vector3d operator *(Vector3d value, double scalar)
    {
        return new Vector3d(value.x * scalar, value.y * scalar, value.z * scalar);
    }

    public static Vector3d operator *(double scalar, Vector3d value)
    {
        return value * scalar;
    }

    public static Vector3d operator /(Vector3d value, double scalar)
    {
        return new Vector3d(value.x / scalar, value.y / scalar, value.z / scalar);
    }

    private static bool IsFiniteValue(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
