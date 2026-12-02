// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using LibreLancer.Data;
using LibreLancer.Data.IO;
using LibreLancer.Data.Schema;
using LibreLancer.Fx;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Primitives;
using LibreLancer.Physics;
using LibreLancer.Render;
using LibreLancer.Sur;
using LibreLancer.Utf.Mat;
using LibreLancer.Utf.Dfm;
using LibreLancer.Utf.Vms;

namespace LibreLancer.Resources;

// TODO: Allow for disposing and all that Jazz
public abstract class ResourceManager
{
    private SurfaceMapsIni surfaceMaps = new();
    private readonly HashSet<string> unavailableSurfaceCubeMaps = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> unavailableSurfaceIrradianceMaps = new(StringComparer.OrdinalIgnoreCase);
    public SurfaceMapsIni SurfaceMaps
    {
        get => surfaceMaps;
        set
        {
            surfaceMaps = value ?? new SurfaceMapsIni();
            unavailableSurfaceCubeMaps.Clear();
            unavailableSurfaceIrradianceMaps.Clear();
        }
    }
    public bool SurfaceNormalMapsEnabled { get; set; }
    public bool SurfacePbrMapsEnabled { get; set; }
    public bool PbrEnvironmentMapsEnabled { get; set; }
    public bool LegacyEnvironmentMapsEnabled { get; set; } = true;
    public bool PbrDiffuseIblEnabled { get; set; } = true;
    public bool SurfaceGeneratedTangentsEnabled { get; set; } = true;

    /// <summary>Allocates supplementary runtime tangent geometry, or returns null when its budget is full.</summary>
    public virtual VertexResource? TryAllocateGeneratedTangentVertices(FVFVertex format, byte[] vertices, ushort[] indices) =>
        AllocateVertices(format, vertices, indices);

    /// <summary>Releases runtime tangent geometry allocated through TryAllocateGeneratedTangentVertices.</summary>
    public virtual void ReleaseGeneratedTangentVertices(VertexResource resource) => resource.Dispose();

    /// <summary>Releases resident generated tangent meshes after their renderer feature is disabled.</summary>
    public virtual void ClearGeneratedTangentResources() { }

    /// <summary>Allocates non-indexed skinned tangents within the shared generated-geometry budget.</summary>
    public virtual DfmTangentBuffer? TryAllocateDfmTangentVertices(DfmTangentVertex[] vertices) => null;

    public SurfaceImageCache SurfaceImages { get; }
    public SurfaceGpuTextureCache? SurfaceGpuTextures { get; protected set; }

