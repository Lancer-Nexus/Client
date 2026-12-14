// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;
using LibreLancer.Data.Schema.Effects;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Render.Materials;
using LibreLancer.Resources;

namespace LibreLancer.Render
{
    public unsafe class BeamsBuffer : IDisposable
    {
        private const int MAX_BEAMS = 500;

        private VertexBuffer bufferSpear;
        private VertexBuffer bufferBolt;
        private CommandBuffer commands = null!;
        private ResourceManager res = null!;
        private ProjectileMaterial material;

        /*
         * BeamSpear Indices
         * 0 - Quad Center
         * 1 - Quad TL
         * 2 - Quad TR
         * 3 - Quad BL
         * 4 - Quad BR
         * 5 - Mid-top
         * 6 - Mid-bottom
         * 7 - Mid-left
         * 8 - Mid-right
         * 9 - Mid-mid
         * 10 - Tip
         * 11 - Trail
         */
        private static readonly ushort[] spearIndices =
        [
            0,1,2,
            0,1,3,
            0,2,4,
            0,3,4,
            5,9,11,
            5,9,10,
            6,9,11,
            6,9,10,
            7,9,11,
            7,9,10,
            8,9,11,
            8,9,10
        ];
        /*
         * BeamBolt Indices
         * 0 - Quad Center
         * 1 - Quad Up
         * 2 - Quad Down
         * 3 - Quad Left
         * 4 - Quad Right
         * 5 - Core Center
         * 6 - Core Up
         * 7 - Core Down
         * 8 - Core Left
         * 9 - Core Right
         * 10 - Secondary Center
         * 11 - Secondary Up
         * 12 - Secondary Down
         * 13 - Secondary Left
         * 14 - Secondary Right
         * 15 - Tip
         * 16 - Tail
         */
        private static readonly ushort[] boltIndices =
        [
            0,1,2,
            0,1,3,
            0,2,4,
            0,3,4,
            5,9,15,
            6,9,15,
            7,9,15,
            8,9,15,
            // mid to sec-up
            5,6,10,
            6,10,11,
            // mid to sec-down
            5,7,10,
            10,12,7,
            // mid to sec-left
            5,8,10,
            10,13,8,
            // mid to sec-right
            5,9,10,
            10,14,9,
            // sec to tail
            10,11,16,
            10,12,16,
            10,13,16,
            10,14,16
        ];
        // TODO: Retail's only known call forwards EBX+0x78 / EBX+0x80 as the scale value;
        // the field meanings and zero case are unresolved, so flash_size mapping is still unknown.
        // See docs/evidence/renderer/beam-bolt-flash-size-investigation-20261020.md.
        private static ushort[] ConstructIndices(ushort[] source, int vcount, int count)
        {
            var indices = new ushort[source.Length * count];
            var j = 0;
            for (var i = 0; i < count; i++)
            {
                var vOff = vcount * i;
                for (var k = 0; k < source.Length; k++) indices[j++] = (ushort) (vOff + source[k]);
            }
            return indices;
        }
        public BeamsBuffer(ResourceManager res, RenderContext context)
        {
            var idx1 = ConstructIndices(spearIndices, 12, MAX_BEAMS);
            bufferSpear = new VertexBuffer(context ,typeof(VertexPositionColorTexture), MAX_BEAMS * 12, true);
            var el1 = new ElementBuffer(context, idx1.Length);
            el1.SetData(idx1);
            bufferSpear.SetElementBuffer(el1);
            var idx2 = ConstructIndices(boltIndices, 17, MAX_BEAMS);
            bufferBolt = new VertexBuffer(context, typeof(VertexPositionColorTexture), MAX_BEAMS * 17, true);
            var el2 = new ElementBuffer(context, idx2.Length);
            el2.SetData(idx2);
            bufferBolt.SetElementBuffer(el2);
            material = new ProjectileMaterial(res);
        }

