using System;
using System.Buffers.Binary;
using System.IO;
using LibreLancer;
using LibreLancer.Graphics;
using LibreLancer.ImageLib;
using LibreLancer.Platforms;

namespace lancer;

internal static class GlRgtcFallbackSmoke
{
    public static int Run()
    {
        try
        {
            var game = new SmokeGame();
            game.Run();
            return game.ExitCode;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"GL RGTC fallback smoke failed: {exception}");
            return 1;
        }
    }

    private sealed class SmokeGame() : Game(96, 64, false, GameConfiguration.SDL(GraphicsBackend.OpenGL))
    {
        private const int TextureWidth = 5;
        private const int TextureHeight = 3;
        private Texture2D? texture;
        private byte[] expected = [];
        public int ExitCode { get; private set; } = 1;

        protected override void Load()
        {
            if (!string.Equals(Renderer?.Split(' ')[0], "OpenGL", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Expected OpenGL renderer, got '{Renderer}'.");
            if (RenderContext.HasFeature(GraphicsFeature.RGTC))
                throw new InvalidOperationException("RGTC is still enabled; set librelancer_norgtc=1 before startup.");

            var dds = CreateBc5Dds();
            expected = Rgtc.Decompress(SurfaceFormat.Rgtc2, TextureWidth, TextureHeight,
                dds.AsSpan(128));
            using var stream = new MemoryStream(dds, writable: false);
            texture = DDS.FromStream(RenderContext, stream) as Texture2D
                      ?? throw new InvalidOperationException("Synthetic BC5 DDS did not create a 2D texture.");
            Console.WriteLine($"GL RGTC fallback active: {RenderContext.HasFeature(GraphicsFeature.RGTC)}; " +
                              $"renderer={Renderer}; synthetic BC5={TextureWidth}x{TextureHeight}.");
        }

        protected override void Draw(double elapsed)
        {
            RenderContext.ReplaceViewport(0, 0, Width, RenderContext.DrawableSize.Y);
            RenderContext.ClearColor = Color4.Black;
            RenderContext.ClearAll();
            var drawList = RenderContext.Renderer2D.CreateDrawList();
            drawList.DrawImageStretched(texture!, new Rectangle(0, 0, TextureWidth, TextureHeight), Color4.White);
            drawList.Render();
            RenderContext.RenderTarget = null;

            var width = Width;
            var height = RenderContext.DrawableSize.Y;
            var pixels = new Bgra8[checked(width * height)];
            RenderContext.ReadBackbuffer(pixels, width, height);
            for (var y = 0; y < TextureHeight; y++)
            for (var x = 0; x < TextureWidth; x++)
            {
                var readbackY = RenderContext.ReadbackIsBottomUp ? height - 1 - y : y;
                var actual = pixels[checked(readbackY * width + x)];
                var expectedOffset = checked((y * TextureWidth + x) * 4);
                if (actual.B != expected[expectedOffset] || actual.G != expected[expectedOffset + 1] ||
                    actual.R != expected[expectedOffset + 2] || actual.A != expected[expectedOffset + 3])
                    throw new InvalidOperationException($"Fallback pixel ({x},{y}) mismatch: " +
                                                        $"GPU BGRA=({actual.B},{actual.G},{actual.R},{actual.A}), " +
                                                        $"CPU BGRA=({expected[expectedOffset]},{expected[expectedOffset + 1]}," +
                                                        $"{expected[expectedOffset + 2]},{expected[expectedOffset + 3]}).");
            }

            Console.WriteLine("Forced no-RGTC OpenGL upload and sampled backbuffer readback matched CPU BC5 expansion at all 15 pixels.");
            ExitCode = 0;
            texture?.Dispose();
            texture = null;
            Exit();
        }

        private static byte[] CreateBc5Dds()
        {
            var data = new byte[128 + 32];
            "DDS "u8.CopyTo(data);
            void Set(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset), value);
            Set(4, 124);
            Set(8, 0x81007); // caps, dimensions, pixel format, linear size
            Set(12, TextureHeight);
            Set(16, TextureWidth);
            Set(20, 32);
            Set(76, 32);
            Set(80, 4); // FOURCC
            Set(84, 0x32495441); // ATI2 / BC5
            Set(108, 0x1000); // texture
            // Two 4x4 BC5 blocks. All texels select endpoint zero in each channel.
            data[128] = 220; data[129] = 20;
            data[136] = 180; data[137] = 10;
            data[144] = 80; data[145] = 30;
            data[152] = 40; data[153] = 5;
            return data;
        }
    }
}
