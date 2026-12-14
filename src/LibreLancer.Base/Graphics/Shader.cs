// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.IO;
using System.Numerics;
using System.Threading;
using LibreLancer.Graphics.Backends;

namespace LibreLancer.Graphics;

public class Shader : IDisposable
{
    private static int _shaderCount = 0;

    public static int TotalShaders => _shaderCount;

    internal readonly IShader Backing = null!;
    private readonly RenderContext owner = null!;
    public bool IsDisposed { get; private set; }
    internal void ThrowIfDisposed() { ObjectDisposedException.ThrowIf(IsDisposed, this); owner.CheckShaderThread(); }
    public Shader(RenderContext context, ReadOnlySpan<byte> program)
    {
        context.CheckShaderCreation();
        owner = context;
        Backing = context.Backend.CreateShader(program);
        context.RegisterShader(this);
        Interlocked.Increment(ref _shaderCount);
    }

    private Shader()
    {
    }

    public void Dispose()
    {
        if (IsDisposed) return;
        owner.CheckShaderThread();
        Backing.Dispose();
        IsDisposed = true;
        owner.UnregisterShader(this);
        Interlocked.Decrement(ref _shaderCount);
    }

    public bool HasUniformBlock(int index) { ThrowIfDisposed(); return Backing.HasUniformBlock(index); }

    public ref ulong UniformBlockTag(int index)
    {
        ThrowIfDisposed();
        return ref Backing.UniformBlockTag(index);
    }

    public void SetUniformBlock<T>(int index, ref T data, bool forceUpdate = false, int forceSize = -1) where T : unmanaged { ThrowIfDisposed(); Backing.SetUniformBlock(index, ref data, forceUpdate, forceSize); }
}
