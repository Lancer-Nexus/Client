// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package
// Thanks to @Varon for his unity Catmull-Rom interpolation + explanations

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using LibreLancer.Thorn;

namespace LibreLancer.Thn
{
    /// <summary>
    /// Constant speed path using Uniform Catmull-Rom interpolation between points, and Squad interpolation for Quaternions
    /// </summary>
    public class MotionPath
    {
        private const int OPEN = 1;
        private const int CLOSED = 0;

        private const int LengthSamples = 17;
        private const int LengthIntervals = LengthSamples - 1;

        [InlineArray(LengthSamples)]
        private struct ArcLengthTable
        {
            private float element0;
        }


        private static Dictionary<string, object> env = new()
        {
            { "OPEN", OPEN },
            { "CLOSED", CLOSED }
        };

        private bool loop;

        public bool Closed
        {
            get { return loop; }
        }

        public bool HasOrientation { get; }

        private Vector3 GetVec(object o)
        {
            var tab = (ThornTable) o;
            return new Vector3((float) tab[1], (float) tab[2], (float) tab[3]);
        }

        private Quaternion GetQuat(object o)
        {
            var tab = (ThornTable) o;
            return new Quaternion((float) tab[2], (float) tab[3], (float) tab[4], (float) tab[1]);
        }

        private Vector3 startPoint, endPoint;
        private Quaternion startQuat, endQuat;
        private Quaternion[] curveQuats = [];
        private bool curve = false;
        private CubicPolynomial[] segments = [];
        private float[] segmentLengths = [];



        private ArcLengthTable[] arcLengths;
        private float totalLength;

        public MotionPath(string pathdescriptor)
        {
            // Abuse the Lua runtime to parse the path descriptor for us
            var rt = new ThornRunner(env, null);
            var path = (ThornTable) (rt.DoString("path = {" + pathdescriptor + "}")["path"]);
            var type = (int) path[1];
            loop = type == CLOSED;
            // detect if orientations are present
            var orient = (ThornTable) path[3];

            if (orient.Length >= 4)
            {
                HasOrientation = true;
            }

            var points = new List<Vector3>();
            var quaternions = new List<Quaternion>();

            // Construct path
            for (int i = 2; i <= path.Length; i++)
            {
                if (HasOrientation && i % 2 != 0)
                    quaternions.Add(GetQuat(path[i]));
                else
                    points.Add(GetVec(path[i]));
            }

            if (loop)
            {
                quaternions.Add(quaternions[0]);
            }

            if (points.Count < 2)
            {
                throw new Exception("Path does not have minimum two points");
            }

            if (points.Count > 2)
            {
                curve = true;
                curveQuats = quaternions.ToArray();
            }

            startPoint = points[0];
            endPoint = loop ? startPoint : points[points.Count - 1];

            if (HasOrientation)
            {
                startQuat = quaternions[0];
                endQuat = quaternions[quaternions.Count - 1];
            }

            //
            if (curve)
            {
                BuildSegments(points);
            }
        }



        private void BuildSegments(List<Vector3> srcPoints)
        {
            var ps = new List<Vector3>(srcPoints.Count + 3);

            if (loop)
            {
                ps.Add(srcPoints[srcPoints.Count - 1]);
                ps.AddRange(srcPoints);
                ps.Add(srcPoints[0]);
                ps.Add(srcPoints[1]);
            }
            else
            {
                ps.Add(srcPoints[0]);
                ps.AddRange(srcPoints);
                ps.Add(srcPoints[^1]);
            }

            var sg = new List<CubicPolynomial>();

            for (int i = 1; i < ps.Count - 2; i++)
            {
                sg.Add(UniformCatmullRom(ps[i - 1], ps[i], ps[i + 1], ps[i + 2]));
            }

            segments = sg.ToArray();
            segmentLengths = new float[segments.Length];
            arcLengths = new ArcLengthTable[segments.Length];

            for (int i = 0; i < segments.Length; i++)
            {
                Vector3 prev = segments[i].ValueAt(0);

                for (int j = 1; j < LengthSamples; j++)
                {
                    float t = (float)j / (LengthSamples - 1);
                    Vector3 pos = segments[i].ValueAt(t);

                    arcLengths[i][j] =
                        arcLengths[i][j - 1] + Vector3.Distance(prev, pos);

                    prev = pos;
                }

                segmentLengths[i] = arcLengths[i][LengthSamples - 1];
                totalLength += segmentLengths[i];
            }

        }

