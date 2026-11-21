// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using LibreLancer.Data.Ini;
using LibreLancer.Data.IO;
using LibreLancer.Data.Schema;
using LibreLancer.Data.Text;
using LibreLancer.Graphics;
using LibreLancer.Fx;
using LibreLancer.Graphics.Vertices;
using LibreLancer;
using LibreLancer.Platforms;
using LibreLancer.Utf.Dfm;
using LibreLancer.Utf.Cmp;
using LibreLancer.Utf.Vms;
using LibreLancer.Utf.Mat;
using LibreLancer.Utf;
using LibreLancer.ImageLib;
using LibreLancer.Resources;
using LibreLancer.Render;
using LibreLancer.Media;
using LibreLancer.ImUI;
using Nexus.Assets;

namespace lancer;

internal static class MainClass
{
    private sealed class AudioSmokeUiThread : IUIThread
    {
        public void QueueUIThread(Action work) => work();
    }

    private sealed record VMeshDraw(float[] Vertices, ushort[] Indices, int BaseVertex, uint IndexCount,
        float[] CoverageTriangle, D3DFVF Format, string Description, float[] DiffuseColor, byte[]? DiffuseDds,
        byte[]? NormalDds, byte[]? RoughnessDds, byte[]? MetallicDds,
        float NormalStrength, float Roughness, float Metallic);

    private sealed record DfmDraw(byte[] Vertices, uint VertexCount, byte[] BoneMatrices,
        byte[] CpuSkinnedProbeVertices, byte[] IdentityBoneMatrices,
        Matrix4x4 World, Matrix4x4 NormalMatrix, float[] CoverageTriangle,
        string Description, float[] DiffuseColor, byte[]? DiffuseDds, byte[]? NormalDds,
        byte[]? RoughnessDds, byte[]? MetallicDds, float NormalStrength, float Roughness, float Metallic);

    private static DfmDraw LoadDfmDraw(string path, string? surfaceRoot = null, bool surfaceEnabled = true)
    {
        var surfaceVfs = string.IsNullOrWhiteSpace(surfaceRoot) ? null : FileSystem.FromPath(surfaceRoot);
        using var stream = SDLIOStream.OpenRead(path);
        return LoadDfmDraw(stream, path, surfaceVfs, surfaceEnabled);
    }

    private static DfmDraw LoadDfmDraw(FileSystem vfs, string path, bool surfaceEnabled, bool forceSurfaceUv1 = false)
    {
        using var stream = vfs.Open(path);
        return LoadDfmDraw(stream, path, vfs, surfaceEnabled, forceSurfaceUv1);
    }

    private static DfmDraw LoadDfmDraw(Stream stream, string path, FileSystem? surfaceVfs, bool surfaceEnabled,
        bool forceSurfaceUv1 = false)
    {
        _ = new MaterialMap();
        if (UtfLoader.LoadDrawable(stream, path, null!) is not DfmFile dfm || !dfm.Levels.TryGetValue(0, out var mesh))
            throw new InvalidDataException($"DFM has no LOD0 deformable mesh: {path}");

        SurfaceMapsIni? surfaceMaps = null;
        if (surfaceVfs != null)
        {
            surfaceMaps = new SurfaceMapsIni();
            surfaceMaps.Load([
                "fx/SurfaceMaps.ini", "fx/SurfaceMapsShips.ini", "fx/SurfaceMapsSolar.ini",
                "fx/SurfaceMapsBases.ini", "LancerEdit/SurfaceMapsWorkspace.ini"
            ], surfaceVfs, "", new IniStringPool(), SurfaceMapProfile.Full);
        }

        var sourceVertices = new DfmVertex[mesh.PointIndices.Length];
        Span<byte> ids = stackalloc byte[4];
        Span<float> weights = stackalloc float[4];
        for (var i = 0; i < sourceVertices.Length; i++)
        {
            var pointIndex = mesh.PointIndices[i];
            if ((uint)pointIndex >= mesh.Points.Length || (uint)pointIndex >= mesh.PointBoneFirst.Length ||
                (uint)pointIndex >= mesh.PointBoneCount.Length || (uint)i >= mesh.UV0Indices.Length ||
                (uint)pointIndex >= mesh.VertexNormals.Length || (uint)mesh.UV0Indices[i] >= mesh.UV0.Length)
                throw new InvalidDataException($"DFM vertex data is incomplete at vertex {i}: {path}");
            var first = mesh.PointBoneFirst[pointIndex];
            var count = mesh.PointBoneCount[pointIndex];
            if (count is < 0 or > 4 || first < 0 || first + count > mesh.BoneIdChain.Length ||
                first + count > mesh.BoneWeightChain.Length)
                throw new InvalidDataException($"DFM bone weights are invalid at vertex {i}: {path}");
            ids.Clear();
            weights.Clear();
            weights[0] = 1.0f;
            for (var j = 0; j < count; j++)
            {
                var id = mesh.BoneIdChain[first + j];
                if ((uint)id > byte.MaxValue) throw new InvalidDataException($"DFM bone index {id} exceeds UBYTE4.");
                ids[j] = (byte)id;
                weights[j] = mesh.BoneWeightChain[first + j];
            }
            if (count == 0) weights[0] = 1.0f;
            var hasUv1 = mesh.UV1Indices != null && mesh.UV1 != null &&
                         (uint)i < mesh.UV1Indices.Length && (uint)mesh.UV1Indices[i] < mesh.UV1.Length;
            if (forceSurfaceUv1 && !hasUv1)
                throw new InvalidDataException($"DFM UV1 data is missing or invalid at corner {i}: {path}");
            var uv1 = hasUv1 ? mesh.UV1![mesh.UV1Indices![i]] : Vector2.Zero;
            sourceVertices[i] = new DfmVertex(mesh.Points[pointIndex], mesh.VertexNormals[pointIndex],
                mesh.UV0[mesh.UV0Indices[i]], uv1,
                new Vector4(weights[0], weights[1], weights[2], weights[3]), ids[0], ids[1], ids[2], ids[3]);
        }

        var skeleton = new DfmSkinning(dfm);
        skeleton.UpdateBones();
        var boneMatrices = skeleton.Instances.Select(x => x?.BoneMatrix ?? Matrix4x4.Identity).ToArray();
        if (boneMatrices.Length is 0 or > 200)
            throw new InvalidDataException($"DFM has {boneMatrices.Length} bone matrices; production skinned materials support 1-200: {path}");

        Material? selectedMaterial = null;
        FaceGroup? selectedGroup = null;
        TextureData? diffuseTexture = null;
        SurfaceMaterialBinding? surface = null;
        foreach (var group in mesh.FaceGroups.OrderByDescending(x => x.FaceIndices?.Length ?? x.TriangleStripIndices?.Length ?? 0))
        {
            if (string.IsNullOrWhiteSpace(group.MaterialName)) continue;
            var material = dfm.MaterialLibrary?.Materials.Values.FirstOrDefault(x =>
                string.Equals(x.Name, group.MaterialName, StringComparison.OrdinalIgnoreCase));
            if (material?.DtName == null) continue;
            var texture = dfm.TextureLibrary?.Textures.GetValueOrDefault(material.DtName);
            if (texture?.GetImageResource() is not { Type: ImageType.DDS }) continue;
            var candidateSurface = surfaceMaps != null ? SurfaceMaterialResolver.Resolve(material, surfaceMaps) : null;
            // Prefer a real NAP Surface assignment over the largest unmapped group.
            // DFM bodies often contain several similarly sized material groups.
            if (selectedGroup != null && (surface != null || candidateSurface == null)) continue;
            selectedGroup = group;
            selectedMaterial = material;
            diffuseTexture = texture;
            surface = candidateSurface;
            if (surface != null) break; // Groups are descending by size, so this is the largest mapped group.
        }
        if (selectedGroup == null || selectedMaterial == null || diffuseTexture == null)
            throw new InvalidDataException($"DFM has no LOD0 material with embedded DDS diffuse: {path}");

        if (forceSurfaceUv1)
        {
            if (!surfaceEnabled || surface?.Normal == null)
                throw new InvalidDataException($"DFM UV1 diagnostic requires an enabled normal Surface map: {path}");
            surface = surface with { NormalUvChannel = 1, PbrUvChannel = 1 };
        }
        var normalStrength = surface?.NormalStrength ?? 1.0f;
        var tangentVertices = DfmTangentBuilder.Build(sourceVertices, selectedGroup,
            surface?.NormalUvChannel ?? 0);
        if (tangentVertices.Length < 3) throw new InvalidDataException($"DFM selected face group is empty: {path}");
        foreach (var vertex in tangentVertices)
        {
            if (vertex.Vertex.BoneId1 >= boneMatrices.Length || vertex.Vertex.BoneId2 >= boneMatrices.Length ||
                vertex.Vertex.BoneId3 >= boneMatrices.Length || vertex.Vertex.BoneId4 >= boneMatrices.Length)
                throw new InvalidDataException($"DFM vertex references a missing skinning matrix: {path}");
        }

        Vector3 SkinPosition(DfmVertex v)
        {
            var p = new Vector4(v.Position, 1.0f);
            var result = Vector4.Transform(p, boneMatrices[v.BoneId1]) * v.BoneWeights.X +
                         Vector4.Transform(p, boneMatrices[v.BoneId2]) * v.BoneWeights.Y +
                         Vector4.Transform(p, boneMatrices[v.BoneId3]) * v.BoneWeights.Z +
                         Vector4.Transform(p, boneMatrices[v.BoneId4]) * v.BoneWeights.W;
            return new Vector3(result.X, result.Y, result.Z);
        }

        var maxSkinDelta = 0.0f;
        foreach (var vertex in tangentVertices)
            maxSkinDelta = MathF.Max(maxSkinDelta, Vector3.Distance(vertex.Vertex.Position, SkinPosition(vertex.Vertex)));

        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var vertex in tangentVertices)
        {
            var position = SkinPosition(vertex.Vertex);
            min = Vector3.Min(min, position);
            max = Vector3.Max(max, position);
        }
        var center = (min + max) * 0.5f;
        var extent = max - min;
        // SDL_GPU uses Vulkan's zero-to-one clip-depth range on the active test
        // driver. Keep the posed model inside that range as well as the XY clip
        // volume so coverage probes address rendered pixels.
        var scaleXY = 0.8f / MathF.Max(extent.X, extent.Y);
        var scaleZ = 0.8f / extent.Z;
        if (!float.IsFinite(scaleXY) || scaleXY <= 0 || !float.IsFinite(scaleZ) || scaleZ <= 0)
            throw new InvalidDataException($"DFM has invalid posed bounds: {path}");
        var world = Matrix4x4.CreateScale(scaleXY, scaleXY, scaleZ) * Matrix4x4.CreateTranslation(
            new Vector3(-center.X * scaleXY, -center.Y * scaleXY, 0.5f - center.Z * scaleZ));
        if (!Matrix4x4.Invert(world, out var inverseWorld)) throw new InvalidDataException($"DFM world matrix is singular: {path}");
        var normalMatrix = Matrix4x4.Transpose(inverseWorld);
        var cpuSkinnedProbeVertices = (DfmTangentVertex[])tangentVertices.Clone();
        for (var i = 0; i < cpuSkinnedProbeVertices.Length; i++)
        {
            var vertex = new DfmVertex(
                (i % 3) switch { 0 => new Vector3(-0.8f, -0.8f, 0.5f), 1 => new Vector3(0.8f, -0.8f, 0.5f), _ => new Vector3(0.0f, 0.8f, 0.5f) },
                Vector3.UnitZ, new Vector2(0.5f), Vector2.Zero,
                new Vector4(1.0f, 0.0f, 0.0f, 0.0f), 0, 0, 0, 0);
            cpuSkinnedProbeVertices[i] = new DfmTangentVertex { Vertex = vertex, Tangent = new Vector4(1.0f, 0.0f, 0.0f, 1.0f) };
        }
        var identityBoneMatrices = MemoryMarshal.AsBytes(new[] { Matrix4x4.Identity }.AsSpan()).ToArray();
        var coverage = new float[6];
        var coverageArea = -1.0f;
        for (var i = 0; i + 2 < tangentVertices.Length; i += 3)
        {
            var a = Vector3.Transform(SkinPosition(tangentVertices[i].Vertex), world);
            var b = Vector3.Transform(SkinPosition(tangentVertices[i + 1].Vertex), world);
            var c = Vector3.Transform(SkinPosition(tangentVertices[i + 2].Vertex), world);
            var area = MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
            if (area <= coverageArea) continue;
            coverageArea = area;
            coverage[0] = a.X;
            coverage[1] = a.Y;
            coverage[2] = b.X;
            coverage[3] = b.Y;
            coverage[4] = c.X;
            coverage[5] = c.Y;
        }
        if (coverageArea <= 0) throw new InvalidDataException($"DFM has no non-degenerate projected triangle: {path}");

