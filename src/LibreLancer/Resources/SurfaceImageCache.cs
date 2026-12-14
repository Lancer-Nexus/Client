using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using LibreLancer.Data.IO;

namespace LibreLancer.Resources;

public sealed record SurfaceImageCacheStats(long ResidentBytes, long PinnedBytes, int Entries, int ActiveLeases);

/// <summary>CPU DDS payload cache. GPU residency and frame-fenced retirement are managed separately.</summary>
public sealed class SurfaceImageCache : IDisposable
{
    public const long DefaultBudgetBytes = 64 * 1024 * 1024;
    private sealed class Entry(ImageResource image)
    {
        public readonly ImageResource Image = image;
        public int References;
        public LinkedListNode<string> Node = null!;
    }
    private readonly object sync = new();
    private readonly Dictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<string> order = new();
    private readonly Func<SurfaceTextureReference, int, ImageResource> loader;
    private readonly long budget;
    private long bytes;
    private bool disposed;

    public SurfaceImageCache(FileSystem vfs, long budgetBytes = DefaultBudgetBytes)
        : this(budgetBytes, (reference, limit) => SurfaceTextureReader.Read(vfs, reference, limit))
    {
        ArgumentNullException.ThrowIfNull(vfs);
    }

    /// <summary>The loader must respect its payload limit; calls are serialized by this cache.</summary>
    public SurfaceImageCache(long budgetBytes, Func<SurfaceTextureReference, int, ImageResource> loader)
    {
        if (budgetBytes < 128 || budgetBytes > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        this.loader = loader ?? throw new ArgumentNullException(nameof(loader));
        budget = budgetBytes;
    }

    public SurfaceImageCacheStats Stats
    {
        get {
            lock (sync) {
                long pinned = 0; int leases = 0;
                foreach (var entry in entries.Values) {
                    leases += entry.References;
                    if (entry.References > 0) pinned += entry.Image.Data.LongLength;
                }
                return new(bytes, pinned, entries.Count, leases);
            }
        }
    }

    /// <summary>Acquires an already resident CPU image without invoking the loader.</summary>
    public SurfaceImageLease? TryAcquireResident(SurfaceTextureReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference.File);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference.Node);
        if (reference.File.Contains('\0') || reference.Node.Contains('\0')) throw new ArgumentException("Invalid Surface key");
        var key = reference.File.Replace('\\', '/') + "\0" + reference.Node;
        lock (sync) {
            ObjectDisposedException.ThrowIf(disposed, this);
            return entries.TryGetValue(key, out var existing) ? Pin(existing) : null;
        }
    }

    /// <summary>Null means pinned entries leave insufficient space. Loading errors propagate.</summary>
    public SurfaceImageLease? TryAcquire(SurfaceTextureReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference.File);
        ArgumentException.ThrowIfNullOrWhiteSpace(reference.Node);
        // Library aliases share storage; identical node names in different files do not.
        if (reference.File.Contains('\0') || reference.Node.Contains('\0')) throw new ArgumentException("Invalid Surface key");
        var key = reference.File.Replace('\\', '/') + "\0" + reference.Node;
        lock (sync) {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (entries.TryGetValue(key, out var existing)) return Pin(existing);
            long pinned = 0;
            foreach (var entry in entries.Values)
                if (entry.References > 0) pinned += entry.Image.Data.LongLength;
            var available = budget - pinned;
            if (available < 128) return null;
            var limit = (int)Math.Min(SurfaceTextureReader.DefaultMaxTextureBytes, available);
            var image = loader(reference, limit);
            if (image == null || image.Type != ImageType.DDS || image.Data == null || image.Data.Length < 128)
                throw new InvalidDataException("Invalid Surface image returned by loader");
            if (image.Data.LongLength > limit) return null;
            while (bytes + image.Data.LongLength > budget) {
                var node = order.First;
                while (node != null && entries[node.Value].References != 0) node = node.Next;
                if (node == null) return null;
                Remove(entries[node.Value]);
            }
            var added = new Entry(image) { Node = order.AddLast(key) };
            entries.Add(key, added); bytes += image.Data.LongLength;
            return Pin(added);
        }
    }

    private SurfaceImageLease Pin(Entry entry)
    {
        entry.References++;
        order.Remove(entry.Node); order.AddLast(entry.Node);
        return new(entry.Image, () => {
            lock (sync) {
                entry.References--;
                if (disposed && entry.References == 0) Remove(entry);
            }
        });
    }

    private void Remove(Entry entry)
    {
        entries.Remove(entry.Node.Value); order.Remove(entry.Node);
        bytes -= entry.Image.Data.LongLength;
    }

    public void ClearUnused()
    {
        lock (sync) {
            var node = order.First;
            while (node != null) {
                var next = node.Next;
                if (entries[node.Value].References == 0) Remove(entries[node.Value]);
                node = next;
            }
        }
    }

    public void Dispose()
    {
        lock (sync) {
            if (disposed) return;
            disposed = true;
            ClearUnused(); // Active leases stay valid and charged until their last release.
        }
    }
}

/// <summary>Borrowed DDS data; callers must not modify it or retain it beyond the lease.</summary>
public sealed class SurfaceImageLease : IDisposable
{
    private ImageResource? image;
    private readonly Action release;
    internal SurfaceImageLease(ImageResource image, Action release) { this.image = image; this.release = release; }
    public ImageResource Image => Volatile.Read(ref image) ?? throw new ObjectDisposedException(nameof(SurfaceImageLease));
    public void Dispose() { if (Interlocked.Exchange(ref image, null) != null) release(); }
}