    /// <summary>Demand-driven CPU acquisition; unavailable maps preserve the original MAT.</summary>
    public SurfaceMaterialImages? TryAcquireSurfaceImages(Material material)
    {
        ArgumentNullException.ThrowIfNull(material);
        if (material.SurfaceBinding == null) return null;
        try {
            return SurfaceMaterialImages.TryAcquire(SurfaceImages, material.SurfaceBinding);
        } catch (Exception ex) when (ex is IOException or InvalidDataException or KeyNotFoundException or NotSupportedException) {
            FLLog.Warning("Surface", $"Unable to load supplemental textures for {material.Name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Resolves an archetype environment cube, loading catalog assets on demand.</summary>
    public TextureCube? ResolveEnvironmentCube(string? nickname, out float strength)
        => ResolveEnvironmentCube(nickname, out strength, out _);

    /// <summary>Resolves an environment cube and reports whether its mip chain uses GGX prefiltering.</summary>
    public TextureCube? ResolveEnvironmentCube(string? nickname, out float strength, out bool prefiltered)
    {
        strength = 1.0f;
        prefiltered = false;
        if (string.IsNullOrWhiteSpace(nickname)) return null;

        if (!SurfaceMaps.TryResolveCubeMap(nickname, out var catalogEntry) || catalogEntry == null)
            return FindTexture(nickname) as TextureCube;

        strength = catalogEntry.Strength;
        prefiltered = catalogEntry.Prefiltered;
        if (FindTexture(nickname) is TextureCube existing)
            return existing;
        if (!unavailableSurfaceCubeMaps.Add(nickname))
            return null;

        try
        {
            LoadResourceFile(catalogEntry.File);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or ArgumentException or FileException)
        {
            FLLog.Warning("Surface", $"Unable to load CubeMap {nickname} from {catalogEntry.File}: {error.Message}");
            return null;
        }

        if (FindTexture(nickname) is TextureCube loaded)
            return loaded;

        FLLog.Warning("Surface", $"CubeMap {nickname} from {catalogEntry.File} did not resolve to a TextureCube");
        return null;
    }

    /// <summary>Resolves an optional preconvolved diffuse irradiance cube from Surface metadata.</summary>
    public TextureCube? ResolveEnvironmentIrradiance(string? nickname)
    {
        if (string.IsNullOrWhiteSpace(nickname) ||
            !SurfaceMaps.TryResolveCubeMap(nickname, out var catalogEntry) ||
            string.IsNullOrWhiteSpace(catalogEntry?.IrradianceFile)) return null;

        var normalized = catalogEntry.IrradianceFile.Replace('\\', '/');
        var assetNickname = Path.GetFileNameWithoutExtension(normalized);
        if (FindTexture(assetNickname) is TextureCube existing) return existing;
        var unavailableKey = nickname + "|" + assetNickname;
        if (!unavailableSurfaceIrradianceMaps.Add(unavailableKey)) return null;
        try
        {
            LoadResourceFile(catalogEntry.IrradianceFile);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or ArgumentException or FileException)
        {
            FLLog.Warning("Surface", $"Unable to load irradiance CubeMap {assetNickname} from {catalogEntry.IrradianceFile}: {error.Message}");
            return null;
        }

        if (FindTexture(assetNickname) is TextureCube loaded) return loaded;
        FLLog.Warning("Surface", $"Irradiance CubeMap {assetNickname} from {catalogEntry.IrradianceFile} did not resolve to a TextureCube");
        return null;
    }

    private Dictionary<string, RuntimeSurFile> surs = new(StringComparer.OrdinalIgnoreCase);

    public abstract VertexResource AllocateVertices(FVFVertex format, byte[] vertices, ushort[] indices);
    public abstract QuadSphere GetQuadSphere(int slices);
    public abstract OpenCylinder GetOpenCylinder(int slices);
    public abstract Dictionary<string, Texture?> TextureDictionary { get; }
    public abstract Dictionary<uint, Material?> MaterialDictionary { get; }
    public abstract Dictionary<string, TexFrameAnimation?> AnimationDictionary { get; }
    public Material DefaultMaterial = null!;
    public Texture2D NullTexture = null!;
    public Texture2D WhiteTexture = null!;
    public Texture2D GreyTexture = null!;
    public const string NullTextureName = "$$LIBRELANCER.Null";
    public const string WhiteTextureName = "$$LIBRELANCER.White";
    public const string GreyTextureName = "$$LIBRELANCER.Grey";
    public abstract Texture? FindTexture(string name);
    public abstract ImageResource? FindImage(string name);
    public abstract Material? FindMaterial(uint materialId);
    public abstract VMeshResource? FindMesh(uint vMeshLibId);
    public abstract VMeshData? FindMeshData(uint vMeshLibId);
    public abstract ModelResource? GetDrawable(string? filename, MeshLoadMode loadMode = MeshLoadMode.GPU);
    public abstract void LoadResourceFile(string? filename, MeshLoadMode loadMode = MeshLoadMode.GPU);
    public abstract Fx.ParticleLibrary? GetParticleLibrary(string? filename);

    public abstract bool TryGetShape(string name, out TextureShape? textureShape);
    public abstract bool TryGetFrameAnimation(string name, [MaybeNullWhen(false)] out TexFrameAnimation anim);

    public ConvexShapeCollection ConvexCollection { get; protected set; } = null!;

    protected FileSystem VFS;
    protected ResourceManager(FileSystem vfs)
    {
        VFS = vfs;
        SurfaceImages = new SurfaceImageCache(vfs);
    }

    protected RuntimeSurFile GetSur(string filename)
    {
        // This shouldn't be needed?
        lock (surs)
        {
            if (!surs.TryGetValue(filename, out var sur))
            {
                using (var stream = VFS.Open(filename))
                {
                    sur = SurFile.Read(stream).Convert();
                }
                surs.Add(filename, sur);
            }
            return sur;
        }
    }
}