        private void GetSegmentParameter(
            float t,
            out int segmentIndex,
            out float segmentT)
        {
            float distance = t * totalLength;
            float segmentStart = 0;

            for (int i = 0; i < segments.Length; i++)
            {
                float segmentEnd = segmentStart + segmentLengths[i];

                if (distance <= segmentEnd || i == segments.Length - 1)
                {
                    float localDistance = distance - segmentStart;
                    var lengths = arcLengths[i];
                    int low = 0;
                    int bit = LengthIntervals >> 1;

                    while (bit > 0)
                    {
                        int mid = low + bit;

                        if (mid < LengthIntervals && lengths[mid] < localDistance)
                            low = mid;

                        bit >>= 1;
                    }

                    int index = low;

                    float d0 = lengths[index];
                    float d1 = lengths[index + 1];

                    float fraction = d1 > d0
                        ? (localDistance - d0) / (d1 - d0)
                        : 0;

                    segmentIndex = i;
                    segmentT = (index + fraction) / LengthIntervals;

                    return;
                }

                segmentStart = segmentEnd;
            }

            throw new Exception("Something has gone horribly wrong in MotionPath");
        }


        public Vector3 GetPosition(float t)
        {
            if (t >= 1) return endPoint;
            if (t <= 0) return startPoint;

            if (!curve)
            {
                return Vector3.Lerp(startPoint, endPoint, t);
            }

            GetSegmentParameter(t, out int segment, out float segmentT);

            return segments[segment].ValueAt(segmentT);
        }

        public Vector3 GetDirection(float t, bool reverse = false)
        {
            if (!curve)
            {
                var direction = (endPoint - startPoint).Normalized();
                return reverse ? direction : -direction;
            }

            t = MathHelper.Clamp(t, 0, 1);

            GetSegmentParameter(t, out int segment, out float segmentT);

            var tangent = segments[segment].TangentAt(segmentT).Normalized();

            return reverse ? tangent : -tangent;
        }

        public Quaternion GetOrientation(float t)
        {
            if (!HasOrientation)
                throw new NotSupportedException();

            if (t <= 0) return startQuat;
            if (t >= 1) return endQuat;

            if (!curve)
                return Quaternion.Slerp(startQuat, endQuat, t);

            GetSegmentParameter(t, out int segment, out float segmentT);

            int count = loop ? curveQuats.Length - 1 : curveQuats.Length;

            Quaternion GetQuat(int index)
            {
                if (loop)
                {
                    index %= count;
                    if (index < 0)
                        index += count;
                }
                else
                {
                    index = Math.Clamp(index, 0, count - 1);
                }

                return curveQuats[index];
            }

            Quaternion q0 = GetQuat(segment - 1);
            Quaternion q1 = GetQuat(segment);
            Quaternion q2 = GetQuat(segment + 1);
            Quaternion q3 = GetQuat(segment + 2);

            QuaternionEx.SquadSetup(
                q0, q1, q2, q3,
                out var a,
                out var b,
                out var c
            );

            float samplePosition = segmentT * LengthIntervals;

            int sampleIndex = Math.Min(
                (int)samplePosition,
                LengthIntervals - 1
            );

            float fraction = samplePosition - sampleIndex;

            float t0 = (float)sampleIndex / LengthIntervals;
            float t1 = (float)(sampleIndex + 1) / LengthIntervals;

            var qa = QuaternionEx.Squad(q1, a, b, c, t0);
            var qb = QuaternionEx.Squad(q1, a, b, c, t1);

            return Quaternion.Slerp(qa, qb, fraction);
        }

        private static CubicPolynomial UniformCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
        {
            return CubicPolynomial.Create(
                p1,
                (p2 - p0) / 2.0f,
                p2,
                (p3 - p1) / 2.0f
            );
        }


        private struct CubicPolynomial
        {
            private readonly Vector3 c0;
            private readonly Vector3 c1;
            private readonly Vector3 c2;
            private readonly Vector3 c3;

            private CubicPolynomial(Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3) : this()
            {
                this.c0 = c0;
                this.c1 = c1;
                this.c2 = c2;
                this.c3 = c3;
            }

            public Vector3 ValueAt(float normalizedTime)
            {
                float t2 = normalizedTime * normalizedTime;
                float t3 = t2 * normalizedTime;
                return c0 + c1 * normalizedTime + c2 * t2 + c3 * t3;
            }

            public Vector3 TangentAt(float normalizedTime)
            {
                float t2 = normalizedTime * normalizedTime;
                return c1 + 2.0f * c2 * normalizedTime + 3.0f * c3 * t2;
            }

            public static CubicPolynomial Create(Vector3 x0, Vector3 t0, Vector3 x1, Vector3 t1)
            {
                Vector3 c0 = x0;
                Vector3 c1 = t0;
                Vector3 c2 = -3 * x0 + 3 * x1 - 2 * t0 - t1;
                Vector3 c3 = 2 * x0 - 2 * x1 + t0 + t1;
                return new CubicPolynomial(c0, c1, c2, c3);
            }
        }
    }
}
