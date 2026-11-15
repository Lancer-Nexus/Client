using System;
using System.IO;
using System.Collections.Generic;
using System.Threading;

namespace LibreLancer.Resources;

/// <summary>One material's CPU texture leases; no GPU resources or MAT replacement.</summary>
public sealed class SurfaceMaterialImages : IDisposable
{
    private int disposed;
    public SurfaceImageLease? Normal { get; }
    public SurfaceImageLease? Roughness { get; }
    public SurfaceImageLease? Metallic { get; }
    private SurfaceMaterialImages(SurfaceImageLease? normal, SurfaceImageLease? roughness, SurfaceImageLease? metallic)
    { Normal = normal; Roughness = roughness; Metallic = metallic; }

    public static SurfaceMaterialImages? TryAcquire(SurfaceImageCache cache, SurfaceMaterialBinding binding)
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(binding);
        var acquired = new List<SurfaceImageLease>();
        SurfaceImageLease? Get(SurfaceTextureReference? reference) {
            if (reference == null) return null;
            var lease = cache.TryAcquire(reference);
            if (lease == null) throw new BudgetUnavailableException();
            acquired.Add(lease);
            return lease;
        }
        try {
            return new(Get(binding.Normal), Get(binding.RoughnessMap), Get(binding.MetallicMap));
        } catch (BudgetUnavailableException) {
            foreach (var lease in acquired) lease.Dispose();
            return null;
        } catch {
            foreach (var lease in acquired) lease.Dispose();
            throw;
        }
    }
    private sealed class BudgetUnavailableException : Exception;
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        Normal?.Dispose(); Roughness?.Dispose(); Metallic?.Dispose();
    }
}
