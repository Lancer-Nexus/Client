using System;
using System.Collections.Generic;
using LibreLancer.Graphics;

namespace LibreLancer.Resources;

public sealed record SurfaceGpuTextureCacheStats(long ResidentBytes, long RetiringBytes, int Entries, int ActiveLeases);

/// <summary>A shared logical GPU residency budget. Acquisitions and texture access are render-thread-only.</summary>
public sealed class SurfaceGpuTextureCache : IDisposable
{
    public const long DefaultBudgetBytes = 256L * 1024 * 1024;
    private sealed class Entry(SurfaceTextureReference reference, ISurfaceGpuTexture texture, string key)
    {
        public readonly SurfaceTextureReference Reference = reference;
        public readonly ISurfaceGpuTexture Texture = texture;
        public readonly string Key = key;
        public int Leases;
        public bool Retiring;
        public long Bytes => Texture.GpuPayloadBytes;
    }
    private readonly object sync = new();
    private readonly Dictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<Entry> lru = new();
    private readonly Dictionary<Entry, LinkedListNode<Entry>> nodes = new();
    private readonly Func<SurfaceTextureReference, SurfaceImageLease, long, ISurfaceGpuTexture?> upload;
    private readonly Func<bool> isRenderThread;
    private readonly long budget;
    private long residentBytes;
    private bool disposed;

    public SurfaceGpuTextureCache(IRenderWindow window, long budgetBytes = DefaultBudgetBytes)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (budgetBytes < 128) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        budget = budgetBytes; isRenderThread = () => window.IsUiThread();
        upload = (_, image, remaining) => SurfaceGpuTexture.TryUpload(window, image, remaining);
    }

    internal SurfaceGpuTextureCache(long budgetBytes, Func<SurfaceTextureReference, SurfaceImageLease, long, ISurfaceGpuTexture?> upload, Func<bool> isRenderThread)
    {
        if (budgetBytes < 128) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        budget = budgetBytes; this.upload = upload ?? throw new ArgumentNullException(nameof(upload));
        this.isRenderThread = isRenderThread ?? throw new ArgumentNullException(nameof(isRenderThread));
    }

    public SurfaceGpuTextureCacheStats Stats
    {
        get { lock (sync) { int leases = 0; long retiring = 0; foreach (var e in nodes.Keys) { leases += e.Leases; if (e.Retiring) retiring += e.Bytes; } return new(residentBytes, retiring, nodes.Count, leases); } }
    }

    /// <summary>Acquires a resident entry without loading or uploading an image.</summary>
    public SurfaceGpuTextureLease? TryAcquireResident(SurfaceTextureReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (!isRenderThread()) throw new InvalidOperationException("Surface GPU cache access requires the render thread");
        var key = CanonicalKey(reference);
        lock (sync) {
            ObjectDisposedException.ThrowIf(disposed, this);
            return entries.TryGetValue(key, out var entry) ? Pin(entry) : null;
        }
    }

    /// <summary>Uploads a previously CPU-loaded lease. The caller retains ownership of the CPU lease.</summary>
    public SurfaceGpuTextureLease? TryAcquire(SurfaceTextureReference reference, SurfaceImageLease cpuImage)
    {
        ArgumentNullException.ThrowIfNull(reference); ArgumentNullException.ThrowIfNull(cpuImage);
        if (!isRenderThread()) throw new InvalidOperationException("Surface GPU cache access requires the render thread");
        var key = CanonicalKey(reference);
        lock (sync) {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (entries.TryGetValue(key, out var found)) return Pin(found);
            var estimate = SurfaceGpuTexture.EstimateGpuPayloadBytes(cpuImage.Image);
            if (estimate > budget) return null;
            while (residentBytes > budget - estimate) {
                var victim = FindUnused();
                if (victim == null) return null;
                Retire(victim);
            }
            var texture = upload(reference, cpuImage, budget - residentBytes);
            if (texture == null) return null;
            if (texture.GpuPayloadBytes <= 0 || texture.GpuPayloadBytes > budget - residentBytes) { texture.Dispose(); return null; }
            var entry = new Entry(reference, texture, key);
            entries.Add(key, entry); residentBytes += entry.Bytes;
            nodes.Add(entry, lru.AddLast(entry));
            return Pin(entry);
        }
    }

    /// <summary>Retires every currently unleased entry. Residency remains charged until each fence completes.</summary>
    public void ClearUnused()
    {
        if (!isRenderThread()) throw new InvalidOperationException("Surface GPU cache access requires the render thread");
        lock (sync) {
            ObjectDisposedException.ThrowIf(disposed, this);
            foreach (var entry in new List<Entry>(entries.Values))
                if (entry.Leases == 0) Retire(entry);
        }
    }

    private Entry? FindUnused()
    {
        for (var n = lru.First; n != null; n = n.Next) if (!n.Value.Retiring && n.Value.Leases == 0) return n.Value;
        return null;
    }

    private SurfaceGpuTextureLease Pin(Entry entry)
    {
        entry.Leases++; var node = nodes[entry]; lru.Remove(node); lru.AddLast(node);
        return new SurfaceGpuTextureLease(entry.Texture, () => Release(entry));
    }

    private void Release(Entry entry)
    {
        lock (sync) { if (entry.Leases <= 0) throw new InvalidOperationException("GPU texture lease underflow"); entry.Leases--; }
    }

    private void Retire(Entry entry)
    {
        if (entry.Retiring) return;
        entry.Retiring = true; entries.Remove(entry.Key);
        try { entry.Texture.RetireAfterFrame(() => { lock (sync) { if (!nodes.Remove(entry, out var node)) return; lru.Remove(node); residentBytes -= entry.Bytes; } }); }
        catch { entry.Retiring = false; if (!entries.TryAdd(entry.Key, entry)) throw; throw; }
    }

    private static string CanonicalKey(SurfaceTextureReference reference)
    {
        if (string.IsNullOrWhiteSpace(reference.File) || string.IsNullOrWhiteSpace(reference.Node) || reference.File.Contains('\0') || reference.Node.Contains('\0')) throw new ArgumentException("Invalid Surface texture reference", nameof(reference));
        return reference.File.Replace('\\', '/') + "\0" + reference.Node;
    }

    public void Dispose()
    {
        lock (sync) {
            if (disposed) return;
            if (!isRenderThread()) throw new InvalidOperationException("Surface GPU cache disposal requires the render thread");
            disposed = true;
            foreach (var entry in new List<Entry>(entries.Values)) Retire(entry);
            entries.Clear();
        }
    }
}

internal interface ISurfaceGpuTexture : IDisposable
{
    Texture Texture { get; }
    long GpuPayloadBytes { get; }
    void RetireAfterFrame(Action afterRelease);
}

public sealed class SurfaceGpuTextureLease : IDisposable
{
    private ISurfaceGpuTexture? texture; private Action? release;
    internal SurfaceGpuTextureLease(ISurfaceGpuTexture texture, Action release) { this.texture = texture; this.release = release; }
    public Texture Texture => texture?.Texture ?? throw new ObjectDisposedException(nameof(SurfaceGpuTextureLease));
    public void Dispose() { var old = System.Threading.Interlocked.Exchange(ref texture, null); if (old == null) return; System.Threading.Interlocked.Exchange(ref release, null)?.Invoke(); }
}
