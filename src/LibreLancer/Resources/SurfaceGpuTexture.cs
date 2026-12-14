using System;
using System.Buffers.Binary;
using System.IO;
using LibreLancer.Graphics;

namespace LibreLancer.Resources;

/// <summary>One explicitly owned GPU upload. Dispose on the render thread before native context shutdown.</summary>
public sealed class SurfaceGpuTexture : IDisposable, ISurfaceGpuTexture
{
    private readonly IRenderWindow window;
    private readonly Texture texture;
    private bool disposed;
    private bool retired;
    public bool IsDisposed => disposed;
    public bool IsRetired => retired;
    public long GpuPayloadBytes { get; }
    public Texture Texture
    {
        get {
            ObjectDisposedException.ThrowIf(disposed || retired, this);
            CheckThread(window);
            return texture;
        }
    }
    private SurfaceGpuTexture(IRenderWindow window, Texture texture, long bytes)
    { this.window = window; this.texture = texture; GpuPayloadBytes = bytes; }

    /// <summary>Logical GPU payload bytes, including BC blocks and RGB24 expansion; excludes driver overhead.</summary>
    public static long EstimateGpuPayloadBytes(ImageResource image)
        => EstimateGpuPayloadBytes(image, supportsS3tc: true, supportsRgtc: true);

    /// <summary>Logical texture residency for the selected device compression support.</summary>
    internal static long EstimateGpuPayloadBytes(ImageResource image, RenderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return EstimateGpuPayloadBytes(image, context.HasFeature(GraphicsFeature.S3TC),
            context.HasFeature(GraphicsFeature.RGTC));
    }

    internal static long EstimateGpuPayloadBytes(ImageResource image, bool supportsS3tc, bool supportsRgtc)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Type != ImageType.DDS || image.Data == null || image.Data.Length < 128)
            throw new InvalidDataException("Surface upload requires a DDS image");
        var data = image.Data;
        int Value(int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
        SurfaceTextureReader.ValidateDds(data, (Value(112) & 0x200) != 0);
        var declaredMips = Math.Max(1, Value(28));
        var loaderUsesMips = (Value(8) & 0x20000) != 0 || (Value(108) & 0x400000) != 0;
        if ((loaderUsesMips && Value(28) < 1) || (!loaderUsesMips && declaredMips > 1))
            throw new InvalidDataException("Surface DDS mip flags do not match the declared chain");
        var isFourCc = (Value(80) & 4) != 0;
        if (isFourCc)
        {
            var fourCc = Value(84);
            var requiresExpansion = fourCc switch
            {
                0x31545844 or 0x33545844 or 0x35545844 => !supportsS3tc,
                0x31495441 or 0x32495441 => !supportsRgtc,
                _ => throw new InvalidDataException("Unsupported Surface DDS compression")
            };
            if (requiresExpansion)
            {
                var width = Value(16);
                var height = Value(12);
                var mips = Math.Max(1, Value(28));
                var faces = (Value(112) & 0x200) != 0 ? 6 : 1;
                long expanded = 0;
                for (var mip = 0; mip < mips; mip++)
                {
                    expanded = checked(expanded + (long)width * height * 4 * faces);
                    width = Math.Max(1, width / 2);
                    height = Math.Max(1, height / 2);
                }
                return expanded;
            }
        }
        var bytes = (long)data.Length - 128;
        return !isFourCc && Value(88) == 24 ? bytes / 3 * 4 : bytes;
    }

    /// <summary>Null means insufficient per-upload budget. The caller retains the CPU lease.</summary>
    public static SurfaceGpuTexture? TryUpload(IRenderWindow window, SurfaceImageLease image, long maxGpuBytes)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(image);
        if (maxGpuBytes < 0) throw new ArgumentOutOfRangeException(nameof(maxGpuBytes));
        CheckThread(window);
        var resource = image.Image;
        // Reject obviously over-budget textures without even resolving the
        // render context. A later capability-aware estimate may be larger
        // when compressed input needs CPU expansion.
        if (EstimateGpuPayloadBytes(resource) > maxGpuBytes) return null;
        var context = window.RenderContext;
        var bytes = EstimateGpuPayloadBytes(resource, context);
        if (bytes > maxGpuBytes) return null;
        using var stream = new MemoryStream(resource.Data, writable: false);
        var texture = ImageLib.DDS.FromStream(context, stream);
        return new(window, texture, bytes);
    }

    private static void CheckThread(IRenderWindow window)
    {
        if (!window.IsUiThread()) throw new InvalidOperationException("Surface GPU uploads and release require the render thread");
    }
    public void RetireAfterFrame() => RetireAfterFrame(static () => { });

    void ISurfaceGpuTexture.RetireAfterFrame(Action afterRelease) => RetireAfterFrame(afterRelease);

    private void RetireAfterFrame(Action afterRelease)
    {
        ArgumentNullException.ThrowIfNull(afterRelease);
        if (disposed || retired) { if (disposed) afterRelease(); return; }
        CheckThread(window);
        window.RenderContext.RetireAfterFrame(() => { ReleaseTexture(); afterRelease(); });
        retired = true;
    }
    public void Dispose()
    {
        if (disposed || retired) return;
        ReleaseTexture();
    }
    private void ReleaseTexture()
    {
        if (disposed) return;
        CheckThread(window);
        texture.Dispose();
        disposed = true;
    }
}
