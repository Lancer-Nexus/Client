// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;

namespace LibreLancer;

public static class QuaternionEx
{
    public static Quaternion Squad(Quaternion value1, Quaternion value2, Quaternion value3, Quaternion value4, float amount)
    {
       var start = Quaternion. Slerp( value1,  value4, amount);
       var end = Quaternion.Slerp(value2, value3, amount);
       return Quaternion.Slerp(start, end, 2 * amount * (1.0f - amount));
    }

    public static void SquadSetup(Quaternion value1, Quaternion value2, Quaternion value3, Quaternion value4,
        out Quaternion a, out Quaternion b, out Quaternion c)
    {
        Quaternion q0 = (value1 + value2).LengthSquared() < (value1 - value2).LengthSquared() ? -value1 : value1;
        Quaternion q2 = (value2 + value3).LengthSquared() < (value2 - value3).LengthSquared() ? -value3 : value3;
        Quaternion q3 = (value3 + value4).LengthSquared() < (value3 - value4).LengthSquared() ? -value4 : value4;
        Quaternion q1 = value2;

        Quaternion q1Inverse = Quaternion.Inverse(q1);
        Quaternion q2Inverse = Quaternion.Inverse(q2);

        a = q1 * Exp((Log(q1Inverse * q0) + Log(q1Inverse * q2)) * -0.25f);
        b = q2 * Exp((Log(q2Inverse * q3) + Log(q2Inverse * q1)) * -0.25f);
        c = q2;
    }

    public static Quaternion Log(Quaternion q)
    {
        const float Epsilon = 0.00001f;

        float w = Math.Clamp(q.W, -1.0f, 1.0f);

        float theta = MathF.Acos(w);
        float sinTheta = MathF.Sin(theta);

        if (sinTheta < Epsilon)
            return new Quaternion(q.X, q.Y, q.Z, 0.0f);

        float s = theta / sinTheta;

        return new Quaternion(
            q.X * s,
            q.Y * s,
            q.Z * s,
            0.0f);
    }

    public static Quaternion Exp(Quaternion q)
    {
        float theta = MathF.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z);

        var (sinTheta, cosTheta) = MathF.SinCos(theta);

        float s = sinTheta / theta;

        if (MathF.Abs(theta) <= 1.0e-6f)
            s = 1.0f;

        return new Quaternion(
            q.X * s,
            q.Y * s,
            q.Z * s,
            cosTheta);
    }

    public static Quaternion LookAt(Vector3 sourcePoint, Vector3 destPoint)
    {
        if (MathF.Abs((sourcePoint - destPoint).LengthSquared()) < float.Epsilon)
        {
            return Quaternion.Identity;
        }
        var forwardVector = Vector3.Normalize(destPoint - sourcePoint);

        float dot = Vector3.Dot(-Vector3.UnitZ, forwardVector);

        if (System.Math.Abs(dot - (-1.0f)) < 0.000001f)
        {
            //TODO: This is broken
            return new Quaternion(0,1,0, 0);
        }
        if (System.Math.Abs(dot - (1.0f)) < 0.000001f)
        {
            return new Quaternion(0, 0, 0, 1);
        }

        float rotAngle = (float)System.Math.Acos(dot);
        Vector3 rotAxis = Vector3.Cross(-Vector3.UnitZ, forwardVector);
        rotAxis = Vector3.Normalize(rotAxis);
        return Quaternion.CreateFromAxisAngle(rotAxis, rotAngle);
    }
    //based on https://stackoverflow.com/questions/52413464/look-at-quaternion-using-up-vector/52551983#52551983
    public static Quaternion LookRotation(Vector3 forward, Vector3 up)
    {
        var F = Vector3.Normalize(forward);
        var R = Vector3.Normalize(Vector3.Cross(up, forward));
        var U = Vector3.Cross(F, R);

        var m00 = R.X;
        var m01 = R.Y;
        var m02 = R.Z;
        var m10 = U.X;
        var m11 = U.Y;
        var m12 = U.Z;
        var m20 = F.X;
        var m21 = F.Y;
        var m22 = F.Z;
        var q = new Quaternion();


        float trace = m00 + m11 + m22;
        if (trace > 0f)
        {
            var s = 0.5f / (float)System.Math.Sqrt(trace + 1f);
            q.W = 0.25f / s;
            q.X = (m12 - m21) * s;
            q.Y = (m20 - m02) * s;
            q.Z = (m01 - m10) * s;
            return q;
        }
        else
        {
            if ((m00 >= m11) && (m00 >= m22))
            {
                var s = 2f * (float)System.Math.Sqrt(1f + m00 - m11 - m22);
                q.X = 0.25f * s;
                q.Y = (m01 + m10) / s;
                q.Z = (m02 + m20) / s;
                q.W = (m12 - m21) / s;
                return q;
            }
            else if (m11 > m22)
            {
                var s = 2 * (float)System.Math.Sqrt(1f + m11 - m00 - m22);
                q.X = (m10 + m01) / s;
                q.Y = 0.25f * s;
                q.Z = (m21 + m12) / s;
                q.W = (m20 - m02) / s;
                return q;
            }
            else
            {
                var s = 2 * (float)System.Math.Sqrt(1f + m22 - m00 - m11);
                q.X = (m20 + m02) / s;
                q.Y = (m21 + m12) / s;
                q.Z = 0.25f * s;
                q.W = (m01 - m10) / s;
                return q;
            }
        }
    }
}