        public void Dispose()
        {
            bufferSpear.Elements?.Dispose();
            bufferSpear.Dispose();
            bufferBolt.Elements?.Dispose();
            bufferBolt.Dispose();
        }
        private VertexPositionColorTexture* verticesSpear;
        private VertexPositionColorTexture* verticesBolt;
        private int vertexCountSpear = 0;
        private int vertexCountBolt = 0;
        private int boltCount = 0;
        private int spearCount = 0;
        private bool begun = false;
        private ICamera camera = null!;
        private readonly float[] boltPriorities = new float[MAX_BEAMS];
        private readonly float[] spearPriorities = new float[MAX_BEAMS];
        private readonly int[] boltPriorityHeap = new int[MAX_BEAMS];
        private readonly int[] spearPriorityHeap = new int[MAX_BEAMS];
        public void Begin(CommandBuffer commands, ResourceManager res, ICamera cam)
        {
            if(begun) throw new InvalidOperationException();
            this.commands = commands;
            this.res = res;
            camera = cam;
            verticesSpear = (VertexPositionColorTexture*)bufferSpear.BeginStreaming();
            verticesBolt = (VertexPositionColorTexture*) bufferBolt.BeginStreaming();
            begun = true;
        }

        private int SelectBeamSlot(float[] priorities, int[] priorityHeap, int count, float priority)
        {
            if (!float.IsFinite(priority) || priority <= 0)
                return -1;

            if (count < MAX_BEAMS)
                return count;

            var lowestIndex = priorityHeap[0];
            return priority > priorities[lowestIndex] ? lowestIndex : -1;
        }

        private static void SiftUp(int[] heap, float[] priorities, int index)
        {
            while (index > 0)
            {
                var parent = (index - 1) / 2;
                if (priorities[heap[parent]] <= priorities[heap[index]])
                    break;
                (heap[parent], heap[index]) = (heap[index], heap[parent]);
                index = parent;
            }
        }

        private static void SiftDown(int[] heap, float[] priorities, int count, int index)
        {
            while (true)
            {
                var left = (index * 2) + 1;
                if (left >= count)
                    return;
                var right = left + 1;
                var smallest = right < count && priorities[heap[right]] < priorities[heap[left]]
                    ? right
                    : left;
                if (priorities[heap[index]] <= priorities[heap[smallest]])
                    return;
                (heap[index], heap[smallest]) = (heap[smallest], heap[index]);
                index = smallest;
            }
        }

        private static void CommitBeamSlot(float[] priorities, int[] priorityHeap, int count,
            int slot, float priority)
        {
            priorities[slot] = priority;
            if (count < MAX_BEAMS)
            {
                priorityHeap[count] = slot;
                SiftUp(priorityHeap, priorities, count);
            }
            else
            {
                SiftDown(priorityHeap, priorities, count, 0);
            }
        }

        private float CalculateBeamPriority(Vector3 position, Vector3 direction,
            float backwardLength, float forwardLength, float radialRadius)
        {
            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z) ||
                !float.IsFinite(direction.X) || !float.IsFinite(direction.Y) || !float.IsFinite(direction.Z) ||
                !float.IsFinite(backwardLength) || !float.IsFinite(forwardLength) ||
                !float.IsFinite(radialRadius))
                return 0;

            var directionLength = direction.LengthSquared();
            direction = directionLength > 1e-12f && float.IsFinite(directionLength)
                ? direction / MathF.Sqrt(directionLength)
                : Vector3.UnitZ;

