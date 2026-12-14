using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using LibreLancer;
using LibreLancer.Data;
using LibreLancer.Fx;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Primitives;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Platforms;
using LibreLancer.Render;
using LibreLancer.Render.Materials;
using LibreLancer.Resources;
using LibreLancer.Utf.Mat;
using LibreLancer.Utf.Vms;


namespace lancer;

/// <summary>
/// Draws one full-screen quad with a real BasicMaterial of type DcDtOcOt and a vertical
/// alpha gradient, then prints the readback column. Run once per backend and compare.
/// </summary>
internal static class SdlGpuMaterialProbe
{
    private const string GradientName = "probe_gradient";

    public static int Run(GraphicsBackend backend)
    {
        try
        {
            var game = new MaterialProbeGame(backend);
            game.ScreenshotSave = game.OnScreenshot;
            game.Run();
            return game.ExitCode;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Material probe failed: {exception}");
            return 1;
        }
    }

    /// <summary>Minimal ResourceManager that only serves textures for BasicMaterial lookups.</summary>
    private sealed class ProbeResourceManager : ResourceManager
    {
        private readonly Dictionary<string, Texture?> textures = new();

        public ProbeResourceManager() : base(LibreLancer.Data.IO.FileSystem.FromPath(Environment.CurrentDirectory))
        {
        }

        public void Register(string name, Texture texture) => textures[name] = texture;

        public override Dictionary<string, Texture?> TextureDictionary => textures;
        public override Dictionary<uint, Material?> MaterialDictionary => new();
        public override Dictionary<string, TexFrameAnimation?> AnimationDictionary => new();
        public override VertexResource AllocateVertices(FVFVertex format, byte[] vertices, ushort[] indices) =>
            throw new NotSupportedException("Material probe does not allocate vertex resources.");
        public override QuadSphere GetQuadSphere(int slices) =>
            throw new NotSupportedException("Material probe does not use quad spheres.");
        public override OpenCylinder GetOpenCylinder(int slices) =>
            throw new NotSupportedException("Material probe does not use cylinders.");
        public override Texture? FindTexture(string name) => textures.TryGetValue(name, out var t) ? t : null;
        public override ImageResource? FindImage(string name) => null;
        public override Material? FindMaterial(uint materialId) => null;
        public override VMeshResource? FindMesh(uint vMeshLibId) => null;
        public override VMeshData? FindMeshData(uint vMeshLibId) => null;
        public override ModelResource? GetDrawable(string? filename, MeshLoadMode loadMode = MeshLoadMode.GPU) => null;
        public override void LoadResourceFile(string? filename, MeshLoadMode loadMode = MeshLoadMode.GPU) { }
        public override ParticleLibrary? GetParticleLibrary(string? filename) => null;
        public override bool TryGetShape(string name, out TextureShape? textureShape)
        {
            textureShape = null;
            return false;
        }
        public override bool TryGetFrameAnimation(string name, out TexFrameAnimation anim)
        {
            anim = null!;
            return false;
        }
    }

    private unsafe struct WorldSource
    {
        public Matrix4x4 World;
        public Matrix4x4 Normal;
    }

    private sealed class MaterialProbeGame(GraphicsBackend backend) : Game(64, 64, false,
        GameConfiguration.SDL(backend))
    {
        private ProbeResourceManager? resources;
        private BasicMaterial? material;
        private VertexBuffer? quad;
        private bool drawn;
        public int ExitCode { get; private set; } = 1;

        protected override void Load()
        {
            LibreLancer.Shaders.AllShaders.Compile(RenderContext);
            resources = new ProbeResourceManager();
            // 4 texels wide, 64 tall: alpha ramps from 0 at the top to 255 at the bottom.
            var texture = new Texture2D(RenderContext, 4, 64, false, SurfaceFormat.Bgra8);
            var data = new byte[4 * 64 * 4];
            for (var y = 0; y < 64; y++)
            for (var x = 0; x < 4; x++)
            {
                var i = (y * 4 + x) * 4;
                data[i] = 0;        // B
                data[i + 1] = 200;  // G
                data[i + 2] = 255;  // R
                data[i + 3] = (byte)(y * 255 / 63); // A
            }
            texture.SetData(data);
            resources.Register(GradientName, texture);

            material = new BasicMaterial("DcDtOcOt", resources)
            {
                DtSampler = GradientName,
                OcEnabled = true,
                Oc = 1f,
                Dc = Color4.White,
                OpacityMultiplier = 1f,
            };

            // Same vertex format as the HUD gauge fill meshes (FVF XYZ, TEX1): position and one UV set.
            var vertexType = new FVFVertex(D3DFVF.XYZ | D3DFVF.TEX1);
            quad = new VertexBuffer(RenderContext, vertexType, 6);
            var floats = new float[]
            {
                -1, -1, 0, 0, 1,
                 1, -1, 0, 1, 1,
                 1,  1, 0, 1, 0,
                -1, -1, 0, 0, 1,
                 1,  1, 0, 1, 0,
                -1,  1, 0, 0, 0,
            };
            // Diagnostic depth control: LANCER_PROBE_Z sets the quad depth (default 0).
            var probeZ = float.Parse(Environment.GetEnvironmentVariable("LANCER_PROBE_Z") ?? "0",
                System.Globalization.CultureInfo.InvariantCulture);
            for (var v = 0; v < 6; v++)
                floats[v * 5 + 2] = probeZ;
            var raw = new byte[floats.Length * sizeof(float)];
            Buffer.BlockCopy(floats, 0, raw, 0, raw.Length);
            quad.SetData<byte>(raw);
        }

        protected override void Draw(double elapsed)
        {
            if (drawn || material == null || quad == null)
                return;
            drawn = true;
            RenderContext.ReplaceViewport(0, 0, Width, RenderContext.DrawableSize.Y);
            RenderContext.ClearColor = Color4.Magenta;
            RenderContext.ClearAll();
            RenderContext.SetIdentityCamera();
            RenderContext.Cull = false;
            RenderContext.DepthEnabled = false;

            unsafe
            {
                var source = new WorldSource { World = Matrix4x4.Identity, Normal = Matrix4x4.Identity };
                var handle = new WorldMatrixHandle
                {
                    Source = (Matrix4x4*)&source,
                    ID = ulong.MaxValue,
                };
                material.World = handle;
                material.MaterialAnim = null;
                var lights = Lighting.Empty;
                material.Use(RenderContext, quad.VertexType, ref lights, 0);
                quad.Draw(PrimitiveTypes.TriangleList, 0, 2);
                material.AfterDraw(RenderContext);
            }
            Screenshot("sdl-gpu-material-probe");
        }

        public void OnScreenshot(string? filename, int width, int height, Bgra8[] pixels)
        {
            Console.WriteLine($"MATERIALPROBE backend={backend} size={width}x{height}");
            var column = width / 2;
            for (var y = 0; y < height; y += 8)
            {
                var row = backend == GraphicsBackend.OpenGL ? height - 1 - y : y;
                var p = pixels[row * width + column];
                Console.WriteLine($"MATERIALPROBE y={y} rgba={p.R},{p.G},{p.B},{p.A}");
            }
            ExitCode = 0;
            Exit();
        }
    }
}
