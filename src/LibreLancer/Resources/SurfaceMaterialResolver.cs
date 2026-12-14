using System;
using LibreLancer.Data.Schema;
using LibreLancer.Utf.Mat;

namespace LibreLancer.Resources;

public sealed record SurfaceTextureReference(string Library, string File, string Node);
public sealed record SurfaceMaterialBinding(SurfaceTextureReference? Normal, float NormalStrength,
    SurfaceTextureReference? RoughnessMap, float? Roughness,
    SurfaceTextureReference? MetallicMap, float? Metallic, int NormalUvChannel = 0, int PbrUvChannel = 0);

/// <summary>Resolves supplemental metadata without loading textures or changing MAT-owned values.</summary>
public static class SurfaceMaterialResolver
{
    public static SurfaceMaterialBinding? Resolve(Material material, SurfaceMapsIni maps)
    {
        if (string.IsNullOrEmpty(material.DtName) || !maps.TryResolveNormalMap(material.DtName, out var binding))
            return null;
        var map = binding!.Map;
        SurfaceTextureReference Reference(string name) => new(binding.Library.Name, binding.Library.File, name);
        var normal = string.IsNullOrWhiteSpace(material.NmName) && map.Strength > 0 ? Reference(map.Map) : null;
        var roughMap = string.IsNullOrWhiteSpace(material.RtName) && !string.IsNullOrWhiteSpace(map.RoughnessMap)
            ? Reference(map.RoughnessMap) : null;
        var metalMap = string.IsNullOrWhiteSpace(material.MtName) && !string.IsNullOrWhiteSpace(map.MetallicMap)
            ? Reference(map.MetallicMap) : null;
        // A MAT texture owns its scale too, even if its explicit factor is absent.
        var roughness = material.RFactor == null && string.IsNullOrWhiteSpace(material.RtName) ? map.Roughness : null;
        var metallic = material.MFactor == null && string.IsNullOrWhiteSpace(material.MtName) ? map.Metallic : null;
        if (normal == null && roughMap == null && metalMap == null && roughness == null && metallic == null)
            return null;
        return new SurfaceMaterialBinding(normal, normal != null ? map.Strength : 1,
            roughMap, roughness, metalMap, metallic, normal != null ? map.UvChannel : 0,
            map.PbrUvChannel ?? map.UvChannel);
    }
}