            backwardLength = MathF.Abs(backwardLength);
            forwardLength = MathF.Abs(forwardLength);
            radialRadius = MathF.Abs(radialRadius);
            var center = position + direction * ((forwardLength - backwardLength) * 0.5f);
            var radius = ((forwardLength + backwardLength) * 0.5f) + radialRadius;
            if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(center.Z) ||
                !float.IsFinite(radius) || radius < 0)
                return 0;

            if (!camera.FrustumCheck(new BoundingSphere(center, radius)))
                return 0;

            var distance = Vector3.Distance(camera.Position, center);
            if (!float.IsFinite(distance))
                return 0;

            return 1f / (1f + MathF.Max(0, distance - radius));
        }

        private static Texture2D? code_beam;
        public void End()
        {
            if(!begun) throw new InvalidOperationException();
            begun = false;
            if(code_beam == null || code_beam.IsDisposed)
                code_beam = (Texture2D?)res.FindTexture("code_beam");
            bufferSpear.EndStreaming(vertexCountSpear);
            bufferBolt.EndStreaming(vertexCountBolt);
            if (vertexCountSpear > 0)
            {
                commands.AddCommand(material, null, commands.WorldBuffer.Identity, Lighting.Empty,
                    bufferSpear, 1.0f,
                    PrimitiveTypes.TriangleList, 0, 0, spearCount * (spearIndices.Length / 3), SortLayers.OBJECT);
                spearCount = 0;
                vertexCountSpear = 0;
            }
            if (boltCount > 0)
            {
                commands.AddCommand(material, null, commands.WorldBuffer.Identity, Lighting.Empty,
                    bufferBolt, 1.0f,
                    PrimitiveTypes.TriangleList, 0, 0, boltCount * (boltIndices.Length / 3),SortLayers.OBJECT);
                vertexCountBolt = 0;
                boltCount = 0;
            }
        }

        public void AddBeamBolt(Vector3 p, Vector3 normal, BeamBolt bolt, float maxTrailLen)
        {
            if (!begun) throw new InvalidOperationException();
            var coreLen = Math.Min(maxTrailLen, bolt.CoreLength);
            var tailLength = Math.Min(maxTrailLen, bolt.TailLength + bolt.CoreLength);
            var radialRadius = Math.Max(Math.Abs(bolt.HeadWidth), Math.Max(Math.Abs(bolt.CoreWidth),
                Math.Abs(bolt.SecCoreWidth))) * 0.5f;
            var priority = CalculateBeamPriority(p, normal,
                Math.Max(Math.Abs(coreLen), Math.Abs(tailLength)), bolt.TipLength, radialRadius);
            var slot = SelectBeamSlot(boltPriorities, boltPriorityHeap, boltCount, priority);
            if (slot < 0) return;
            var isNew = boltCount < MAX_BEAMS;
            var vertexIndex = slot * 17;

            // Head
            CoordsFromTexture(bolt.HeadTexture!, out var tl, out var tr, out var bl, out var br, out var mid);
            GetBeamBasis(normal, out normal, out var right, out var up);
            var hRad = bolt.HeadWidth / 2;
            var cRad = bolt.CoreWidth / 2;
            var secRad = bolt.SecCoreWidth / 2;
            var headCoreColor = ApplyBeamBrightness(bolt.CoreColor, bolt.HeadBrightness);
            var headOuterColor = ApplyBeamBrightness(bolt.OuterColor, bolt.HeadBrightness);
            var trailCoreColor = ApplyBeamBrightness(bolt.CoreColor, bolt.TrailBrightness);
            var trailOuterColor = ApplyBeamBrightness(bolt.OuterColor, bolt.TrailBrightness);
            var secondaryCoreColor = ApplyBeamBrightness(bolt.SecCoreColor, bolt.TrailBrightness);
            var secondaryOuterColor = ApplyBeamBrightness(bolt.SecOuterColor, bolt.TrailBrightness);
            // Quad Center
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p, headCoreColor, mid);
            // Quad TL
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p + (up * hRad) - (right * hRad), headOuterColor, tl);
            // Quad TR
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p + (up * hRad) + (right * hRad), headOuterColor, tr);
            // Quad BL
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p - (up * hRad) - (right * hRad), headOuterColor, bl);
            // Quad BR
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p - (up * hRad) + (right * hRad), headOuterColor, br);
            // Tip and trail
            CoordsFromTexture(bolt.TrailTexture!, out tl, out tr, out bl, out br, out mid);
            // Mid-Mid
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p, trailCoreColor, bl);
            // Mid-Top
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p + (up * cRad), trailOuterColor, br);
            // Mid-Bottom
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p - (up * cRad), trailOuterColor, br);
            // Mid-Left
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p -(right * cRad), trailOuterColor, br);
            // Mid-Right
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p + (right * cRad), trailOuterColor, br);

            // sec
            var p2 = p - (normal * coreLen);
            // Sec-Mid
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p2, secondaryCoreColor, bl);
            // Sec-Top
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p2 + (up * secRad), secondaryOuterColor, br);
            // Sec-Bottom
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p2 - (up * secRad), secondaryOuterColor, br);
            // Sec-Left
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p2 -(right * secRad), secondaryOuterColor, br);
            // Sec-Right
            verticesBolt[vertexIndex++] = new VertexPositionColorTexture(p2 + (right * secRad), secondaryOuterColor, br);

            // Tip
            verticesBolt[vertexIndex++] =
                new VertexPositionColorTexture(p + (normal * bolt.TipLength),
                    ApplyBeamBrightness(bolt.TipColor, bolt.HeadBrightness), tr);
            // Trail
            verticesBolt[vertexIndex++] =
                new VertexPositionColorTexture(p - (normal * tailLength),
                    ApplyBeamBrightness(bolt.TailColor, bolt.TrailBrightness), tr);
            CommitBeamSlot(boltPriorities, boltPriorityHeap, boltCount, slot, priority);
            if (isNew) boltCount++;
            vertexCountBolt = boltCount * 17;
        }
        public void AddBeamSpear(Vector3 p, Vector3 normal, BeamSpear spear, float maxTrailLen)
        {
            if(!begun) throw new InvalidOperationException();
            var tailLength = Math.Min(maxTrailLen, spear.TailLength);
            var radialRadius = Math.Max(Math.Abs(spear.HeadWidth), Math.Abs(spear.CoreWidth)) * 0.5f;
            var priority = CalculateBeamPriority(p, normal, tailLength, spear.TipLength, radialRadius);
            var slot = SelectBeamSlot(spearPriorities, spearPriorityHeap, spearCount, priority);
            if (slot < 0) return;
            var isNew = spearCount < MAX_BEAMS;
            var vertexIndex = slot * 12;

            // Head
            CoordsFromTexture(spear.HeadTexture!, out var tl, out var tr, out var bl, out var br, out var mid);
            GetBeamBasis(normal, out normal, out var right, out var up);
            var hRad = spear.HeadWidth / 2;
            var cRad = spear.CoreWidth / 2;
            var headCoreColor = ApplyBeamBrightness(spear.CoreColor, spear.HeadBrightness);
            var headOuterColor = ApplyBeamBrightness(spear.OuterColor, spear.HeadBrightness);
            var trailCoreColor = ApplyBeamBrightness(spear.CoreColor, spear.TrailBrightness);
            var trailOuterColor = ApplyBeamBrightness(spear.OuterColor, spear.TrailBrightness);
            // Quad Center
            verticesSpear[vertexIndex++] = new VertexPositionColorTexture(p, headCoreColor, mid);
            // Quad TL
            verticesSpear[vertexIndex++] = new VertexPositionColorTexture(p + (up * hRad) - (right * hRad), headOuterColor, tl);
            // Quad TR
            verticesSpear[vertexIndex++] = new VertexPositionColorTexture(p + (up * hRad) + (right * hRad), headOuterColor, tr);
            // Quad BL
            verticesSpear[vertexIndex++] = new VertexPositionColorTexture(p - (up * hRad) - (right * hRad), headOuterColor, bl);
            // Quad BR
            verticesSpear[vertexIndex++] = new VertexPositionColorTexture(p - (up * hRad) + (right * hRad), headOuterColor, br);
            // Tip and trail
            CoordsFromTexture(spear.TrailTexture!, out tl, out tr, out bl, out br, out mid);
            // Mid-Top
            verticesSpear[vertexIndex++] = new VertexPositionColorTexture(p + (up * cRad), trailOuterColor, br);
            // Mid-Bottom
            verticesSpear[vertexIndex++] = new VertexPositionColorTexture(p - (up * cRad), trailOuterColor, br);
            // Mid-Left
            verticesSpear[vertexIndex++] = new VertexPositionColorTexture(p -(right * cRad), trailOuterColor, br);
            // Mid-Right
            verticesSpear[vertexIndex++] = new VertexPositionColorTexture(p + (right * cRad), trailOuterColor, br);
            // Mid-Mid
            verticesSpear[vertexIndex++] = new VertexPositionColorTexture(p, trailCoreColor, bl);
            // Tip
            verticesSpear[vertexIndex++] =
                new VertexPositionColorTexture(p + (normal * spear.TipLength),
                    ApplyBeamBrightness(spear.TipColor, spear.HeadBrightness), tr);
            // Trail
            verticesSpear[vertexIndex++] =
                new VertexPositionColorTexture(p - (normal * tailLength),
                    ApplyBeamBrightness(spear.TailColor, spear.TrailBrightness), tr);
            CommitBeamSlot(spearPriorities, spearPriorityHeap, spearCount, slot, priority);
            if (isNew) spearCount++;
            vertexCountSpear = spearCount * 12;
        }

        internal static void GetBeamBasis(Vector3 direction, out Vector3 normalized,
            out Vector3 right, out Vector3 up)
        {
            var lengthSquared = direction.LengthSquared();
            normalized = lengthSquared > 1e-12f && float.IsFinite(lengthSquared)
                ? direction / MathF.Sqrt(lengthSquared)
                : Vector3.UnitZ;

            // Choose an axis that is not parallel to the beam. The fixed Y axis
            // collapses the cross section for beams traveling along +/-Y.
            var reference = MathF.Abs(normalized.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitX;
            right = Vector3.Cross(normalized, reference);
            right = Vector3.Normalize(right);
            up = Vector3.Normalize(Vector3.Cross(right, normalized));
        }

        internal static Color4 ApplyBeamBrightness(Color4 color, float brightness)
        {
            color.A *= float.IsFinite(brightness) ? Math.Clamp(brightness, 0f, 1f) : 0f;
            return color;
        }

        private static void CoordsFromTexture(string tex, out Vector2 tl, out Vector2 tr, out Vector2 bl, out Vector2 br, out Vector2 mid)
        {
            switch (tex)
            {
                case "ball":
                    tl = new Vector2(0.5f, 0.5f);
                    tr = new Vector2(1, 0.5f);
                    bl = new Vector2(0.5f, 0f);
                    br = new Vector2(1f, 0f);
                    mid = new Vector2(0.75f, 0.25f);
                    break;
                case "star":
                    tl = new Vector2(0.5f, 1f);
                    tr = new Vector2(1f, 1f);
                    bl = new Vector2(0.5f, 0.5f);
                    br = new Vector2(1f, 0.5f);
                    mid = new Vector2(0.75f, 0.75f);
                    break;
                case "wide":
                    tl = new Vector2(0f, 1f);
                    tr = new Vector2(0.25f, 1f);
                    bl = new Vector2(0f, 0.5f);
                    br = new Vector2(0.25f, 0.45f);
                    mid = new Vector2(0.125f, 0.25f);
                    break;
                case "thin":
                    tl =new Vector2(0f, 0.55f);
                    tr = new Vector2(0.25f, 0.55f);
                    bl = new Vector2(0, 0f);
                    br = new Vector2(0.25f, 0f);
                    mid = new Vector2(0.125f, 0.75f);
                    break;
                default:
                    throw new Exception("bad texture");
            }
        }
    }
}