        byte[]? ReadSurface(SurfaceTextureReference? reference) => reference == null || surfaceVfs == null
            ? null
            : SurfaceTextureReader.Read(surfaceVfs, reference).Data;
        var diffuseImage = diffuseTexture.GetImageResource()!;
        var diffuseColor = selectedMaterial.Dc;
        return new DfmDraw(MemoryMarshal.AsBytes(tangentVertices.AsSpan()).ToArray(),
            (uint)tangentVertices.Length, MemoryMarshal.AsBytes(boneMatrices.AsSpan()).ToArray(),
            MemoryMarshal.AsBytes(cpuSkinnedProbeVertices.AsSpan()).ToArray(), identityBoneMatrices,
            world, normalMatrix, coverage,
            $"{path} DFM LOD0 material={selectedMaterial.Name} diffuse={selectedMaterial.DtName}, " +
            $"dc=({diffuseColor.R:F3},{diffuseColor.G:F3},{diffuseColor.B:F3},{diffuseColor.A:F3}), " +
            $"faceGroupCorners={tangentVertices.Length}, bones={boneMatrices.Length}, maxSkinDelta={maxSkinDelta:F6}" +
            $", posedBounds=({min.X:F3},{min.Y:F3},{min.Z:F3})..({max.X:F3},{max.Y:F3},{max.Z:F3})" +
            $", coverage=({coverage[0]:F3},{coverage[1]:F3})/({coverage[2]:F3},{coverage[3]:F3})/({coverage[4]:F3},{coverage[5]:F3})" +
            (surface?.Normal == null ? "" : $", surface={surface.Normal.File}:{surface.Normal.Node}"),
            [diffuseColor.R, diffuseColor.G, diffuseColor.B, diffuseColor.A], diffuseImage.Data,
            ReadSurface(surfaceEnabled ? surface?.Normal : null),
            ReadSurface(surfaceEnabled ? surface?.RoughnessMap : null),
            ReadSurface(surfaceEnabled ? surface?.MetallicMap : null), normalStrength,
            surface?.Roughness ?? selectedMaterial.RFactor ?? 0.55f,
            surface?.Metallic ?? selectedMaterial.MFactor ?? 0.0f);
    }

    private static VMeshDraw LoadVmeshDraw(string path, string? materialPath = null, string? surfaceRoot = null,
        bool surfaceEnabled = true)
    {
        var surfaceVfs = string.IsNullOrWhiteSpace(surfaceRoot) ? null : FileSystem.FromPath(surfaceRoot);
        return LoadVmeshDraw(path, materialPath, SDLIOStream.OpenRead, surfaceVfs, surfaceEnabled);
    }

    private static VMeshDraw LoadVmeshDraw(FileSystem vfs, string path, string? materialPath,
        bool surfaceEnabled, string? partName = null, string? materialName = null, bool forceSurfaceUv1 = false)
    {
        return LoadVmeshDraw(path, materialPath, vfs.Open, vfs, surfaceEnabled, partName, materialName,
            forceSurfaceUv1);
    }

    private static VMeshDraw LoadVmeshDraw(string path, string? materialPath, Func<string, Stream> openStream,
        FileSystem? surfaceVfs, bool surfaceEnabled, string? partName = null, string? materialName = null,
        bool forceSurfaceUv1 = false)
    {
        MatFile? externalMaterials = null;
        TxmFile? externalTextures = null;
        if (!string.IsNullOrWhiteSpace(materialPath))
        {
            // Material parsing resolves aliases through this process-global map.
            // The diagnostic has no loaded FreelancerData, so initialize the same
            // empty fallback used when no material_map.ini is available.
            _ = new MaterialMap();
            using var materialStream = openStream(materialPath);
            UtfLoader.LoadResourceFile(materialStream, materialPath, null!, out externalMaterials,
                out externalTextures, out _);
        }
        SurfaceMapsIni? surfaceMaps = null;
        if (surfaceVfs != null)
        {
            surfaceMaps = new SurfaceMapsIni();
            surfaceMaps.Load([
                "fx/SurfaceMaps.ini", "fx/SurfaceMapsShips.ini", "fx/SurfaceMapsSolar.ini",
                "fx/SurfaceMapsBases.ini", "fx/SurfaceMapsDfmQa.ini"
            ], surfaceVfs, "", new IniStringPool(), SurfaceMapProfile.Full);
        }
        using var stream = openStream(path);
        var cmp = new CmpFile(path, stream);
        if (cmp.VMeshLibrary == null)
            throw new InvalidDataException($"CMP has no VMeshLibrary: {path}");

        ModelFile? selectedModel = null;
        Part? selectedPart = null;
        VMeshRef? selectedRef = null;
        VMeshData? selectedData = null;
        TMeshHeader? selectedMesh = null;
        Material? selectedMaterial = null;
        SurfaceMaterialBinding? selectedSurface = null;
        var largestDraw = 0;
        var maxMaterialGroupHeaders = 0;
        var maxMaterialGroupDescription = "none";
        foreach (var cmpPart in cmp.ModelParts()
                     .Where(x => x.Model != null)
                     .OrderBy(x => x.ObjectName, StringComparer.Ordinal))
        {
            if (!string.IsNullOrWhiteSpace(partName) &&
                !string.Equals(cmpPart.ObjectName, partName, StringComparison.OrdinalIgnoreCase))
                continue;
            var model = cmpPart.Model!;
            foreach (var meshRef in model.Levels.OfType<VMeshRef>())
            {
                if (!cmp.VMeshLibrary.Meshes.TryGetValue(meshRef.MeshCrc, out var data))
                    continue;
                // The SDL smoke consumes a normalized position/normal/UV0 stream;
                // source meshes may carry additional UV sets or vertex color.
                if (!data.VertexFormat.Normal || data.VertexFormat.TexCoords < 1)
                    continue;
                var validMeshes = new List<(int Index, TMeshHeader Mesh)>();
                for (var meshIndex = meshRef.StartMesh;
                     meshIndex < meshRef.StartMesh + meshRef.MeshCount && meshIndex < data.Meshes.Length;
                     meshIndex++)
                {
                    var mesh = data.Meshes[meshIndex];
                    if (mesh.NumRefVertices < 3 || mesh.NumRefVertices % 3 != 0 || mesh.StartVertex < 0 ||
                        mesh.TriangleStart < 0 ||
                        (long)mesh.TriangleStart + mesh.NumRefVertices > data.Indices.Length)
                        continue;
                    var valid = true;
                    for (var i = 0; i < mesh.NumRefVertices; i++)
                    {
                        var sourceIndex = data.Indices[mesh.TriangleStart + i];
                        var absoluteVertex = (long)meshRef.StartVertex + mesh.StartVertex + sourceIndex;
                        if (mesh.StartVertex + sourceIndex > ushort.MaxValue || absoluteVertex < 0 ||
                            absoluteVertex >= data.VertexCount)
                        {
                            valid = false;
                            break;
                        }
                    }
                    if (valid) validMeshes.Add((meshIndex, mesh));
                }
                foreach (var materialGroup in validMeshes.GroupBy(x => x.Mesh.MaterialCrc))
                {
                    var groupHeaderCount = materialGroup.Count();
                    if (groupHeaderCount > maxMaterialGroupHeaders)
                    {
                        maxMaterialGroupHeaders = groupHeaderCount;
                        maxMaterialGroupDescription =
                            $"{cmpPart.ObjectName}/{meshRef.MeshCrc:X8}/0x{materialGroup.Key:X8}";
                    }
                    var groupDraw = materialGroup.Sum(x => (long)x.Mesh.NumRefVertices);
                    if (groupDraw <= largestDraw || groupDraw > int.MaxValue)
                        continue;
                    var mesh = materialGroup.OrderByDescending(x => x.Mesh.NumRefVertices).First();
                    var materialCandidate = model.MaterialLibrary?.Materials.GetValueOrDefault(mesh.Mesh.MaterialCrc)
                                   ?? cmp.MaterialLibrary?.Materials.GetValueOrDefault(mesh.Mesh.MaterialCrc)
                                   ?? externalMaterials?.Materials.GetValueOrDefault(mesh.Mesh.MaterialCrc);
                    if (!string.IsNullOrWhiteSpace(materialName) &&
                        !string.Equals(materialCandidate?.Name, materialName, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var surface = materialCandidate != null && surfaceMaps != null
                        ? SurfaceMaterialResolver.Resolve(materialCandidate, surfaceMaps)
                        : null;
                    if (surface != null && forceSurfaceUv1)
                        surface = surface with { NormalUvChannel = 1, PbrUvChannel = 1 };
                    var hasCompatibleSurface = surface?.Normal != null &&
                                               surface.NormalUvChannel < data.VertexFormat.TexCoords &&
                                               VMeshTangentBuilder.Supports(data.VertexFormat);
                    if (surfaceVfs != null && (surfaceEnabled || string.IsNullOrWhiteSpace(partName)) &&
                        !hasCompatibleSurface)
                        continue;
                    selectedModel = model;
                    selectedPart = cmpPart;
                    selectedRef = meshRef;
                    selectedData = data;
                    selectedMesh = mesh.Mesh;
                    selectedMaterial = materialCandidate;
                    selectedSurface = surfaceEnabled ? surface : null;
                    largestDraw = (int)groupDraw;
                }
            }
        }

        if (selectedModel == null || selectedPart == null || selectedRef == null || selectedData == null || selectedMesh == null)
        {
            var partInventory = string.Join("; ", cmp.ModelParts().Select(cmpPart =>
            {
                var model = cmpPart.Model;
                if (model == null) return $"{cmpPart.ObjectName}={cmpPart.FileName}:missing-model";
                var formats = model.Levels.OfType<VMeshRef>().Select(meshRef =>
                    cmp.VMeshLibrary.Meshes.TryGetValue(meshRef.MeshCrc, out var data)
                        ? $"{meshRef.MeshCrc:X8}/{data.VertexFormat}/meshes={meshRef.MeshCount}"
                        : $"{meshRef.MeshCrc:X8}/missing-vmesh");
                return $"{cmpPart.ObjectName}={cmpPart.FileName}:[{string.Join(',', formats)}]";
            }));
            throw new InvalidDataException(
                $"CMP contains no indexed VMesh draw with normals, UV0 and valid indices" +
                (string.IsNullOrWhiteSpace(partName) ? "" : $" for part '{partName}'") +
                $": {path}. CMP inventory: {partInventory}");
        }

        // Build the authored CMP hierarchy with the same construct transforms used
        // by the production RigidModel path, then select the matching component.
        var rigidModel = cmp.CreateRigidModel(drawable: false, resources: null!);
        var rigidPart = rigidModel.AllParts.FirstOrDefault(x =>
            string.Equals(x.Name, selectedPart.ObjectName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException(
                $"CMP part '{selectedPart.ObjectName}' has no assembled RigidModel transform: {path}");
        var partTransform = rigidPart.LocalTransform.Matrix();

        // A CMP part can split one material over several indexed mesh headers.
        // Draw every compatible header for the selected material, rather than
        // silently profiling only its largest submesh.
        var drawMeshes = new List<(int Index, TMeshHeader Mesh)>();
        for (var meshIndex = selectedRef.StartMesh;
             meshIndex < selectedRef.StartMesh + selectedRef.MeshCount && meshIndex < selectedData.Meshes.Length;
             meshIndex++)
        {
            var mesh = selectedData.Meshes[meshIndex];
            if (mesh.MaterialCrc != selectedMesh.MaterialCrc || mesh.NumRefVertices < 3 || mesh.NumRefVertices % 3 != 0 ||
                mesh.TriangleStart < 0 || mesh.TriangleStart + mesh.NumRefVertices > selectedData.Indices.Length)
                continue;
            var valid = true;
            for (var i = 0; i < mesh.NumRefVertices; i++)
            {
                var vertex = selectedRef.StartVertex + mesh.StartVertex + selectedData.Indices[mesh.TriangleStart + i];
                if (vertex >= selectedData.VertexCount)
                {
                    valid = false;
                    break;
                }
            }
            if (valid) drawMeshes.Add((meshIndex, mesh));
        }
        if (drawMeshes.Count == 0)
            throw new InvalidDataException($"Selected CMP material has no valid submeshes: {path}");
        var drawIndexCount = drawMeshes.Sum(x => (int)x.Mesh.NumRefVertices);
        var drawBaseVertex = selectedRef.StartVertex + 3;
        var drawIndices = new ushort[drawIndexCount + 1]; // Leading sentinel preserves firstIndex validation.
        var sourceVertices = new int[drawIndexCount];
        var drawCorner = 0;
        foreach (var (_, mesh) in drawMeshes)
        {
            for (var i = 0; i < mesh.NumRefVertices; i++, drawCorner++)
            {
                var sourceIndex = selectedData.Indices[mesh.TriangleStart + i];
                sourceVertices[drawCorner] = selectedRef.StartVertex + mesh.StartVertex + sourceIndex;
                drawIndices[drawCorner + 1] = checked((ushort)(mesh.StartVertex + sourceIndex));
            }
        }

        // Use a stable camera basis rather than aligning the camera to the first
        // triangle, which can be a tiny decorative face unrelated to the model's
        // overall orientation.
        var planeNormal = Vector3.Normalize(new Vector3(0.42f, 0.31f, 1.0f));
        var axisX = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, planeNormal));
        var axisY = Vector3.Normalize(Vector3.Cross(planeNormal, axisX));
        var projectedCorners = new Vector2[drawIndexCount];
        var minX = float.PositiveInfinity;
        var maxX = float.NegativeInfinity;
        var minY = float.PositiveInfinity;
        var maxY = float.NegativeInfinity;
        var minDepth = float.PositiveInfinity;
        var maxDepth = float.NegativeInfinity;
        for (var i = 0; i < drawIndexCount; i++)
        {
            var vertex = sourceVertices[i];
            var position = Vector3.Transform(selectedData.GetPosition(vertex), partTransform);
            var projected = new Vector2(Vector3.Dot(position, axisX), Vector3.Dot(position, axisY));
            projectedCorners[i] = projected;
            minX = MathF.Min(minX, projected.X);
            maxX = MathF.Max(maxX, projected.X);
            minY = MathF.Min(minY, projected.Y);
            maxY = MathF.Max(maxY, projected.Y);
            var depth = Vector3.Dot(position, planeNormal);
            minDepth = MathF.Min(minDepth, depth);
            maxDepth = MathF.Max(maxDepth, depth);
        }
        var center2 = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
        var centerDepth = (minDepth + maxDepth) * 0.5f;
        var maxExtent = MathF.Max(maxX - minX, maxY - minY) * 0.5f;
        var depthExtent = (maxDepth - minDepth) * 0.5f;
        if (maxExtent < 1e-6f)
            throw new InvalidDataException($"Selected VMesh draw has no projected extent: {path}");

        var outputUvSets = selectedData.VertexFormat.TexCoords >= 2 ? 2 : 1;
        var floatsPerVertex = 6 + outputUvSets * 2;
        var vertices = new float[checked((selectedData.VertexCount + 3) * floatsPerVertex)];
        var outputFvf = D3DFVF.XYZ | D3DFVF.NORMAL |
                        (outputUvSets == 2 ? D3DFVF.TEX2 : D3DFVF.TEX1);
        var gpuBaseVertex = drawBaseVertex;
        var coverageTriangle = new float[6];
        var coverageArea = -1.0f;
        for (var i = 0; i < drawIndexCount; i++)
        {
            var vertex = sourceVertices[i];
            var offset = (vertex + 3) * floatsPerVertex;
            var projected = (projectedCorners[i] - center2) / maxExtent * 0.78f;
            var normal = Vector3.Normalize(Vector3.TransformNormal(selectedData.GetNormal(vertex), partTransform));
            vertices[offset] = projected.X;
            vertices[offset + 1] = projected.Y;
            vertices[offset + 2] = depthExtent > 1e-6f
                ? 0.5f + (Vector3.Dot(Vector3.Transform(selectedData.GetPosition(vertex), partTransform), planeNormal) - centerDepth) /
                  depthExtent * 0.35f
                : 0.5f;
            vertices[offset + 3] = Vector3.Dot(normal, axisX);
            vertices[offset + 4] = Vector3.Dot(normal, axisY);
            vertices[offset + 5] = Vector3.Dot(normal, planeNormal);
            var uv = selectedData.GetTexCoord(vertex, 0);
            vertices[offset + 6] = uv.X;
            vertices[offset + 7] = uv.Y;
            if (outputUvSets > 1)
            {
                var uv1 = selectedData.GetTexCoord(vertex, 1);
                vertices[offset + 8] = uv1.X;
                vertices[offset + 9] = uv1.Y;
            }
            if (i % 3 == 2)
            {
                var a = (projectedCorners[i - 2] - center2) / maxExtent * 0.78f;
                var b = (projectedCorners[i - 1] - center2) / maxExtent * 0.78f;
                var c = (projectedCorners[i] - center2) / maxExtent * 0.78f;
                var area = MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
                if (area > coverageArea)
                {
                    coverageArea = area;
                    coverageTriangle[0] = a.X;
                    coverageTriangle[1] = a.Y;
                    coverageTriangle[2] = b.X;
                    coverageTriangle[3] = b.Y;
                    coverageTriangle[4] = c.X;
                    coverageTriangle[5] = c.Y;
                }
            }
        }

        byte[]? ReadSurface(SurfaceTextureReference? reference) => reference == null || surfaceVfs == null
            ? null
            : SurfaceTextureReader.Read(surfaceVfs, reference).Data;
        var normalDds = ReadSurface(selectedSurface?.Normal);
        var roughnessDds = ReadSurface(selectedSurface?.RoughnessMap);
        var metallicDds = ReadSurface(selectedSurface?.MetallicMap);
        if (selectedSurface?.Normal is not null)
        {
            var tangentMeshes = drawMeshes.Select(x => (x.Mesh,
                Geometry: VMeshTangentBuilder.Build(selectedData, x.Index,
                    selectedRef.StartVertex, selectedSurface.NormalUvChannel))).ToArray();
            var tangentVertexCount = tangentMeshes.Sum(x => x.Geometry.VertexCount);
            var tangentSets = outputUvSets + 2;
            var tangentFloatsPerVertex = 6 + tangentSets * 2;
            outputFvf = D3DFVF.XYZ | D3DFVF.NORMAL |
                        (outputUvSets == 2 ? D3DFVF.TEX4 : D3DFVF.TEX3);
            vertices = new float[checked((tangentVertexCount + 3) * tangentFloatsPerVertex)];
            drawIndices = new ushort[tangentVertexCount + 1];
            var tangentOffset = 0;
            foreach (var (mesh, tangentMesh) in tangentMeshes)
            {
                for (var i = 0; i < tangentMesh.VertexCount; i++)
                {
                    var absolute = selectedRef.StartVertex + mesh.StartVertex +
                                   selectedData.Indices[mesh.TriangleStart + i];
                    var position = Vector3.Transform(selectedData.GetPosition(absolute), partTransform);
                    var normal = Vector3.Normalize(Vector3.TransformNormal(selectedData.GetNormal(absolute), partTransform));
                    var uv0 = selectedData.GetTexCoord(absolute, 0);
                    var uv1 = outputUvSets > 1 ? selectedData.GetTexCoord(absolute, 1) : default;
                    var tangent = tangentMesh.GetTangent(i);
                    var projected = (new Vector2(Vector3.Dot(position, axisX), Vector3.Dot(position, axisY)) - center2) /
                                    maxExtent * 0.78f;
                    var depth = Vector3.Dot(position, planeNormal);
                    var normalProjected = Vector3.Normalize(new Vector3(Vector3.Dot(normal, axisX),
                        Vector3.Dot(normal, axisY), Vector3.Dot(normal, planeNormal)));
                    var tangentVector = Vector3.TransformNormal(new Vector3(tangent.X, tangent.Y, tangent.Z), partTransform);
                    var tangentProjected = Vector3.Normalize(new Vector3(Vector3.Dot(tangentVector, axisX),
                        Vector3.Dot(tangentVector, axisY), Vector3.Dot(tangentVector, planeNormal)));
                    var outputVertex = tangentOffset + i + 3;
                    var offset = outputVertex * tangentFloatsPerVertex;
                    vertices[offset] = projected.X;
                    vertices[offset + 1] = projected.Y;
                    vertices[offset + 2] = depthExtent > 1e-6f
                        ? 0.5f + (depth - centerDepth) / depthExtent * 0.35f
                        : 0.5f;
                    vertices[offset + 3] = normalProjected.X;
                    vertices[offset + 4] = normalProjected.Y;
                    vertices[offset + 5] = normalProjected.Z;
                    vertices[offset + 6] = uv0.X;
                    vertices[offset + 7] = uv0.Y;
                    var tangentOffsetFloats = 6 + outputUvSets * 2;
                    if (outputUvSets > 1)
                    {
                        vertices[offset + 8] = uv1.X;
                        vertices[offset + 9] = uv1.Y;
                    }
                    vertices[offset + tangentOffsetFloats] = tangentProjected.X;
                    vertices[offset + tangentOffsetFloats + 1] = tangentProjected.Y;
                    vertices[offset + tangentOffsetFloats + 2] = tangentProjected.Z;
                    vertices[offset + tangentOffsetFloats + 3] = tangent.W;
                    drawIndices[outputVertex - 2] = checked((ushort)(tangentOffset + tangentMesh.Indices[i]));
                }
                tangentOffset += tangentMesh.VertexCount;
            }
            gpuBaseVertex = 3;
        }

        var material = selectedMaterial;
        var color = material?.Dc ?? LibreLancer.Color4.White;
        var diffuseTexture = selectedModel.TextureLibrary?.FindTexture(material?.DtName) ??
                            cmp.TextureLibrary?.FindTexture(material?.DtName) ??
                            externalTextures?.FindTexture(material?.DtName);
        var diffuseImage = diffuseTexture?.GetImageResource();
        byte[]? diffuseDds = diffuseImage?.Type == ImageType.DDS ? diffuseImage.Data : null;
        var normalStrength = selectedSurface?.NormalStrength ?? 1.0f;
        var roughness = selectedSurface?.Roughness ?? material?.RFactor ?? 0.55f;
        var metallic = selectedSurface?.Metallic ?? material?.MFactor ?? 0.0f;
        var decodedDiffuseInfo = "none";
        if (diffuseImage?.Type == ImageType.DDS)
        {
            using var imageStream = new MemoryStream(diffuseImage.Data, writable: false);
            var mipImages = DDS.ImageFromStream(imageStream);
            if (mipImages is { Length: > 0 })
                decodedDiffuseInfo = $"{mipImages[0].Format} {mipImages[0].Width}x{mipImages[0].Height} " +
                                     $"mips={mipImages.Length}";
        }
        var textureLibrarySource = diffuseTexture == null ? "none" :
            selectedModel.TextureLibrary?.Textures.Values.Contains(diffuseTexture) == true ? "component" :
            cmp.TextureLibrary?.Textures.Values.Contains(diffuseTexture) == true ? "cmp" : "external";
        var description = $"{path} part={selectedPart.ObjectName} transform=" +
                          $"({rigidPart.LocalTransform.Position.X:F3},{rigidPart.LocalTransform.Position.Y:F3}," +
                          $"{rigidPart.LocalTransform.Position.Z:F3}) model={selectedModel.Path}/{selectedRef.MeshCrc:X8}, " +
                          $"material=0x{selectedMesh.MaterialCrc:X8}" +
                          (material == null ? " (material unresolved)" :
                              $" name={material.Name}, type={material.Type}, diffuse={material.DtName ?? "<none>"}, " +
                              $"Dc=({color.R:F3},{color.G:F3},{color.B:F3},{color.A:F3}), " +
                              $"diffuseSource={textureLibrarySource}, embeddedDiffuse={diffuseTexture?.GetType().Name ?? "<missing>"}/" +
                              $"{diffuseImage?.Type.ToString() ?? "none"}:{diffuseImage?.Data.Length ?? 0} bytes, " +
                              $"txmEntries={externalTextures?.Textures.Count ?? 0}, image={decodedDiffuseInfo}") +
                          $", sourceReferences={drawIndexCount}, sameMaterialSubmeshes={drawMeshes.Count}, baseVertex={drawBaseVertex}";
        description += $", maxMaterialGroupHeaders={maxMaterialGroupHeaders}, maxMaterialGroup={maxMaterialGroupDescription}";
        if (selectedSurface?.Normal != null)
            description += $", surface={selectedSurface.Normal.File}:{selectedSurface.Normal.Node}, " +
                           $"roughness={roughness:F3}, metallic={metallic:F3}";
        return new VMeshDraw(vertices, drawIndices, gpuBaseVertex, (uint)drawIndexCount,
            coverageTriangle, outputFvf, description, [color.R, color.G, color.B, color.A], diffuseDds,
            normalDds, roughnessDds, metallicDds, normalStrength, roughness, metallic);
    }

    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--audio-backend-spatial-parity-smoke")
        {
            Environment.ExitCode = AudioBackendSpatialParitySmoke.Run();
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl3-directory-enumeration-smoke")
        {
            Environment.ExitCode = SDL3DirectoryEnumerationSmoke.Run(expectSdl3: true);
            return;
        }
        if (args.Length == 1 && args[0] == "--dotnet-directory-enumeration-smoke")
        {
            Environment.ExitCode = SDL3DirectoryEnumerationSmoke.Run(expectSdl3: false);
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl3-audiomanager-smoke")
        {
            const int frequency = 48000;
            const int frames = 12000;
            var pcm = new byte[frames * sizeof(short)];
            for (var i = 0; i < frames; i++)
            {
                var sample = (short)(Math.Sin(2.0 * Math.PI * 440.0 * i / frequency) * short.MaxValue * 0.1);
                BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * sizeof(short)), sample);
            }

            var manager = new AudioManager(new AudioSmokeUiThread());
            var sound = new SoundData();
            try
            {
                sound.LoadBytes(pcm, frequency, LdFormat.Mono16);
                var instance = manager.CreateInstance(sound, SoundCategory.Sfx);
                instance.Play();
                var timeout = System.Diagnostics.Stopwatch.StartNew();
                var sawSdl3Route = false;
                while (instance.Playing && timeout.Elapsed < TimeSpan.FromSeconds(2))
                {
                    sawSdl3Route |= instance.PlayingOnSDL3;
                    System.Threading.Thread.Sleep(10);
                }
                sawSdl3Route |= instance.PlayingOnSDL3;
                if (instance.Playing || !sawSdl3Route)
                {
                    instance.Stop();
                    Console.Error.WriteLine(instance.Playing
                        ? "SDL3 AudioManager smoke failed: one-shot did not complete"
                        : "SDL3 AudioManager smoke failed: AudioManager never routed the one-shot through SDL3");
                    Environment.ExitCode = 1;
                }
                else
                {
                    Console.WriteLine("SDL3 AudioManager smoke passed: synthetic 440 Hz one-shot completed");
                }

                var spatial = manager.CreateInstance(sound, SoundCategory.Sfx);
                spatial.SetDistance(1, 1000);
                spatial.SetPosition(new Vector3(20, 0, -20));
                spatial.SetVelocity(new Vector3(-10, 0, 0));
                spatial.Set3D();
                spatial.Play();
                timeout.Restart();
                var sawSpatialSdl3Route = false;
                while (spatial.Playing && timeout.Elapsed < TimeSpan.FromSeconds(2))
                {
                    sawSpatialSdl3Route |= spatial.PlayingOnSDL3;
                    if (timeout.Elapsed > TimeSpan.FromMilliseconds(70))
                    {
                        spatial.SetPosition(new Vector3(-20, 0, -20));
                        spatial.SetVelocity(new Vector3(10, 0, 0));
                    }
                    System.Threading.Thread.Sleep(10);
                }
                sawSpatialSdl3Route |= spatial.PlayingOnSDL3;
                if (spatial.Playing || !sawSpatialSdl3Route)
                {
                    spatial.Stop();
                    Console.Error.WriteLine(spatial.Playing
                        ? "SDL3 AudioManager spatial smoke failed: one-shot did not complete"
                        : "SDL3 AudioManager spatial smoke failed: mono 3D one-shot did not use SDL3");
                    Environment.ExitCode = 1;
                }
                else
                {
                    Console.WriteLine("SDL3 AudioManager spatial smoke passed: moving mono 3D one-shot completed");
                }

                var stereoPcm = new byte[frames * sizeof(short) * 2];
                for (var i = 0; i < frames; i++)
                {
                    var leftSample = (short)(Math.Sin(2.0 * Math.PI * 440.0 * i / frequency) * short.MaxValue * 0.1);
                    var rightSample = (short)(Math.Sin(2.0 * Math.PI * 660.0 * i / frequency) * short.MaxValue * 0.1);
                    BinaryPrimitives.WriteInt16LittleEndian(stereoPcm.AsSpan(i * sizeof(short) * 2), leftSample);
                    BinaryPrimitives.WriteInt16LittleEndian(stereoPcm.AsSpan(i * sizeof(short) * 2 + sizeof(short)), rightSample);
                }
                using var stereoSound = new SoundData();
                stereoSound.LoadBytes(stereoPcm, frequency, LdFormat.Stereo16);
                var spatialStereo = manager.CreateInstance(stereoSound, SoundCategory.Sfx);
                spatialStereo.SetDistance(1, 1000);
                spatialStereo.SetPosition(new Vector3(20, 0, -20));
                spatialStereo.Set3D();
                spatialStereo.Play();
                timeout.Restart();
                var sawSpatialStereoSdl3Route = false;
                while (spatialStereo.Playing && timeout.Elapsed < TimeSpan.FromSeconds(2))
                {
                    sawSpatialStereoSdl3Route |= spatialStereo.PlayingOnSDL3;
                    System.Threading.Thread.Sleep(10);
                }
                sawSpatialStereoSdl3Route |= spatialStereo.PlayingOnSDL3;
                if (spatialStereo.Playing || !sawSpatialStereoSdl3Route)
                {
                    spatialStereo.Stop();
                    Console.Error.WriteLine(spatialStereo.Playing
                        ? "SDL3 AudioManager stereo spatial smoke failed: one-shot did not complete"
                        : "SDL3 AudioManager stereo spatial smoke failed: stereo 3D one-shot did not use SDL3");
                    Environment.ExitCode = 1;
                }
                else
                {
                    Console.WriteLine("SDL3 AudioManager stereo spatial smoke passed: stereo 3D one-shot completed");
                }

                var loop = manager.CreateInstance(sound, SoundCategory.Sfx);
                loop.SetDistance(1, 1000);
                loop.SetPosition(new Vector3(20, 0, -20));
                loop.Set3D();
                loop.Play(loop: true);
                timeout.Restart();
                while (!loop.PlayingOnSDL3 && timeout.Elapsed < TimeSpan.FromSeconds(2))
                    System.Threading.Thread.Sleep(10);
                var loopUsedSdl3 = loop.PlayingOnSDL3;
                var loopStayedQueued = loopUsedSdl3 && loop.SDL3QueuedBytes > 0;
                var loopDeviceBeforeReopen = manager.SDL3AudioDeviceIdForSmoke;
                var loopReopen = manager.ReopenSDL3DeviceForSmoke();
                var loopDeviceReopened = loopReopen.Wait(TimeSpan.FromSeconds(2)) && loopReopen.Result &&
                                         manager.SDL3AudioDeviceIdForSmoke != loopDeviceBeforeReopen &&
                                         loop.Playing && loop.PlayingOnSDL3 && loop.SDL3QueuedBytes > 0;
                loopStayedQueued &= loopDeviceReopened;
                var initialLoopQueue = loop.SDL3QueuedBytes;
                var maximumDopplerQueue = initialLoopQueue;
                var towardListener = Vector3.Normalize(new Vector3(-20, 0, 20));
                loop.SetVelocity(towardListener * 3000);
                var loopDuration = System.Diagnostics.Stopwatch.StartNew();
                while (loopDuration.Elapsed.TotalSeconds < sound.Duration * 2.2)
                {
                    loopStayedQueued &= loop.Playing && loop.PlayingOnSDL3 && loop.SDL3QueuedBytes > 0;
                    maximumDopplerQueue = Math.Max(maximumDopplerQueue, loop.SDL3QueuedBytes);
                    if (loopDuration.Elapsed.TotalSeconds > sound.Duration)
                        loop.SetVelocity(-towardListener * 1000);
                    System.Threading.Thread.Sleep(10);
                }
                var loopStayedActive = loop.Playing && loop.PlayingOnSDL3;
                var dopplerQueueExpanded = maximumDopplerQueue > initialLoopQueue;
                Console.WriteLine($"SDL3 moving loop queue: initial={initialLoopQueue}, maximum={maximumDopplerQueue} bytes.");
                loop.Stop();
                timeout.Restart();
                while (loop.Playing && timeout.Elapsed < TimeSpan.FromSeconds(2))
                    System.Threading.Thread.Sleep(10);
                if (!loopUsedSdl3 || !loopDeviceReopened || !loopStayedQueued || !loopStayedActive || !dopplerQueueExpanded || loop.Playing)
                {
                    Console.Error.WriteLine("SDL3 AudioManager loop smoke failed: routing, device rebind, continuity or stop lifecycle was incorrect");
                    Environment.ExitCode = 1;
                }
                else
                {
                    Console.WriteLine("SDL3 AudioManager spatial loop and device-rebind smoke passed: loop survived device rebind and repeated sample cycles, then stopped cleanly");
                }

                var categoryVoices = new List<SoundInstance>();
                try
                {
                    foreach (var (category, volume) in new[] { (SoundCategory.Sfx, 0.5f),
                                 (SoundCategory.Interface, 0.25f), (SoundCategory.Voice, 0.75f),
                                 (SoundCategory.Ambience, 1f) })
                    {
                        var voice = manager.CreateInstance(sound, category);
                        categoryVoices.Add(voice);
                        voice.Play(loop: true);
                        manager.SetVolume(category, volume);
                        var measured = manager.InspectSDLVoiceGainForSmoke(voice);
                        if (!measured.Wait(TimeSpan.FromSeconds(2)) || !float.IsFinite(measured.Result) ||
                            Math.Abs(measured.Result - volume * volume) > 0.0001f)
                            throw new InvalidOperationException($"SDL3 category gain mismatch: {category}.");
                        Console.WriteLine($"SDL3 category {category}: live stream gain={measured.Result:F4}.");
                        foreach (var other in categoryVoices)
                        {
                            var actual = manager.InspectSDLVoiceGainForSmoke(other);
                            var level = manager.GetVolume(other.Category);
                            if (!actual.Wait(TimeSpan.FromSeconds(2)) || !float.IsFinite(actual.Result) ||
                                Math.Abs(actual.Result - level * level) > 0.0001f)
                                throw new InvalidOperationException("SDL3 category isolation failed.");
                        }
                        manager.SetVolume(category, 0);
                        var muted = manager.InspectSDLVoiceGainForSmoke(voice);
                        if (!muted.Wait(TimeSpan.FromSeconds(2)) || !float.IsFinite(muted.Result) ||
                            Math.Abs(muted.Result - 0.0001f) > 0.000001f)
                            throw new InvalidOperationException("SDL3 zero-volume category floor failed.");
                        manager.SetVolume(category, volume);
                    }
                    foreach (var volume in new[] { 0.5f, 0f, 1f })
                    {
                        manager.MasterVolume = volume;
                        var master = manager.InspectSDLVoiceGainForSmoke(null!);
                        var expected = Math.Max(0.0001f, volume * volume);
                        if (!master.Wait(TimeSpan.FromSeconds(2)) || !float.IsFinite(master.Result) ||
                            Math.Abs(master.Result - expected) > 0.000001f)
                            throw new InvalidOperationException("SDL3 master device gain mismatch.");
                        Console.WriteLine($"SDL3 master volume={volume:F2}: native device gain={master.Result:F4}.");
                    }
                    Console.WriteLine("SDL3 category isolation and zero-volume gain floors passed.");
                }
                finally
                {
                    manager.MasterVolume = 1;
                    foreach (var voice in categoryVoices) voice.Stop();
                    foreach (var category in Enum.GetValues<SoundCategory>()) manager.SetVolume(category, 1);
                }

                var priorityVoices = new List<SoundInstance>();
                try
                {
                    for (var i = 0; i < 125; i++)
                    {
                        var voice = manager.CreateInstance(sound, SoundCategory.Sfx);
                        voice.Priority = 10;
                        priorityVoices.Add(voice);
                        voice.Play(loop: true);
                    }
                    timeout.Restart();
                    while (priorityVoices.Exists(v => !v.PlayingOnSDL3) && timeout.Elapsed < TimeSpan.FromSeconds(3))
                        System.Threading.Thread.Sleep(10);
                    if (priorityVoices.Exists(v => !v.PlayingOnSDL3))
                        throw new InvalidOperationException("SDL3 priority smoke could not fill all 125 voice slots.");
                    var equal = manager.CreateInstance(sound, SoundCategory.Sfx);
                    equal.Priority = 10;
                    priorityVoices.Add(equal);
                    equal.Play(loop: true);
                    var higher = manager.CreateInstance(sound, SoundCategory.Sfx);
                    higher.Priority = 11;
                    priorityVoices.Add(higher);
                    higher.Play(loop: true);
                    timeout.Restart();
                    while (!higher.PlayingOnSDL3 && timeout.Elapsed < TimeSpan.FromSeconds(3))
                        System.Threading.Thread.Sleep(10);
                    var retained = 0;
                    for (var i = 0; i < 125; i++)
                        if (priorityVoices[i].PlayingOnSDL3) retained++;
                    if (equal.PlayingOnSDL3 || !higher.PlayingOnSDL3 || retained != 124)
                        throw new InvalidOperationException($"SDL3 priority smoke failed: equal={equal.PlayingOnSDL3}, higher={higher.PlayingOnSDL3}, retained={retained}.");
                    Console.WriteLine("SDL3 priority smoke passed: 125 slots filled, equal priority rejected, higher priority replaced exactly one SDL3 voice.");
                }
                finally
                {
                    foreach (var voice in priorityVoices) voice.Stop();
                }

                using var musicFixture = typeof(Bell).Assembly.GetManifestResourceStream("LibreLancer.ImUI.bell.ogg");
                if (musicFixture == null)
                {
                    Console.Error.WriteLine("SDL3 AudioManager music smoke failed: embedded Vorbis fixture is missing");
                    Environment.ExitCode = 1;
                }
                else
                {
                    manager.Music.Play(musicFixture, crossFade: 0, loop: true);
                    timeout.Restart();
                    while ((!manager.Music.UsingSDL3 || manager.Music.SDL3QueuedBytes <= 0) &&
                           timeout.Elapsed < TimeSpan.FromSeconds(2))
                        System.Threading.Thread.Sleep(10);
                    var musicStartedOnSdl3 = manager.Music.UsingSDL3 && manager.Music.SDL3QueuedBytes > 0;
                    using var crossFadeFixture = typeof(Bell).Assembly.GetManifestResourceStream("LibreLancer.ImUI.bell.ogg");
                    if (musicStartedOnSdl3 && crossFadeFixture != null)
                    {
                        System.Threading.Thread.Sleep(100);
                        manager.Music.Play(crossFadeFixture, crossFade: 0.15f, loop: true);
                    }
                    else if (crossFadeFixture == null)
                    {
                        Console.Error.WriteLine("SDL3 AudioManager music smoke failed: crossfade fixture could not be opened");
                        Environment.ExitCode = 1;
                    }
                    System.Threading.Thread.Sleep(500);
                    var musicDeviceBeforeReopen = manager.SDL3AudioDeviceIdForSmoke;
                    var musicReopen = manager.ReopenSDL3DeviceForSmoke();
                    var musicDeviceReopened = musicReopen.Wait(TimeSpan.FromSeconds(2)) && musicReopen.Result &&
                                              manager.SDL3AudioDeviceIdForSmoke != musicDeviceBeforeReopen &&
                                              manager.Music.UsingSDL3 && manager.Music.SDL3QueuedBytes > 0;
                    var musicStayedQueued = manager.Music.UsingSDL3 && manager.Music.SDL3QueuedBytes > 0;
                    manager.Music.Stop(0);
                    timeout.Restart();
                    while (manager.Music.SDL3QueuedBytes > 0 && timeout.Elapsed < TimeSpan.FromSeconds(2))
                        System.Threading.Thread.Sleep(10);
                    using var oneShotMusicFixture = typeof(Bell).Assembly.GetManifestResourceStream("LibreLancer.ImUI.bell.ogg");
                    var oneShotMusicUsedSdl3 = false;
                    if (oneShotMusicFixture != null)
                    {
                        manager.Music.Play(oneShotMusicFixture, crossFade: 0, loop: false);
                        timeout.Restart();
                        while (manager.Music.State == PlayState.Playing && timeout.Elapsed < TimeSpan.FromSeconds(5))
                        {
                            oneShotMusicUsedSdl3 |= manager.Music.UsingSDL3 && manager.Music.SDL3QueuedBytes > 0;
                            System.Threading.Thread.Sleep(10);
                        }
                    }
                    if (oneShotMusicFixture == null || !oneShotMusicUsedSdl3 ||
                        manager.Music.State != PlayState.Stopped || manager.Music.SDL3QueuedBytes > 0 ||
                        !musicStartedOnSdl3 || !musicStayedQueued || !musicDeviceReopened)
                    {
                        Console.Error.WriteLine($"SDL3 AudioManager music smoke failed: fixture={oneShotMusicFixture != null}, usedSdl3={oneShotMusicUsedSdl3}, state={manager.Music.State}, queued={manager.Music.SDL3QueuedBytes}, loopStart={musicStartedOnSdl3}, loopRefill={musicStayedQueued}, deviceReopen={musicDeviceReopened}");
                        Environment.ExitCode = 1;
                    }
                    else
                    {
                        Console.WriteLine("SDL3 AudioManager music and device-rebind smoke passed: stream remained queued across device rebind, looped, crossfaded, stopped and reached end-of-stream");
                        for (var track = 0; track < 3; track++)
                        {
                            using var nextTrack = typeof(Bell).Assembly.GetManifestResourceStream("LibreLancer.ImUI.bell.ogg")
                                ?? throw new InvalidOperationException("Sequential music fixture missing.");
                            manager.Music.Play(nextTrack, crossFade: 0, loop: false);
                            var observedRoute = false;
                            timeout.Restart();
                            while (manager.Music.State == PlayState.Playing && timeout.Elapsed < TimeSpan.FromSeconds(5))
                            {
                                observedRoute |= manager.Music.UsingSDL3 && manager.Music.SDL3QueuedBytes > 0;
                                System.Threading.Thread.Sleep(10);
                            }
                            if (!observedRoute || manager.Music.State != PlayState.Stopped || manager.Music.SDL3QueuedBytes != 0)
                                throw new InvalidOperationException($"Sequential SDL3 music failed at entry {track}.");
                            Console.WriteLine($"SDL3 sequential music entry {track + 1}/3: routed, drained and stopped naturally.");
                        }
                    }
                }
            }
            finally
            {
                manager.Dispose();
                sound.Dispose();
            }
            return;
        }
        if (args.Length == 1 && args[0] is "--sdl3-audio-decoder-smoke" or "--sdl3-audio-loop-smoke")
        {
            var loopSmoke = args[0] == "--sdl3-audio-loop-smoke";
            using var source = typeof(Bell).Assembly.GetManifestResourceStream("LibreLancer.ImUI.bell.ogg");
            if (source == null)
            {
                Console.Error.WriteLine("SDL3 audio decoder smoke failed: embedded Vorbis fixture is missing");
                Environment.ExitCode = 1;
                return;
            }
            using var decoder = new AudioDecoder(source);
            var format = decoder.Format switch
            {
                LdFormat.Mono8 or LdFormat.Stereo8 => SDL3AudioFormat.Unsigned8,
                LdFormat.Mono16 or LdFormat.Stereo16 => SDL3AudioFormat.Signed16,
                _ => throw new InvalidOperationException($"Unsupported decoder format: {decoder.Format}")
            };
            var channels = decoder.Format is LdFormat.Mono8 or LdFormat.Mono16 ? 1 : 2;
            Action? reset = loopSmoke ? () => decoder.Seek(0, SeekOrigin.Begin) : null;
            Environment.ExitCode = SDL3AudioSmoke.RunDecoded(decoder, format, channels, decoder.Frequency,
                reset, loopSmoke ? 3 : 1);
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl3-audio-mixer-smoke")
        {
            Environment.ExitCode = SDL3AudioSmoke.RunMixerSmoke();
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl3-audio-spatial-mix-smoke")
        {
            Environment.ExitCode = SDL3AudioSmoke.RunSpatialMixSmoke();
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl3-audio-smoke")
        {
            Environment.ExitCode = SDL3AudioSmoke.Run();
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-context-smoke")
        {
            Environment.ExitCode = SdlGpuContextSmoke.Run();
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-material-probe")
        {
            Environment.ExitCode = SdlGpuMaterialProbe.Run(GraphicsBackend.SDLGpuVulkan);
            return;
        }
        if (args.Length == 1 && args[0] == "--gl-material-probe")
        {
            Environment.ExitCode = SdlGpuMaterialProbe.Run(GraphicsBackend.OpenGL);
            return;
        }
        if (args.Length == 1 && args[0] == "--gl-render-context-smoke")
        {
            Environment.ExitCode = SdlGpuContextSmoke.Run(GraphicsBackend.OpenGL);
            return;
        }
        if (args.Length == 1 && args[0] == "--gl-rgtc-fallback-smoke")
        {
            Environment.ExitCode = GlRgtcFallbackSmoke.Run();
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-smoke")
        {
            Environment.ExitCode = SDL3GpuSmoke.Run(() => new FVFVertex(
                D3DFVF.XYZ | D3DFVF.NORMAL | D3DFVF.TEX1).GetVertexDeclaration());
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-nondrawable-window-smoke")
        {
            Environment.ExitCode = SDL3GpuSmoke.Run(() => new FVFVertex(
                D3DFVF.XYZ | D3DFVF.NORMAL | D3DFVF.TEX1).GetVertexDeclaration(),
                hideWindowBeforeAcquire: true);
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-dds-upload-smoke")
        {
            Environment.ExitCode = SDL3GpuSmoke.Run(() => new FVFVertex(
                D3DFVF.XYZ | D3DFVF.NORMAL | D3DFVF.TEX1).GetVertexDeclaration(),
                realDiffuseDds: CreateSyntheticDxt1MipDds());
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-pbr-spotlight-smoke")
        {
            Environment.ExitCode = SDL3GpuSmoke.Run(() => new FVFVertex(
                D3DFVF.XYZ | D3DFVF.NORMAL | D3DFVF.TEX1).GetVertexDeclaration(),
                testPbrSpotlight: true);
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-pbr-transparency-smoke")
        {
            Environment.ExitCode = SDL3GpuSmoke.Run(() => new FVFVertex(
                D3DFVF.XYZ | D3DFVF.NORMAL | D3DFVF.TEX1).GetVertexDeclaration(),
                testPbrTransparency: true);
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-pbr-alpha-shadow-smoke")
        {
            Environment.ExitCode = SDL3GpuSmoke.Run(() => new FVFVertex(
                D3DFVF.XYZ | D3DFVF.NORMAL | D3DFVF.TEX1).GetVertexDeclaration(),
                testPbrAlphaShadow: true);
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-msaa-smoke")
        {
            Environment.ExitCode = SDL3GpuSmoke.Run(() => new FVFVertex(
                D3DFVF.XYZ | D3DFVF.NORMAL | D3DFVF.TEX1).GetVertexDeclaration(),
                testMultisample: true);
            return;
        }
        if (args.Length is >= 2 and <= 5 && args[0] == "--sdl-gpu-vmesh-smoke")
        {
            try
            {
                var surfaceEnabled = true;
                if (args.Length == 5 && args[4] is not ("on" or "off"))
                    throw new ArgumentException("Surface map mode must be 'on' or 'off'.");
                if (args.Length == 5) surfaceEnabled = args[4] == "on";
                var triangle = LoadVmeshDraw(args[1], args.Length >= 3 ? args[2] : null,
                    args.Length >= 4 ? args[3] : null, surfaceEnabled);
                Console.WriteLine($"Loaded complete Freelancer VMesh draw: {triangle.Description}.");
                Environment.ExitCode = SDL3GpuSmoke.Run(
                    () => new FVFVertex(triangle.Format).GetVertexDeclaration(),
                    triangle.Vertices, triangle.Description, triangle.DiffuseColor, triangle.DiffuseDds,
                    triangle.Indices, triangle.BaseVertex, triangle.IndexCount, triangle.CoverageTriangle,
                    triangle.NormalDds, triangle.RoughnessDds, triangle.MetallicDds,
                    triangle.NormalStrength, triangle.Roughness, triangle.Metallic);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"SDL_GPU VMesh probe failed: {exception.Message}");
                Environment.ExitCode = 1;
            }
            return;
        }
        if (args.Length is >= 4 and <= 8 && args[0] == "--sdl-gpu-vmesh-nap-smoke")
        {
            try
            {
                var selectedPart = args.Length >= 5 && args[4] is not ("on" or "off") ? args[4] : null;
                var surfaceMode = args.Length >= 6 ? args[5] :
                    args.Length == 5 && selectedPart == null ? args[4] : "on";
                if (args.Length >= 6 && selectedPart == null)
                    throw new ArgumentException("Provide a CMP part name before the Surface map mode.");
                var selectedMaterial = args.Length >= 7 ? args[6] : null;
                if (args.Length >= 7 && string.IsNullOrWhiteSpace(selectedMaterial))
                    throw new ArgumentException("A material name is required after the Surface map mode.");
                if (surfaceMode is not ("on" or "off"))
                    throw new ArgumentException("Surface map mode must be 'on' or 'off'.");
                var uvAnimationMode = args.Length == 8 ? args[7] : null;
                if (uvAnimationMode is not (null or "uv1-static" or "uv1-anim"))
                    throw new ArgumentException("UV animation mode must be 'uv1-static' or 'uv1-anim'.");
                var uv1SurfaceProbe = uvAnimationMode != null;
                var packageProvider = NexusPackageFileProvider.LoadActive(args[1], SDLIOStream.OpenRead)
                    ?? throw new InvalidDataException($"No active NAP manifest was found under {args[1]}.");
                var packageVfs = new FileSystem(packageProvider);
                var materialPath = args[3] == "-" ? null : args[3];
                var vmesh = LoadVmeshDraw(packageVfs, args[2], materialPath, surfaceMode == "on",
                    selectedPart, selectedMaterial, uv1SurfaceProbe);
                Console.WriteLine($"Loaded complete Freelancer VMesh draw from active NAP: {vmesh.Description}.");
                Environment.ExitCode = SDL3GpuSmoke.Run(
                    () => new FVFVertex(vmesh.Format).GetVertexDeclaration(),
                    vmesh.Vertices, vmesh.Description, vmesh.DiffuseColor, vmesh.DiffuseDds,
                    vmesh.Indices, vmesh.BaseVertex, vmesh.IndexCount, vmesh.CoverageTriangle,
                    vmesh.NormalDds, vmesh.RoughnessDds, vmesh.MetallicDds,
                    vmesh.NormalStrength, vmesh.Roughness, vmesh.Metallic,
                    realMaterialAlphaTest: selectedMaterial?.StartsWith("alpha_mask", StringComparison.OrdinalIgnoreCase) == true,
                    realSurfaceUvChannel: uv1SurfaceProbe ? 1 : 0,
                    realMaterialAnimation: uvAnimationMode == "uv1-anim"
                        ? new Vector4(0.17f, -0.11f, -0.65f, 1.35f)
                        : null);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"SDL_GPU NAP VMesh probe failed: {exception.Message}");
                Environment.ExitCode = 1;
            }
            return;
        }
        if (args.Length is >= 2 and <= 4 && args[0] == "--sdl-gpu-dfm-smoke")
        {
            try
            {
                if (args.Length == 4 && args[3] is not ("on" or "off"))
                    throw new ArgumentException("Surface map mode must be 'on' or 'off'.");
                var dfm = LoadDfmDraw(args[1], args.Length >= 3 ? args[2] : null,
                    args.Length < 4 || args[3] == "on");
                Console.WriteLine($"Loaded skinned Freelancer DFM draw: {dfm.Description}.");
                Environment.ExitCode = SDL3GpuSmoke.Run(
                    () => new DfmTangentVertex().GetVertexDeclaration(),
                    realVmeshDescription: dfm.Description,
                    realMaterialDiffuse: dfm.DiffuseColor,
                    realDiffuseDds: dfm.DiffuseDds,
                    realVmeshCoverageTriangle: dfm.CoverageTriangle,
                    realNormalDds: dfm.NormalDds,
                    realRoughnessDds: dfm.RoughnessDds,
                    realMetallicDds: dfm.MetallicDds,
                    realNormalStrength: dfm.NormalStrength,
                    realRoughness: dfm.Roughness,
                    realMetallic: dfm.Metallic,
                    skinnedVertexBytes: dfm.Vertices,
                    skinnedVertexCount: dfm.VertexCount,
                    boneMatrixBytes: dfm.BoneMatrices,
                    cpuSkinnedProbeVertexBytes: dfm.CpuSkinnedProbeVertices,
                    identityBoneMatrixBytes: dfm.IdentityBoneMatrices,
                    skinnedWorld: dfm.World,
                    skinnedNormalMatrix: dfm.NormalMatrix);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"SDL_GPU DFM probe failed: {exception.Message}");
                Environment.ExitCode = 1;
            }
            return;
        }
        if (args.Length is >= 3 and <= 5 && args[0] == "--sdl-gpu-dfm-nap-smoke")
        {
            try
            {
                if (args.Length >= 4 && args[3] is not ("on" or "off"))
                    throw new ArgumentException("Surface map mode must be 'on' or 'off'.");
                var uvAnimationMode = args.Length == 5 ? args[4] : null;
                if (uvAnimationMode is not (null or "uv1-static" or "uv1-anim"))
                    throw new ArgumentException("DFM UV animation mode must be 'uv1-static' or 'uv1-anim'.");
                var uv1Probe = uvAnimationMode != null;
                var packageProvider = NexusPackageFileProvider.LoadActive(args[1], SDLIOStream.OpenRead)
                    ?? throw new InvalidDataException($"No active NAP manifest was found under {args[1]}.");
                var packageVfs = new FileSystem(packageProvider);
                var dfm = LoadDfmDraw(packageVfs, args[2], args.Length < 4 || args[3] == "on", uv1Probe);
                Console.WriteLine($"Loaded skinned DFM from active NAP: {dfm.Description}.");
                Environment.ExitCode = SDL3GpuSmoke.Run(
                    () => new DfmTangentVertex().GetVertexDeclaration(),
                    realVmeshDescription: dfm.Description,
                    realMaterialDiffuse: dfm.DiffuseColor,
                    realDiffuseDds: dfm.DiffuseDds,
                    realVmeshCoverageTriangle: dfm.CoverageTriangle,
                    realNormalDds: dfm.NormalDds,
                    realRoughnessDds: dfm.RoughnessDds,
                    realMetallicDds: dfm.MetallicDds,
                    realNormalStrength: dfm.NormalStrength,
                    realRoughness: dfm.Roughness,
                    realMetallic: dfm.Metallic,
                    skinnedVertexBytes: dfm.Vertices,
                    skinnedVertexCount: dfm.VertexCount,
                    boneMatrixBytes: dfm.BoneMatrices,
                    cpuSkinnedProbeVertexBytes: dfm.CpuSkinnedProbeVertices,
                    identityBoneMatrixBytes: dfm.IdentityBoneMatrices,
                    skinnedWorld: dfm.World,
                    skinnedNormalMatrix: dfm.NormalMatrix,
                    realSurfaceUvChannel: uv1Probe ? 1 : 0,
                    realMaterialAnimation: uvAnimationMode == "uv1-anim"
                        ? new Vector4(0.17f, -0.11f, -0.65f, 1.35f)
                        : null);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"SDL_GPU NAP DFM probe failed: {exception.Message}");
                Environment.ExitCode = 1;
            }
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-shader-bundle-audit")
        {
            Environment.ExitCode = SDL3GpuSmoke.AuditProductionShaderBundles();
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-shader-compile-audit")
        {
            Environment.ExitCode = SDL3GpuSmoke.CompileProductionShaderBundles();
            return;
        }
        if (args.Length == 1 && args[0] == "--sdl-gpu-production-pipeline-audit")
        {
            Environment.ExitCode = SDL3GpuSmoke.AuditProductionGraphicsPipelines(ResolveAuditVertexDeclaration);
            return;
        }
        if (args.Length == 1 && args[0] == "--gl-texture-readback-smoke")
        {
            Environment.ExitCode = GLTextureReadbackSmoke.Run();
            return;
        }
        if (args.Length == 1 && args[0] == "--gl-render-target-resize-smoke")
        {
            Environment.ExitCode = GLRenderTargetResizeSmoke.Run();
            return;
        }
        if (args.Length == 1 && args[0] is "--help" or "-h")
        {
            Console.WriteLine("Usage: lancer [configuration-path] [--new-game | --load-save <savegame.fl>]");
            Console.WriteLine("       Standalone test option: --invulnerable=on|off (local embedded server only)");
            Console.WriteLine("       Standalone capture option: --pause-after-space-load (freeze simulation without opening the pause menu)");
            Console.WriteLine("       Screenshot option: --capture-space-frame=<output.png> (standalone capture after 120 fixed particle-render updates with deterministic per-effect randomness)");
            Console.WriteLine("       Renderer backend diagnostic: --sdl-gpu-smoke (SDL3 GPU shader, pipeline, draw, and swapchain test)");
            Console.WriteLine("       Renderer backend diagnostic: --sdl-gpu-context-smoke (live IRenderContext clear, presentation, and screenshot readback)");
            Console.WriteLine("       Renderer backend diagnostic: --gl-render-context-smoke (OpenGL Renderer2D, text, texture, and screenshot readback)");
            Console.WriteLine("       Audio diagnostic: --sdl3-audio-decoder-smoke (incremental Vorbis decode to SDL3 audio stream)");
            Console.WriteLine("       Audio diagnostic: --sdl3-audio-loop-smoke (three decoder passes queued through one SDL3 audio stream)");
            Console.WriteLine("       Audio diagnostic: --sdl3-audio-mixer-smoke (two differently formatted streams bound to one SDL3 playback device)");
            Console.WriteLine("       Audio diagnostic: --sdl3-audio-spatial-mix-smoke (postmix checks for isolated SDL left/right source streams)");
            Console.WriteLine("       Audio diagnostic: --sdl3-audiomanager-smoke (synthetic one-shot through AudioManager)");
            Console.WriteLine("       Data diagnostic: --sdl3-directory-enumeration-smoke (SDL3 file/directory enumeration and case-insensitive VFS lookup)");
            Console.WriteLine("       Data diagnostic: --dotnet-directory-enumeration-smoke (same fixture through .NET fallback; set librelancer_no_sdl3=1)");
            Console.WriteLine("       Renderer backend diagnostic: --sdl-gpu-dds-upload-smoke (compressed two-mip DDS upload and retirement test)");
            Console.WriteLine("       Renderer lighting diagnostic: --sdl-gpu-pbr-spotlight-smoke (production PBR and Basic_FVF in-cone/out-of-cone pixel checks)");
            Console.WriteLine("       Renderer alpha diagnostic: --sdl-gpu-pbr-transparency-smoke (production PBR alpha-blend pixel check)");
            Console.WriteLine("       Renderer shadow diagnostic: --sdl-gpu-pbr-alpha-shadow-smoke (production alpha-cutout depth caster and PBR shadow receiver pixel check)");
            Console.WriteLine("       Renderer target diagnostic: --sdl-gpu-msaa-smoke (4x SDL_GPU pipeline, resolve readback and swapchain blit)");
            Console.WriteLine("       Renderer backend diagnostic: --sdl-gpu-vmesh-smoke <cmp-path> [mat-path [surface-data-root [on|off]]] (draw a VMesh with MAT diffuse and optional NAP Surface maps)");
            Console.WriteLine("       Renderer backend diagnostic: --sdl-gpu-vmesh-nap-smoke <application-dir> <cmp-virtual-path> <mat-virtual-path|-> [part-name] [on|off [material-name]] (draw one CMP part/material using active NAP assets)");
            Console.WriteLine("       Renderer backend diagnostic: --sdl-gpu-dfm-smoke <dfm-path> [surface-data-root [on|off]] (draw an embedded DFM material with production GPU skinning)");
            Console.WriteLine("       Renderer backend diagnostic: --sdl-gpu-dfm-nap-smoke <application-dir> <dfm-virtual-path> [on|off [uv1-static|uv1-anim]] (draw an embedded DFM from the verified active NAP snapshot)");
            Console.WriteLine("       Renderer backend diagnostic: --sdl-gpu-shader-bundle-audit (parse every built-in shader variant and validate SDL_GPU slot maps)");
            Console.WriteLine("       Renderer backend diagnostic: --sdl-gpu-shader-compile-audit (create and release every production SDL_GPU shader on the active driver)");
            Console.WriteLine("       Renderer backend diagnostic: --sdl-gpu-production-pipeline-audit (create and release a reflected SDL_GPU graphics pipeline for every production shader variant)");
            Console.WriteLine("       Renderer backend diagnostic: --gl-texture-readback-smoke (OpenGL mip/region texture readback test)");
            Console.WriteLine("       Renderer backend diagnostic: --gl-render-target-resize-smoke (OpenGL MSAA allocation, resolve, resize, and GPU completion test)");
            Console.WriteLine("       Render overrides (each option is independent):");
            Console.WriteLine("         --render-normal-maps=on|off");
            Console.WriteLine("         --render-surface-pbr-maps=on|off");
            Console.WriteLine("         --render-pbr-environment-maps=on|off");
            Console.WriteLine("         --render-legacy-environment-maps=on|off");
            Console.WriteLine("         --render-pbr-diffuse-ibl=on|off");
            Console.WriteLine("         --render-generated-tangents=on|off");
            Console.WriteLine("         --render-surface-profile=original|minimal|standard|full");
            Console.WriteLine("         --render-per-pixel-lighting=on|off");
            Console.WriteLine("         --render-dynamic-lighting=on|off");
            Console.WriteLine("         --render-dynamic-light-budget=0|8|16|24|32");
            Console.WriteLine("         --render-transient-effect-light-budget=0|32|64|128");
            Console.WriteLine("         --render-nebulae=on|off");
            Console.WriteLine("         --render-starsphere=on|off");
            Console.WriteLine("         --render-sun-lens-glow=on|off");
            Console.WriteLine("         --render-sun-lens-flare=on|off");
            Console.WriteLine("         --render-sun-ambient=on|off");
            Console.WriteLine("         --render-sun-ambient-strength=0..1");
            Console.WriteLine("         --render-hdr=on|off");
            Console.WriteLine("         --render-hdr-exposure=-4..4");
            Console.WriteLine("         --render-bloom=on|off");
            Console.WriteLine("         --render-depth-prepass=on|off");
            Console.WriteLine("         --render-shadows=on|off");
            Console.WriteLine("         --render-shadow-source=auto|<light-nickname>");
            Console.WriteLine("         --render-shadow-bias=0..0.02");
            Console.WriteLine("         --render-ssao=on|off");
            Console.WriteLine("         --render-soft-particles=on|off");
            Console.WriteLine("         --render-soft-particle-distance=0.05..20");
            Console.WriteLine("         --render-profile-capture=on|off|armed (armed: press F9 after pausing to capture 300 frames)");
            Console.WriteLine("         --render-ssao-radius=0.05..50");
            Console.WriteLine("         --render-ssao-strength=0..4");
            Console.WriteLine("         --render-ssao-bias=0.0001..0.25");
            Console.WriteLine("         --render-bloom-threshold=0..8");
            Console.WriteLine("         --render-bloom-strength=0..2");
            Console.WriteLine("         --render-bloom-radius=0.25..4");
            Console.WriteLine("         --render-bloom-resolution-scale=0.125..1");
            Console.WriteLine("         --render-bloom-kernel-pairs=1..4");
            Console.WriteLine("         --render-projectile-beams=on|off");
            Console.WriteLine("         --render-particle-effects=on|off");
            Console.WriteLine("         --render-transient-effect-lights=on|off");
            Console.WriteLine("         --render-weapon-muzzle-lights=on|off");
            Console.WriteLine("         --render-antialias=none|smaa-low|smaa-medium|smaa-high|smaa-ultra|msaa-2x|msaa-4x|msaa-8x");
            Console.WriteLine("         --render-anisotropy=0|2|4|8|16");
            Console.WriteLine("         --renderer-backend=opengl|sdl-gpu-vulkan (experimental; falls back to OpenGL if unavailable)");
#if DEBUG
            Console.WriteLine("       lancer [configuration-path] --email=... --password=... [--character=...]");
            Console.WriteLine("       lancer [configuration-path] --credentials-file=...");
#endif
            return;
        }
        if (!TryParseStartupArguments(args, out var startupArgs, out var startNewGame,
                out var loadSavePath, out var startInvulnerable, out var pauseAfterSpaceLoad, out var screenshotOnSpaceFrame, out var renderOverrides,
                out var graphicsBackend, out var startupError))
        {
            Console.Error.WriteLine(startupError);
            Environment.ExitCode = 2;
            return;
        }
#if DEBUG
        if (!TryParseArguments(startupArgs, out var configPath, out var email, out var password,
                out var character, out var error))
        {
            Console.Error.WriteLine(error);
            Environment.ExitCode = 2;
            return;
        }
#else
        foreach (var arg in startupArgs)
        {
            if (arg.StartsWith("--email", StringComparison.Ordinal) ||
                arg.StartsWith("--password", StringComparison.Ordinal) ||
                arg.StartsWith("--credentials-file", StringComparison.Ordinal) ||
                arg.StartsWith("--character", StringComparison.Ordinal) ||
                arg.StartsWith("--language", StringComparison.Ordinal))
            {
                Console.Error.WriteLine("Automated login options are available in Debug builds only.");
                Environment.ExitCode = 2;
                return;
            }
            if (arg.StartsWith("-", StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"Unknown option: {arg}. Use --help for usage.");
                Environment.ExitCode = 2;
                return;
            }
        }
        var configPath = startupArgs.Length > 0 ? startupArgs[0] : null;
#endif
        FreelancerGame? game = null;
        AppHandler.Run(() =>
        {
            Func<string>? filePath = configPath is null ? null : () => configPath;
            var cfg = GameConfig.Create(true, filePath);
            var languageArgument = startupArgs.FirstOrDefault(a =>
                a.StartsWith("--language=", StringComparison.Ordinal));
            if (languageArgument != null)
            {
                cfg.TextLanguage = languageArgument["--language=".Length..].Trim();
            }
            JsonTextResources.RequestedLanguage =
                string.IsNullOrWhiteSpace(cfg.TextLanguage) ? null : cfg.TextLanguage;
            renderOverrides.Apply(cfg);
            if ((startNewGame || loadSavePath is not null) &&
                !string.IsNullOrWhiteSpace(cfg.ClusterGatewayUrl))
            {
                Console.Error.WriteLine("--new-game and --load-save require standalone mode; Gateway mode uses the server list.");
                Environment.ExitCode = 2;
                return;
            }
            if (startInvulnerable && !string.IsNullOrWhiteSpace(cfg.ClusterGatewayUrl))
            {
                Console.Error.WriteLine("--invulnerable is available only with the local standalone server.");
                Environment.ExitCode = 2;
                return;
            }
            if (pauseAfterSpaceLoad && (!startNewGame && loadSavePath is null || !string.IsNullOrWhiteSpace(cfg.ClusterGatewayUrl)))
            {
                Console.Error.WriteLine("--pause-after-space-load requires standalone --new-game or --load-save mode.");
                Environment.ExitCode = 2;
                return;
            }
#if DEBUG
            if (email is not null && string.IsNullOrWhiteSpace(cfg.ClusterGatewayUrl))
            {
                Console.Error.WriteLine("Automated login requires cluster_gateway_url in the client configuration.");
                return;
            }
#endif
            game = new FreelancerGame(cfg, graphicsBackend)
            {
                StartNewGameOnLaunch = startNewGame,
                LoadSaveOnLaunch = loadSavePath,
                StartInvulnerableOnLaunch = startInvulnerable,
                PauseAfterSpaceLoad = pauseAfterSpaceLoad,
                ScreenshotOnFirstSpaceFrame = screenshotOnSpaceFrame,
                DeterministicSpaceFrameCapture = screenshotOnSpaceFrame is not null &&
                    string.IsNullOrWhiteSpace(cfg.ClusterGatewayUrl)
            };
            if (game.DeterministicSpaceFrameCapture)
                FxRandom.BeginDeterministicCapture(0x4C4E5801);
#if DEBUG
            game.DebugLoginEmail = email;
            game.DebugLoginPassword = password;
            game.DebugCharacterName = character;
#endif
            game.Run();
            // The gateway keeps the account locked while a session is live, so the
            // login is given back when the client exits normally.
            LibreLancer.Net.ClientSession.TryRevoke(TimeSpan.FromSeconds(3));
        }, () => game?.Crashed());
    }

    private static byte[] CreateSyntheticDxt1MipDds()
    {
        // Two mip levels, each containing one valid 4x4 DXT1 block.
        var dds = new byte[128 + 8 + 8];
        var header = dds.AsSpan(0, 128);
        BinaryPrimitives.WriteUInt32LittleEndian(header, 0x20534444); // "DDS "
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], 124);
        BinaryPrimitives.WriteUInt32LittleEndian(header[8..], 0x000A1007); // caps, dimensions, pixel format, linear size, mip count
        BinaryPrimitives.WriteUInt32LittleEndian(header[12..], 4);
        BinaryPrimitives.WriteUInt32LittleEndian(header[16..], 4);
        BinaryPrimitives.WriteUInt32LittleEndian(header[20..], 8);
        BinaryPrimitives.WriteUInt32LittleEndian(header[28..], 2);
        BinaryPrimitives.WriteUInt32LittleEndian(header[76..], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(header[80..], 4); // FOURCC
        BinaryPrimitives.WriteUInt32LittleEndian(header[84..], 0x31545844); // DXT1
        BinaryPrimitives.WriteUInt32LittleEndian(header[108..], 0x00401008); // texture, complex, mipmap

        // RGB565 yellow/red endpoints, all texels select the yellow endpoint.
        dds[128] = 0xC0;
        dds[129] = 0xCC;
        dds[130] = 0xEF;
        dds[131] = 0x7B;
        Array.Copy(dds, 128, dds, 136, 8);
        return dds;
    }

    private static VertexDeclaration? ResolveAuditVertexDeclaration(string shaderBundle) => shaderBundle switch
    {
        "Basic_FVF" or "PBR" => new FVFVertex(
            D3DFVF.XYZ | D3DFVF.NORMAL | D3DFVF.DIFFUSE | D3DFVF.TEX4).GetVertexDeclaration(),
        "Basic_Skinned" or "PBR_Skinned" => new DfmTangentVertex().GetVertexDeclaration(),
        _ => null
    };

    private static bool TryParseStartupArguments(string[] args, out string[] remainingArgs,
        out bool startNewGame, out string? loadSavePath, out bool startInvulnerable,
        out bool pauseAfterSpaceLoad, out string? screenshotOnSpaceFrame,
        out RenderStartupOverrides renderOverrides, out GraphicsBackend graphicsBackend, out string? error)
    {
        var remaining = new System.Collections.Generic.List<string>();
        startNewGame = false;
        loadSavePath = null;
        startInvulnerable = false;
        pauseAfterSpaceLoad = false;
        screenshotOnSpaceFrame = null;
        graphicsBackend = GraphicsBackend.OpenGL;
        GraphicsBackend? selectedBackend = null;
        bool? invulnerable = null;
        renderOverrides = new RenderStartupOverrides();
        error = null;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg.StartsWith("--renderer-backend=", StringComparison.Ordinal))
            {
                if (selectedBackend.HasValue)
                {
                    error = "--renderer-backend may be specified only once.";
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
                var value = arg["--renderer-backend=".Length..];
                if (value.Equals("opengl", StringComparison.OrdinalIgnoreCase))
                    selectedBackend = GraphicsBackend.OpenGL;
                else if (value.Equals("sdl-gpu-vulkan", StringComparison.OrdinalIgnoreCase))
                    selectedBackend = GraphicsBackend.SDLGpuVulkan;
                else
                {
                    error = "--renderer-backend accepts only 'opengl' or 'sdl-gpu-vulkan'.";
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
            }
            else if (arg == "--new-game")
            {
                if (startNewGame || loadSavePath is not null)
                {
                    error = "Choose only one of --new-game or --load-save.";
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
                startNewGame = true;
            }
            else if (arg == "--load-save" || arg.StartsWith("--load-save=", StringComparison.Ordinal))
            {
                if (startNewGame || loadSavePath is not null)
                {
                    error = "Choose only one of --new-game or --load-save.";
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
                var path = arg == "--load-save" ? (++i < args.Length ? args[i] : null) : arg[12..];
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    error = "--load-save requires an existing savegame path.";
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
                loadSavePath = Path.GetFullPath(path);
            }
            else if (arg.StartsWith("--invulnerable=", StringComparison.Ordinal))
            {
                if (invulnerable.HasValue)
                {
                    error = "--invulnerable may be specified only once.";
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
                var value = arg[15..];
                if (value.Equals("on", StringComparison.OrdinalIgnoreCase))
                    invulnerable = true;
                else if (value.Equals("off", StringComparison.OrdinalIgnoreCase))
                    invulnerable = false;
                else
                {
                    error = "--invulnerable accepts only 'on' or 'off'.";
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
            }
            else if (arg == "--pause-after-space-load")
            {
                if (pauseAfterSpaceLoad)
                {
                    error = "--pause-after-space-load may be specified only once.";
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
                pauseAfterSpaceLoad = true;
            }
            else if (arg.StartsWith("--capture-space-frame=", StringComparison.Ordinal))
            {
                if (screenshotOnSpaceFrame is not null)
                {
                    error = "--capture-space-frame may be specified only once.";
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
                var path = arg["--capture-space-frame=".Length..];
                if (string.IsNullOrWhiteSpace(path) ||
                    !Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
                {
                    error = "--capture-space-frame requires a PNG output path.";
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
                try
                {
                    screenshotOnSpaceFrame = Path.GetFullPath(path);
                }
                catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    error = "--capture-space-frame requires a valid output path.";
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
            }
            else if (arg.StartsWith("--render-", StringComparison.Ordinal))
            {
                if (!renderOverrides.TryParse(arg, out error))
                {
                    remainingArgs = Array.Empty<string>();
                    return false;
                }
            }
            else
            {
                remaining.Add(arg);
            }
        }
        startInvulnerable = invulnerable ?? false;
        graphicsBackend = selectedBackend ?? GraphicsBackend.OpenGL;
        remainingArgs = remaining.ToArray();
        return true;
    }

    private sealed class RenderStartupOverrides
    {
        private readonly HashSet<string> seen = new(StringComparer.Ordinal);
        private bool? normalMaps;
        private bool? surfacePbrMaps;
        private bool? pbrEnvironmentMaps;
        private bool? legacyEnvironmentMaps;
        private bool? pbrDiffuseIbl;
        private bool? generatedTangents;
        private SurfaceMapProfile? surfaceProfile;
        private bool? perPixelLighting;
        private bool? dynamicLighting;
        private int? dynamicLightBudget;
        private int? transientEffectLightBudget;
        private bool? nebulae;
        private bool? starsphere;
        private bool? sunLensGlow;
        private bool? sunLensFlare;
        private bool? sunAmbient;
        private float? sunAmbientStrength;
        private bool? hdr;
        private float? hdrExposure;
        private bool? bloom;
        private bool? depthPrepass;
        private bool? shadows;
        private string? shadowSource;
        private float? shadowBias;
        private bool? ssao;
        private bool? softParticles;
        private bool? profileCapture;
        private bool? profileCaptureManualStart;
        private float? softParticleDistance;
        private float? ssaoRadius;
        private float? ssaoStrength;
        private float? ssaoBias;
        private float? bloomThreshold;
        private float? bloomStrength;
        private float? bloomRadius;
        private float? bloomResolutionScale;
        private int? bloomKernelPairs;
        private bool? projectileBeams;
        private bool? particleEffects;
        private bool? jumpGateEffects;
        private bool? transientEffectLights;
        private bool? weaponMuzzleLights;
        private AntialiasMode? antialias;
        private int? anisotropy;

        public bool TryParse(string argument, out string? error)
        {
            error = null;
            var separator = argument.IndexOf('=');
            if (separator < 0)
            {
                error = $"{argument} requires a value after '='.";
                return false;
            }
            var name = argument[..separator];
            var value = argument[(separator + 1)..];
            if (!seen.Add(name))
            {
                error = $"{name} may be supplied only once.";
                return false;
            }
            bool ParseToggle(out bool parsed)
            {
                if (value.Equals("on", StringComparison.OrdinalIgnoreCase)) { parsed = true; return true; }
                if (value.Equals("off", StringComparison.OrdinalIgnoreCase)) { parsed = false; return true; }
                parsed = false;
                return false;
            }
            switch (name)
            {
                case "--render-normal-maps":
                    if (!ParseToggle(out var maps)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    normalMaps = maps;
                    return true;
                case "--render-surface-pbr-maps":
                    if (!ParseToggle(out var surfacePbr)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    surfacePbrMaps = surfacePbr;
                    return true;
                case "--render-pbr-environment-maps":
                    if (!ParseToggle(out var pbrEnvironment)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    pbrEnvironmentMaps = pbrEnvironment;
                    return true;
                case "--render-legacy-environment-maps":
                    if (!ParseToggle(out var legacyEnvironment)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    legacyEnvironmentMaps = legacyEnvironment;
                    return true;
                case "--render-pbr-diffuse-ibl":
                    if (!ParseToggle(out var diffuseIbl)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    pbrDiffuseIbl = diffuseIbl;
                    return true;
                case "--render-generated-tangents":
                    if (!ParseToggle(out var tangents)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    generatedTangents = tangents;
                    return true;
                case "--render-per-pixel-lighting":
                    if (!ParseToggle(out var lighting)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    perPixelLighting = lighting;
                    return true;
                case "--render-dynamic-lighting":
                    if (!ParseToggle(out var dynamicLights)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    dynamicLighting = dynamicLights;
                    return true;
                case "--render-sun-ambient":
                    if (!ParseToggle(out var sunAmbientEnabled)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    sunAmbient = sunAmbientEnabled;
                    return true;
                case "--render-sun-ambient-strength":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var sunAmbientBlend) &&
                        float.IsFinite(sunAmbientBlend) && sunAmbientBlend is >= 0f and <= 1f)
                    {
                        sunAmbientStrength = sunAmbientBlend;
                        return true;
                    }
                    error = $"{name} accepts a finite number from 0 through 1.";
                    return false;
                case "--render-hdr":
                    if (!ParseToggle(out var hdrEnabled)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    hdr = hdrEnabled;
                    return true;
                case "--render-hdr-exposure":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var exposure) &&
                        float.IsFinite(exposure) && exposure is >= -4f and <= 4f)
                    {
                        hdrExposure = exposure;
                        return true;
                    }
                    error = $"{name} accepts a finite number from -4 through 4 EV.";
                    return false;
                case "--render-bloom":
                    if (!ParseToggle(out var bloomEnabled)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    bloom = bloomEnabled;
                    return true;
                case "--render-depth-prepass":
                    if (!ParseToggle(out var depthPrepassEnabled)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    depthPrepass = depthPrepassEnabled;
                    return true;
                case "--render-shadows":
                    if (!ParseToggle(out var shadowsEnabled)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    shadows = shadowsEnabled;
                    return true;
                case "--render-shadow-bias":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var shadowBiasValue) &&
                        float.IsFinite(shadowBiasValue) && shadowBiasValue is >= 0f and <= 0.02f)
                    {
                        shadowBias = shadowBiasValue;
                        return true;
                    }
                    error = $"{name} accepts a finite number from 0 through 0.02.";
                    return false;
                case "--render-shadow-source":
                    if (string.IsNullOrWhiteSpace(value) || value.Length > 128 || value.Any(char.IsControl))
                    {
                        error = $"{name} accepts 'auto' or a light nickname of at most 128 characters.";
                        return false;
                    }
                    shadowSource = value.Trim();
                    return true;
                case "--render-ssao":
                    if (!ParseToggle(out var ssaoEnabled)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    ssao = ssaoEnabled;
                    return true;
                case "--render-soft-particles":
                    if (!ParseToggle(out var softParticlesEnabled)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    softParticles = softParticlesEnabled;
                    return true;
                case "--render-profile-capture":
                    switch (value.ToLowerInvariant())
                    {
                        case "on":
                            profileCapture = true;
                            profileCaptureManualStart = false;
                            break;
                        case "off":
                            profileCapture = false;
                            profileCaptureManualStart = false;
                            break;
                        case "armed":
                            profileCapture = true;
                            profileCaptureManualStart = true;
                            break;
                        default:
                            error = $"{name} accepts only 'on', 'off', or 'armed'.";
                            return false;
                    }
                    return true;
                case "--render-soft-particle-distance":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var softParticleDistanceValue) &&
                        float.IsFinite(softParticleDistanceValue) && softParticleDistanceValue is >= 0.05f and <= 20f)
                    {
                        softParticleDistance = softParticleDistanceValue;
                        return true;
                    }
                    error = $"{name} accepts a finite number from 0.05 through 20.";
                    return false;
                case "--render-ssao-radius":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ssaoRadiusValue) &&
                        float.IsFinite(ssaoRadiusValue) && ssaoRadiusValue is >= 0.05f and <= 50f)
                    {
                        ssaoRadius = ssaoRadiusValue;
                        return true;
                    }
                    error = $"{name} accepts a finite number from 0.05 through 50.";
                    return false;
                case "--render-ssao-strength":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ssaoStrengthValue) &&
                        float.IsFinite(ssaoStrengthValue) && ssaoStrengthValue is >= 0f and <= 4f)
                    {
                        ssaoStrength = ssaoStrengthValue;
                        return true;
                    }
                    error = $"{name} accepts a finite number from 0 through 4.";
                    return false;
                case "--render-ssao-bias":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ssaoBiasValue) &&
                        float.IsFinite(ssaoBiasValue) && ssaoBiasValue is >= 0.0001f and <= 0.25f)
                    {
                        ssaoBias = ssaoBiasValue;
                        return true;
                    }
                    error = $"{name} accepts a finite number from 0.0001 through 0.25.";
                    return false;
                case "--render-bloom-threshold":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var threshold) &&
                        float.IsFinite(threshold) && threshold is >= 0f and <= 8f)
                    {
                        bloomThreshold = threshold;
                        return true;
                    }
                    error = $"{name} accepts a finite number from 0 through 8.";
                    return false;
                case "--render-bloom-strength":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var strength) &&
                        float.IsFinite(strength) && strength is >= 0f and <= 2f)
                    {
                        bloomStrength = strength;
                        return true;
                    }
                    error = $"{name} accepts a finite number from 0 through 2.";
                    return false;
                case "--render-bloom-radius":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var radius) &&
                        float.IsFinite(radius) && radius is >= 0.25f and <= 4f)
                    {
                        bloomRadius = radius;
                        return true;
                    }
                    error = $"{name} accepts a finite number from 0.25 through 4.";
                    return false;
                case "--render-bloom-resolution-scale":
                    if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var bloomScale) &&
                        float.IsFinite(bloomScale) && bloomScale is >= 0.125f and <= 1f)
                    {
                        bloomResolutionScale = bloomScale;
                        return true;
                    }
                    error = $"{name} accepts a finite number from 0.125 through 1.";
                    return false;
                case "--render-bloom-kernel-pairs":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var kernelPairs) &&
                        kernelPairs is >= 1 and <= 4)
                    {
                        bloomKernelPairs = kernelPairs;
                        return true;
                    }
                    error = $"{name} accepts an integer from 1 through 4.";
                    return false;
                case "--render-dynamic-light-budget":
                    if (int.TryParse(value, out var lightBudget) && lightBudget is 0 or 8 or 16 or 24 or 32)
                    {
                        dynamicLightBudget = lightBudget;
                        return true;
                    }
                    error = $"{name} accepts 0, 8, 16, 24 or 32.";
                    return false;
                case "--render-transient-effect-light-budget":
                    if (int.TryParse(value, out var effectLightBudget) && effectLightBudget is 0 or 32 or 64 or 128)
                    {
                        transientEffectLightBudget = effectLightBudget;
                        return true;
                    }
                    error = $"{name} accepts 0, 32, 64 or 128.";
                    return false;
                case "--render-nebulae":
                    if (!ParseToggle(out var drawNebulae)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    nebulae = drawNebulae;
                    return true;
                case "--render-starsphere":
                    if (!ParseToggle(out var drawStarsphere)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    starsphere = drawStarsphere;
                    return true;
                case "--render-sun-lens-glow":
                    if (!ParseToggle(out var drawSunLensGlow)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    sunLensGlow = drawSunLensGlow;
                    return true;
                case "--render-sun-lens-flare":
                    if (!ParseToggle(out var drawSunLensFlare)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    sunLensFlare = drawSunLensFlare;
                    return true;
                case "--render-projectile-beams":
                    if (!ParseToggle(out var drawProjectileBeams)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    projectileBeams = drawProjectileBeams;
                    return true;
                case "--render-particle-effects":
                    if (!ParseToggle(out var drawParticleEffects)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    particleEffects = drawParticleEffects;
                    return true;
                case "--render-jump-gate-effects":
                    if (!ParseToggle(out var drawJumpGateEffects)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    jumpGateEffects = drawJumpGateEffects;
                    return true;
                case "--render-transient-effect-lights":
                    if (!ParseToggle(out var drawTransientEffectLights)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    transientEffectLights = drawTransientEffectLights;
                    return true;
                case "--render-weapon-muzzle-lights":
                    if (!ParseToggle(out var drawWeaponMuzzleLights)) { error = $"{name} accepts only 'on' or 'off'."; return false; }
                    weaponMuzzleLights = drawWeaponMuzzleLights;
                    return true;
                case "--render-surface-profile":
                    if (Enum.TryParse(value, true, out SurfaceMapProfile profile) && Enum.IsDefined(profile))
                    {
                        surfaceProfile = profile;
                        return true;
                    }
                    error = "--render-surface-profile accepts original, minimal, standard or full.";
                    return false;
                case "--render-antialias":
                    var aaName = value.Replace("-", "", StringComparison.Ordinal);
                    if (Enum.TryParse(aaName, true, out AntialiasMode aa) && Enum.IsDefined(aa))
                    {
                        antialias = aa;
                        return true;
                    }
                    error = "--render-antialias has an unsupported value; use --help for accepted modes.";
                    return false;
                case "--render-anisotropy":
                    if (int.TryParse(value, out var level) && level is 0 or 2 or 4 or 8 or 16)
                    {
                        anisotropy = level;
                        return true;
                    }
                    error = "--render-anisotropy accepts 0, 2, 4, 8 or 16.";
                    return false;
                default:
                    error = $"Unknown render option: {name}. Use --help for supported options.";
                    return false;
            }
        }

        public void Apply(GameConfig config)
        {
            var settings = config.Settings;
            if (normalMaps.HasValue) settings.SurfaceNormalMapsEnabled = normalMaps.Value;
            if (surfacePbrMaps.HasValue) settings.SurfacePbrMapsEnabled = surfacePbrMaps.Value;
            if (pbrEnvironmentMaps.HasValue) settings.PbrEnvironmentMapsEnabled = pbrEnvironmentMaps.Value;
            if (legacyEnvironmentMaps.HasValue) settings.RenderLegacyEnvironmentMaps = legacyEnvironmentMaps.Value;
            if (pbrDiffuseIbl.HasValue) settings.PbrDiffuseIblEnabled = pbrDiffuseIbl.Value;
            if (generatedTangents.HasValue) settings.SurfaceGeneratedTangentsEnabled = generatedTangents.Value;
            if (surfaceProfile.HasValue) settings.SurfaceProfile = surfaceProfile.Value;
            if (perPixelLighting.HasValue) settings.PerPixelLighting = perPixelLighting.Value;
            if (dynamicLighting.HasValue) settings.DynamicLighting = dynamicLighting.Value;
            if (dynamicLightBudget.HasValue) settings.DynamicLightBudget = dynamicLightBudget.Value;
            if (transientEffectLightBudget.HasValue) settings.TransientEffectLightBudget = transientEffectLightBudget.Value;
            if (nebulae.HasValue) settings.RenderNebulae = nebulae.Value;
            if (starsphere.HasValue) settings.RenderStarsphere = starsphere.Value;
            if (sunLensGlow.HasValue) settings.RenderSunLensGlow = sunLensGlow.Value;
            if (sunLensFlare.HasValue) settings.RenderSunLensFlare = sunLensFlare.Value;
            if (sunAmbient.HasValue) settings.RenderSunAmbient = sunAmbient.Value;
            if (sunAmbientStrength.HasValue) settings.RenderSunAmbientStrength = sunAmbientStrength.Value;
            if (hdr.HasValue) settings.RenderHdr = hdr.Value;
            if (hdrExposure.HasValue) settings.HdrExposure = hdrExposure.Value;
            if (bloom.HasValue) settings.RenderBloom = bloom.Value;
            if (depthPrepass.HasValue) settings.RenderDepthPrepass = depthPrepass.Value;
            if (shadows.HasValue) settings.RenderShadows = shadows.Value;
            if (shadowSource is not null) settings.RenderShadowSource = shadowSource;
            if (shadowBias.HasValue) settings.RenderShadowBias = shadowBias.Value;
            if (ssao.HasValue) settings.RenderSsao = ssao.Value;
            if (softParticles.HasValue) settings.RenderSoftParticles = softParticles.Value;
            if (profileCapture.HasValue) settings.RenderProfileCapture = profileCapture.Value;
            if (profileCaptureManualStart.HasValue)
                settings.RenderProfileCaptureManualStart = profileCaptureManualStart.Value;
            if (softParticleDistance.HasValue) settings.SoftParticleDistance = softParticleDistance.Value;
            if (ssaoRadius.HasValue) settings.SsaoRadius = ssaoRadius.Value;
            if (ssaoStrength.HasValue) settings.SsaoStrength = ssaoStrength.Value;
            if (ssaoBias.HasValue) settings.SsaoBias = ssaoBias.Value;
            if (bloomThreshold.HasValue) settings.BloomThreshold = bloomThreshold.Value;
            if (bloomStrength.HasValue) settings.BloomStrength = bloomStrength.Value;
            if (bloomRadius.HasValue) settings.BloomRadius = bloomRadius.Value;
            if (bloomResolutionScale.HasValue) settings.BloomResolutionScale = bloomResolutionScale.Value;
            if (bloomKernelPairs.HasValue) settings.BloomKernelPairs = bloomKernelPairs.Value;
            if (projectileBeams.HasValue) settings.RenderProjectileBeams = projectileBeams.Value;
            if (particleEffects.HasValue) settings.RenderParticleEffects = particleEffects.Value;
            if (jumpGateEffects.HasValue) settings.RenderJumpGateEffects = jumpGateEffects.Value;
            if (transientEffectLights.HasValue) settings.RenderTransientEffectLights = transientEffectLights.Value;
            if (weaponMuzzleLights.HasValue) settings.RenderWeaponMuzzleLights = weaponMuzzleLights.Value;
            if (antialias.HasValue) settings.Antialias = (int)antialias.Value;
            if (anisotropy.HasValue) settings.Anisotropy = anisotropy.Value;

            foreach (var option in seen)
            {
                var key = option switch
                {
                    "--render-normal-maps" => "surface_normal_maps",
                    "--render-surface-pbr-maps" => "surface_pbr_maps",
                    "--render-pbr-environment-maps" => "pbr_environment_maps",
                    "--render-pbr-diffuse-ibl" => "pbr_diffuse_ibl",
                    "--render-generated-tangents" => "surface_generated_tangents",
                    "--render-per-pixel-lighting" => "per_pixel_lighting",
                    "--render-dynamic-lighting" => "dynamic_lighting",
                    "--render-dynamic-light-budget" => "dynamic_light_budget",
                    "--render-transient-effect-light-budget" => "transient_effect_light_budget",
                    "--render-surface-profile" => "surface_profile",
                    "--render-antialias" => "antialias",
                    "--render-anisotropy" => "anisotropy",
                    "--render-profile-capture" => null,
                    _ when option.StartsWith("--render-", StringComparison.Ordinal) =>
                        option[2..].Replace('-', '_'),
                    _ => null
                };
                if (key is not null)
                    config.MarkRendererOptionExplicit(key);
            }
        }
    }

#if DEBUG
    private static bool TryParseArguments(string[] args, out string? configPath, out string? email,
        out string? password, out string? character, out string? error)
    {
        configPath = email = password = character = error = null;
        string? credentialsFile = null;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--credentials-file=", StringComparison.Ordinal))
            {
                if (credentialsFile is not null) { error = "--credentials-file may be supplied only once."; return false; }
                credentialsFile = arg["--credentials-file=".Length..];
            }
            else if (arg.StartsWith("--email=", StringComparison.Ordinal))
            {
                if (email is not null) { error = "--email may be supplied only once."; return false; }
                email = arg[8..];
            }
            else if (arg.StartsWith("--password=", StringComparison.Ordinal))
            {
                if (password is not null) { error = "--password may be supplied only once."; return false; }
                password = arg[11..];
            }
            else if (arg.StartsWith("--character=", StringComparison.Ordinal))
            {
                if (character is not null) { error = "--character may be supplied only once."; return false; }
                character = arg[12..];
            }
            else if (arg.StartsWith("--language=", StringComparison.Ordinal))
            {
                // Consumed by the main argument parser; ignored here.
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                error = "Unknown option. Use --credentials-file=... or --email=... --password=..., and optionally --character=... .";
                return false;
            }
            else if (configPath is null)
            {
                configPath = arg;
            }
            else
            {
                error = "Only one client configuration path may be supplied.";
                return false;
            }
        }

        if (credentialsFile is not null)
        {
            if (email is not null || password is not null)
            {
                error = "Use either --credentials-file or --email/--password, not both.";
                return false;
            }
            try
            {
                if (string.IsNullOrWhiteSpace(credentialsFile))
                {
                    error = "Credentials file is missing or has an invalid size.";
                    return false;
                }
                var info = new FileInfo(credentialsFile);
                if (!info.Exists || info.Length is 0 or > 16_384)
                {
                    error = "Credentials file is missing or has an invalid size.";
                    return false;
                }
                foreach (var line in File.ReadLines(credentialsFile))
                {
                    var separator = line.IndexOf(": ", StringComparison.Ordinal);
                    if (separator < 0) continue;
                    var key = line[..separator];
                    var value = line[(separator + 2)..];
                    if (key == "Email" && email is null) email = value;
                    else if (key == "Password" && password is null) password = value;
                    else if (key is "Email" or "Password")
                    {
                        error = "Credentials file contains duplicate fields.";
                        return false;
                    }
                }
            }
            catch (IOException)
            {
                error = "Credentials file could not be read.";
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                error = "Credentials file could not be read.";
                return false;
            }
            catch (ArgumentException)
            {
                error = "Credentials file could not be read.";
                return false;
            }
        }

        if ((email is null) != (password is null) ||
            (email is not null && string.IsNullOrWhiteSpace(email)) ||
            (password is not null && string.IsNullOrWhiteSpace(password)))
        {
            error = "--email and --password must both be supplied with non-empty values.";
            return false;
        }
        if ((character is not null && string.IsNullOrWhiteSpace(character)) ||
            (character is not null && email is null))
        {
            error = "--character requires a non-empty name and both login options.";
            return false;
        }
        return true;
    }
#endif
}
