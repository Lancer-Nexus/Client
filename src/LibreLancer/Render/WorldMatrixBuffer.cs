// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace LibreLancer.Render
{
    public unsafe class WorldMatrixBuffer : IDisposable
    {
        private int MaxMatrices = 131_000; // approx 8MiB
        private uint ticks;
        private uint currentIndex = 0;
        private NativeBuffer bufferMemory;
        public void Reset()
        {
            ticks++;
            currentIndex = 2;
        }
        public WorldMatrixBuffer()
        {
            bufferMemory = UnsafeHelpers.Allocate(MaxMatrices * 64);
            buffer = (Matrix4x4*)(IntPtr)bufferMemory;
            buffer[0] = Matrix4x4.Identity;
            buffer[1] = Matrix4x4.Identity;
            ticks = (uint)Environment.TickCount64;
            Reset();
            identity.Source = buffer;
            identity.ID = UInt64.MaxValue;
        }

        private WorldMatrixHandle identity;
        public WorldMatrixHandle Identity => identity;
        private Matrix4x4* buffer;
        public WorldMatrixHandle SubmitMatrix(ref Matrix4x4 world)
        {
            if (currentIndex + 2 >= MaxMatrices) {
                throw new Exception("Too many draws this frame");
            }
            var id = (ulong) ((ulong) ticks << 32 | (ulong) currentIndex);
            var idx = currentIndex;
            buffer[currentIndex++] = world;
            buffer[currentIndex++] = CreateNormalMatrix(world);
            return new WorldMatrixHandle()
            {
                Source = &buffer[idx],
                ID = id
            };
        }

        internal static Matrix4x4 CreateNormalMatrix(Matrix4x4 world)
        {
            Matrix4x4.Invert(world, out var normal);
            var normalMatrix = Matrix4x4.Transpose(normal);
            // M44 is unused by direction transforms (w=0); carry the orientation
            // sign there so tangent-space handedness survives mirrored objects.
            normalMatrix.M44 = CalculateTangentHandedness(world);
            return normalMatrix;
        }

        internal static float CalculateTangentHandedness(Matrix4x4 world)
        {
            var determinant = world.GetDeterminant();
            return float.IsFinite(determinant) && determinant < 0 ? -1.0f : 1.0f;
        }
        public void Dispose()
        {
           bufferMemory.Dispose();
        }
    }
    public unsafe struct WorldMatrixHandle
    {
        public Matrix4x4* Source;
        public ulong ID;
        public bool IsMirrored => Source != null && Source[1].M44 < 0;
    }
}
