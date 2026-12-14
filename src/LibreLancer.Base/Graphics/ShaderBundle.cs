using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace LibreLancer.Graphics;

public sealed class ShaderBundle : IDisposable
{
    public uint FeatureMask { get; private set; }

    private Shader[] shaders;
    private readonly List<Shader> owned = new();
    private bool disposed;

    public Shader Get<T>(T flags) where T : unmanaged, Enum =>
        Get(Unsafe.As<T, uint>(ref flags));

    public Shader Get(uint flags)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var shader = shaders[(int)(flags & FeatureMask)];
        shader.ThrowIfDisposed();
        return shader;
    }

    public void Dispose()
    {
        if (disposed) return;
        foreach (var shader in owned) shader.Dispose();
        disposed = true;
    }

    private ShaderBundle(RenderContext context, BytecodesBundle bundle, string? bundleName)
    {
        shaders = new Shader[bundle.FeatureMask == 0 ? 1 : (bundle.FeatureMask + 1)];
        FeatureMask = bundle.FeatureMask;
        try {
            for (int i = 0; i < bundle.ShaderCount; i++) {
                var index = (int)bundle.GetFeatures(i);
                if (index < 0 || index >= shaders.Length || shaders[index] != null)
                    throw new InvalidDataException("Invalid or duplicate shader features");
                var shader = new Shader(context, bundle.GetShader(i));
                shader.Backing.SetDebugName($"{bundleName ?? "stream"}[{index}]");
                owned.Add(shader);
                shaders[index] = shader;
            }
        } catch {
            foreach (var shader in owned) shader.Dispose();
            throw;
        }
    }

    public static ShaderBundle FromResource<T>(RenderContext context, string resourceName)
    {
        using var stream = typeof(T).Assembly.GetManifestResourceStream(resourceName) ?? throw new FileNotFoundException(resourceName);
        return new ShaderBundle(context, BytecodesBundle.FromStream(stream), resourceName);
    }

    public static ShaderBundle FromStream(RenderContext context, Stream stream) =>
        new(context, BytecodesBundle.FromStream(stream), null);
}
