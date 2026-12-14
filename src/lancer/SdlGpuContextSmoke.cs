using System;
using System.Numerics;
using System.Text;
using LibreLancer;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Text;
using LibreLancer.Platforms;

namespace lancer;

/// <summary>Exercises an IRenderContext, presentation target and screenshot readback.</summary>
internal static class SdlGpuContextSmoke
{
    public static int Run(GraphicsBackend backend = GraphicsBackend.SDLGpuVulkan)
    {
        try
        {
            var game = new ContextSmokeGame(backend);
            game.ScreenshotSave = game.OnScreenshot;
            game.Run();
            return game.ExitCode;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Render-context smoke failed: {exception}");
            return 1;
        }
    }

    private sealed class ContextSmokeGame(GraphicsBackend backend) : Game(96, 64, false,
        GameConfiguration.SDL(backend))
    {
        private readonly bool matchedLdr = Environment.GetEnvironmentVariable("LANCER_RENDER_CONTEXT_MATCHED_LDR") == "1";
        private AntialiasMode aaMode;
        private static readonly Color4 expected = Color4.Magenta;
        private Texture2D? uiTexture;
        private Texture2D? aaEdgeTexture;
        private AntialiasTarget? activeAntialiasTarget;
        private int phase;
        private int resizeWaitFrames;
        private double resizeWaitSeconds;
        private bool pendingNoAaProbe;
        private Bgra8[]? hdrSmaaFrame;
        private int hdrSmaaFrameWidth;
        private int hdrSmaaFrameHeight;
        private int minimizedWaitFrames;
        private double minimizedWaitSeconds;
        private int ssaoPassEnds;
        public int ExitCode { get; private set; } = 1;

        protected override void Load()
        {
            var expectedRenderer = backend == GraphicsBackend.SDLGpuVulkan
                ? string.Equals(Renderer, "vulkan", StringComparison.OrdinalIgnoreCase)
                : Renderer?.StartsWith("OpenGL", StringComparison.OrdinalIgnoreCase) == true;
            if (!expectedRenderer)
                throw new InvalidOperationException($"Renderer backend {backend} was requested but the active renderer is '{Renderer}'.");
            var defaultAaMode = matchedLdr
                ? AntialiasMode.SMAALow
                : backend == GraphicsBackend.OpenGL ? AntialiasMode.MSAA2x : AntialiasMode.SMAALow;
            aaMode = ParseAaMode(Environment.GetEnvironmentVariable("LANCER_RENDER_CONTEXT_AA"), defaultAaMode);
            if (matchedLdr && aaMode is not (AntialiasMode.SMAALow or AntialiasMode.SMAAMedium or
                AntialiasMode.SMAAHigh or AntialiasMode.SMAAUltra))
                throw new InvalidOperationException("Matched-LDR context probes require an SMAA mode.");
            Console.WriteLine($"Render-context antialiasing mode: {aaMode}.");
            uiTexture = new Texture2D(RenderContext, 4, 4, false, SurfaceFormat.Bgra8);
            aaEdgeTexture = new Texture2D(RenderContext, 1, 1, false, SurfaceFormat.Bgra8);
            aaEdgeTexture.SetData(new byte[] { 255, 255, 255, 255 });
            uiTexture.SetData(new byte[]
            {
                0, 0, 255, 255, 0, 0, 255, 255, 0, 255, 0, 255, 0, 255, 0, 255,
                0, 0, 255, 255, 0, 0, 255, 255, 0, 255, 0, 255, 0, 255, 0, 255,
                255, 0, 0, 255, 255, 0, 0, 255, 255, 255, 255, 255, 255, 255, 255, 255,
                255, 0, 0, 255, 255, 0, 0, 255, 255, 255, 255, 255, 255, 255, 255, 255
            });
            RenderContext.ClearColor = expected;
            Console.WriteLine($"Live {backend} IRenderContext renderer: {Renderer}; " +
                              $"sampled S3TC={RenderContext.HasFeature(GraphicsFeature.S3TC)}, " +
                              $"sampled RGTC={RenderContext.HasFeature(GraphicsFeature.RGTC)}.");
        }

        protected override void Draw(double elapsed)
        {
            if (phase == 0)
            {
                RenderContext.ReplaceViewport(0, 0, Width, RenderContext.DrawableSize.Y);
                RenderContext.ClearColor = expected;
                RenderContext.ClearAll();
                DrawUiProbe();
                Screenshot("sdl-gpu-context-smoke-initial");
                return;
            }
            if (phase == 1)
            {
                // Window-manager state changes arrive on wall-clock time; see the resize wait below.
                minimizedWaitFrames++;
                minimizedWaitSeconds += elapsed;
                if (minimizedWaitSeconds > 10)
                    throw new TimeoutException("Render-context smoke window did not enter the minimized state.");
                if (!IsWindowMinimizedForSmoke())
                    return;

                RenderContext.ClearColor = Color4.Black;
                RenderContext.ClearAll();
                var drawable = RenderContext.DrawableSize;
                var readbackSucceeded = false;
                var readbackWidth = Math.Max(1, drawable.X);
                var readbackHeight = Math.Max(1, drawable.Y);
                try
                {
                    RenderContext.ReadBackbuffer(new Bgra8[checked(readbackWidth * readbackHeight)],
                        readbackWidth, readbackHeight);
                    readbackSucceeded = true;
                }
                catch (InvalidOperationException exception) when
                    (exception.Message.Contains("not drawable", StringComparison.Ordinal))
                {
                }
                Console.WriteLine(readbackSucceeded
                    ? $"Minimized render-context window remained drawable at {drawable.X}x{drawable.Y}; clear/readback completed."
                    : $"Minimized render-context frame skipped cleanly at drawable {drawable.X}x{drawable.Y}.");

                SetWindowMinimizedForSmoke(false);
                SetWindowSizeForSmoke(128, 80);
                phase = 2;
                resizeWaitFrames = 0;
                return;
            }
            if (phase == 4 && pendingNoAaProbe)
            {
                // In-process control: the same resized HDR fixture without antialiasing.
                pendingNoAaProbe = false;
                RenderContext.ReplaceViewport(0, 0, Width, RenderContext.DrawableSize.Y);
                RenderContext.ClearColor = expected;
                RenderContext.ClearAll();
                DrawUiProbe();
                Screenshot("sdl-gpu-context-smoke-hdr-no-aa");
                return;
            }
            if (phase != 2)
                return;
            // Window-manager resize acknowledgements arrive on wall-clock time, not frame count:
            // an uncapped Vulkan loop can reach a frame budget in well under a second.
            resizeWaitSeconds += elapsed;
            resizeWaitFrames++;
            if (resizeWaitSeconds > 10)
                throw new TimeoutException($"Render-context presentation target resize timed out after {resizeWaitFrames} frames " +
                                            $"({resizeWaitSeconds:F2}s): {GetWindowSizeForSmoke()}, " +
                                            $"drawable={RenderContext.DrawableSize.X}x{RenderContext.DrawableSize.Y}.");
            if (Width != 128 || RenderContext.DrawableSize.Y != 80)
                return;
            Console.WriteLine($"Render-context resize applied after {resizeWaitFrames} frames ({resizeWaitSeconds:F2}s).");
            RenderContext.ReplaceViewport(0, 0, Width, RenderContext.DrawableSize.Y);
            RenderContext.ClearColor = expected;
            RenderContext.ClearAll();
            DrawUiProbe();
            phase = 3;
            Screenshot("sdl-gpu-context-smoke-resized");
        }

        public void OnScreenshot(string? filename, int width, int height, Bgra8[] pixels)
        {
            var dumpPath = Environment.GetEnvironmentVariable("LANCER_SDL_GPU_SMOKE_DUMP_PREFIX");
            if (!string.IsNullOrEmpty(dumpPath) && pixels.Length >= checked(width * height))
            {
                var bytes = new byte[checked(width * height * 4)];
                for (var i = 0; i < width * height; i++)
                {
                    bytes[i * 4] = pixels[i].B;
                    bytes[i * 4 + 1] = pixels[i].G;
                    bytes[i * 4 + 2] = pixels[i].R;
                    bytes[i * 4 + 3] = pixels[i].A;
                }
                System.IO.File.WriteAllBytes($"{dumpPath}-{width}x{height}-phase{phase}.bgra", bytes);
            }
            if (phase == 3 && !matchedLdr && backend == GraphicsBackend.SDLGpuVulkan && ssaoPassEnds != 1)
                throw new InvalidOperationException($"SSAO pass completed {ssaoPassEnds} times, expected once.");
            var completedTarget = activeAntialiasTarget;
            activeAntialiasTarget = null;
            if (completedTarget?.SmaaEdgesTextureForSmoke is { } smaaEdges &&
                completedTarget.SmaaBlendTextureForSmoke is { } smaaBlend)
            {
                Console.WriteLine($"SMAA intermediate readback at {width}x{height}: " +
                                  $"edge hash {HashSmaaTexture(smaaEdges, width, height):X8}, " +
                                  $"weight hash {HashSmaaTexture(smaaBlend, width, height):X8}, " +
                                  $"edge-region hash {HashSmaaTexture(smaaEdges, width, height, 0, 32, 40, 62):X8}, " +
                                  $"weight-region hash {HashSmaaTexture(smaaBlend, width, height, 0, 32, 40, 62):X8}.");
                Console.WriteLine($"SMAA edge-map rows: {DescribeSmaaEdgeRows(smaaEdges, width, height)}.");
            }
            if (completedTarget?.SmaaInputTextureForSmoke is { } skippedSmaaInput &&
                skippedSmaaInput.Format != SurfaceFormat.Bgra8)
            {
                Console.WriteLine($"SMAA scene input readback skipped: input format {skippedSmaaInput.Format} " +
                                  "is HDR and is not read as Bgra8.");
            }
            if (completedTarget?.SmaaInputTextureForSmoke is { } smaaInput &&
                smaaInput.Format == SurfaceFormat.Bgra8)
            {
                var inputPixels = new Bgra8[checked(width * height)];
                smaaInput.GetData(inputPixels);
                var inputDiagonalBlendPixels = 0;
                for (var y = 37; y <= 57; y++)
                {
                    var edgeX = 34f - ((y - 36f) * 30f / 22f);
                    var minX = Math.Max(4, (int)MathF.Floor(edgeX) - 2);
                    var maxX = Math.Min(34, (int)MathF.Ceiling(edgeX) + 2);
                    var row = backend == GraphicsBackend.OpenGL ? height - 1 - y : y;
                    for (var x = minX; x <= maxX; x++)
                    {
                        var pixel = inputPixels[checked(row * width + x)];
                        if (pixel.R > 240 && pixel.B > 240 && pixel.G is > 4 and < 251 && pixel.A == 255)
                            inputDiagonalBlendPixels++;
                    }
                }
                var inputHash = 2166136261u;
                for (var y = 0; y < height; y++)
                {
                    var row = backend == GraphicsBackend.OpenGL ? height - 1 - y : y;
                    for (var x = 0; x < width; x++)
                    {
                        var pixel = inputPixels[checked(row * width + x)];
                        unchecked
                        {
                            inputHash = (inputHash ^ pixel.R) * 16777619u;
                            inputHash = (inputHash ^ pixel.G) * 16777619u;
                            inputHash = (inputHash ^ pixel.B) * 16777619u;
                            inputHash = (inputHash ^ pixel.A) * 16777619u;
                        }
                    }
                }
                var edgeInputHash = 2166136261u;
                for (var y = 32; y <= 62; y++)
                {
                    var row = backend == GraphicsBackend.OpenGL ? height - 1 - y : y;
                    for (var x = 0; x <= 40; x++)
                    {
                        var pixel = inputPixels[checked(row * width + x)];
                        unchecked
                        {
                            edgeInputHash = (edgeInputHash ^ pixel.R) * 16777619u;
                            edgeInputHash = (edgeInputHash ^ pixel.G) * 16777619u;
                            edgeInputHash = (edgeInputHash ^ pixel.B) * 16777619u;
                            edgeInputHash = (edgeInputHash ^ pixel.A) * 16777619u;
                        }
                    }
                }
                Console.WriteLine($"SMAA scene input readback at {width}x{height}: " +
                                  $"center {inputPixels[checked((height / 2) * width + width / 2)]}, " +
                                  $"diagonal blended pixels {inputDiagonalBlendPixels}, " +
                                  $"canonical input hash {inputHash:X8}, " +
                                  $"edge-region input hash {edgeInputHash:X8}.");
            }
            completedTarget?.Dispose();
            if (width < 1 || height < 1 || pixels.Length < checked(width * height))
                throw new InvalidOperationException($"SDL_GPU screenshot returned invalid dimensions {width}x{height}.");
            Bgra8 ReadPixel(int x, int y)
            {
                var row = backend == GraphicsBackend.OpenGL ? height - 1 - y : y;
                return pixels[checked(row * width + x)];
            }
            Console.WriteLine($"SMAA output edge-region hash: " +
                              $"{HashSmaaPixels(pixels, width, height, 0, 32, 40, 62):X8}.");
            Console.WriteLine($"SMAA output edge rows: {DescribeSmaaOutputRows(pixels, width, height)}.");
            var center = ReadPixel(width / 2, height / 2);
            var corner = ReadPixel(0, 0);
            var topLeft = ReadPixel(14, 14);
            var topRight = ReadPixel(26, 14);
            var bottomLeft = ReadPixel(14, 26);
            var bottomRight = ReadPixel(26, 26);
            var diagonalBlendPixels = 0;
            for (var y = 37; y <= 57; y++)
            {
                var edgeX = 34f - ((y - 36f) * 30f / 22f);
                var minX = Math.Max(4, (int)MathF.Floor(edgeX) - 2);
                var maxX = Math.Min(34, (int)MathF.Ceiling(edgeX) + 2);
                for (var x = minX; x <= maxX; x++)
                {
                    var pixel = ReadPixel(x, y);
                    if (pixel.R > 240 && pixel.B > 240 && pixel.G is > 4 and < 251 && pixel.A == 255)
                        diagonalBlendPixels++;
                }
            }
            var toneMapped = !matchedLdr && backend == GraphicsBackend.SDLGpuVulkan && width == 128;
            var bloomProbe = ReadPixel(Math.Min(width - 1, width / 2 + 20), height / 2);
            var ssaoEdgeProbe = ReadPixel(46, 52);
            var ssaoInteriorProbe = ReadPixel(24, 52);
            var whiteGlyphPixels = 0;
            var limeGlyphPixels = 0;
            for (var y = 8; y < Math.Min(height, 34); y++)
            for (var x = 64; x < Math.Min(width, 96); x++)
            {
                var pixel = ReadPixel(x, y);
                if (x < 76 && pixel.R > 180 && pixel.G > 180 && pixel.B > 180)
                    whiteGlyphPixels++;
                if (x >= 76 && pixel.G > 150 && pixel.R < 80 && pixel.B < 80)
                    limeGlyphPixels++;
            }
            var validCenter = toneMapped
                ? center.R < 20 && center.G > 200 && center.B < 20 && center.A == 255
                : IsColor(center, 0, 255, 0);
            var validCorner = toneMapped
                ? corner.R < 30 && corner.G < 30 && corner.B < 30 && corner.A == 255
                : IsColor(corner, 255, 0, 255);
            if (!validCenter || !validCorner ||
                !IsColor(topLeft, 255, 0, 0) || !IsColor(topRight, 0, 255, 0) ||
                !IsColor(bottomLeft, 0, 0, 255) || !IsColor(bottomRight, 255, 255, 255) ||
                whiteGlyphPixels < 4 || limeGlyphPixels < 4 || (!toneMapped && diagonalBlendPixels == 0) ||
                toneMapped && (bloomProbe.G < 2 || ssaoEdgeProbe.R + 2 >= ssaoInteriorProbe.R))
                throw new InvalidOperationException(
                    $"Render-context 2D UI readback at {width}x{height}: center {center}, corner {corner}, " +
                    $"textured quadrants TL {topLeft}, TR {topRight}, BL {bottomLeft}, BR {bottomRight}; " +
                    $"white/lime glyph pixels {whiteGlyphPixels}/{limeGlyphPixels}, diagonal blend pixels " +
                    $"{diagonalBlendPixels} ({aaMode}), bloom probe {bloomProbe}, " +
                    $"SSAO edge/interior {ssaoEdgeProbe}/{ssaoInteriorProbe}; " +
                    "expected green over magenta, red/green/blue/white texture quadrants, and regular plus " +
                    "bold italic rich-text spans.");
            if (phase == 0)
            {
                if (width != 96 || height != 64)
                    throw new InvalidOperationException($"Initial render-context screenshot size was {width}x{height}, expected 96x64.");
                Console.WriteLine($"Renderer2D solid/textured draws and readback passed at {width}x{height}: " +
                                  $"center {center}, texture TL {topLeft}, TR {topRight}, BL {bottomLeft}, " +
                                  $"BR {bottomRight}, white/lime glyph pixels {whiteGlyphPixels}/{limeGlyphPixels}, " +
                                  $"diagonal blended pixels {diagonalBlendPixels} ({aaMode}).");
                if (Environment.GetEnvironmentVariable("LANCER_SDL_GPU_CONTEXT_SKIP_MINIMIZE") == "1")
                {
                    Console.WriteLine("Skipping minimize/restore phase by request; continuing with the resized HDR pipeline probe.");
                    phase = 2;
                    resizeWaitFrames = 0;
                    SetWindowSizeForSmoke(128, 80);
                    return;
                }
                phase = 1;
                resizeWaitFrames = 0;
                minimizedWaitFrames = 0;
                minimizedWaitSeconds = 0;
                SetWindowMinimizedForSmoke(true);
                return;
            }
            if (phase == 4)
            {
                if (width != 128 || height != 80 || hdrSmaaFrame == null)
                    throw new InvalidOperationException("HDR no-AA control frame has an unexpected size or is missing its SMAA reference.");
                CompareHdrSmaaAgainstNoAa(pixels, width, height);
                Console.WriteLine($"HDR control passed: resized Renderer2D/readback at {width}x{height} " +
                                  $"with SMAA and without AA (SMAA alters the diagonal edge).");
                ExitCode = 0;
                DisposeSmokeResources();
                Exit();
                return;
            }
            if (phase != 3 || width != 128 || height != 80)
                throw new InvalidOperationException($"Resized render-context screenshot size was {width}x{height}, expected 128x80.");
            Console.WriteLine($"Resized render-context Renderer2D/readback passed at {width}x{height}: " +
                              $"center {center}, texture TL {topLeft}, TR {topRight}, BL {bottomLeft}, " +
                              $"BR {bottomRight}, white/lime glyph pixels {whiteGlyphPixels}/{limeGlyphPixels}, " +
                              $"diagonal blended pixels {diagonalBlendPixels} ({aaMode}), " +
                              $"bloom probe {bloomProbe}, SSAO edge/interior {ssaoEdgeProbe}/{ssaoInteriorProbe}.");
            if (toneMapped)
            {
                // The LDR magenta-blend criterion cannot judge tone-mapped output, so the HDR
                // probe compares SMAA against the same fixture rendered without AA in this process.
                hdrSmaaFrame = (Bgra8[])pixels.Clone();
                hdrSmaaFrameWidth = width;
                hdrSmaaFrameHeight = height;
                phase = 4;
                pendingNoAaProbe = true;
                return;
            }
            ExitCode = 0;
            DisposeSmokeResources();
            Exit();
        }

        private void CompareHdrSmaaAgainstNoAa(Bgra8[] noAaPixels, int width, int height)
        {
            var smaaPixels = hdrSmaaFrame!;
            if (smaaPixels.Length < checked(width * height) || noAaPixels.Length < checked(width * height))
                throw new InvalidOperationException("HDR A/B frames are shorter than their dimensions.");
            var differing = 0;
            var maxDifference = 0;
            for (var y = 37; y <= 57; y++)
            for (var x = 4; x <= 34; x++)
            {
                var a = smaaPixels[checked(y * width + x)];
                var b = noAaPixels[checked(y * width + x)];
                var difference = Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
                maxDifference = Math.Max(maxDifference, difference);
                if (difference > 8)
                    differing++;
            }
            Console.WriteLine($"HDR SMAA A/B edge region x4-34 y37-57: {differing}/651 pixels differ by more than 8, " +
                              $"max channel difference {maxDifference}.");
            // Measured on 2026-11-04 (default Vulkan ICD): 70/651, max 99. Require a clear, non-trivial
            // change so a pass means SMAA altered the HDR edge rather than noise.
            if (differing < 20 || maxDifference < 16)
                throw new InvalidOperationException(
                    $"HDR SMAA did not alter the diagonal edge: {differing} differing pixels, max difference {maxDifference}.");
        }

        private void DisposeSmokeResources()
        {
            uiTexture?.Dispose();
            uiTexture = null;
            aaEdgeTexture?.Dispose();
            aaEdgeTexture = null;
        }

        private uint HashSmaaTexture(Texture2D texture, int width, int height,
            int minX = 0, int minY = 0, int maxX = -1, int maxY = -1)
        {
            var data = new Bgra8[checked(width * height)];
            texture.GetData(data);
            var hash = 2166136261u;
            if (maxX < 0) maxX = width - 1;
            if (maxY < 0) maxY = height - 1;
            for (var y = minY; y <= maxY; y++)
            {
                var row = backend == GraphicsBackend.OpenGL ? height - 1 - y : y;
                for (var x = minX; x <= maxX; x++)
                {
                    var pixel = data[checked(row * width + x)];
                    unchecked
                    {
                        hash = (hash ^ pixel.R) * 16777619u;
                        hash = (hash ^ pixel.G) * 16777619u;
                        hash = (hash ^ pixel.B) * 16777619u;
                        hash = (hash ^ pixel.A) * 16777619u;
                    }
                }
            }
            return hash;
        }

        private uint HashSmaaPixels(Bgra8[] data, int width, int height,
            int minX, int minY, int maxX, int maxY)
        {
            var hash = 2166136261u;
            for (var y = minY; y <= maxY; y++)
            {
                var row = backend == GraphicsBackend.OpenGL ? height - 1 - y : y;
                for (var x = minX; x <= maxX; x++)
                {
                    var pixel = data[checked(row * width + x)];
                    unchecked
                    {
                        hash = (hash ^ pixel.R) * 16777619u;
                        hash = (hash ^ pixel.G) * 16777619u;
                        hash = (hash ^ pixel.B) * 16777619u;
                        hash = (hash ^ pixel.A) * 16777619u;
                    }
                }
            }
            return hash;
        }

        private string DescribeSmaaEdgeRows(Texture2D texture, int width, int height)
        {
            var data = new Bgra8[checked(width * height)];
            texture.GetData(data);
            var rows = new StringBuilder();
            for (var y = 32; y <= 62; y++)
            {
                var row = backend == GraphicsBackend.OpenGL ? height - 1 - y : y;
                var redEdges = 0;
                var greenEdges = 0;
                for (var x = 0; x <= 40; x++)
                {
                    var pixel = data[checked(row * width + x)];
                    if (pixel.R > 127) redEdges++;
                    if (pixel.G > 127) greenEdges++;
                }
                if (redEdges != 0 || greenEdges != 0)
                {
                    if (rows.Length > 0) rows.Append(' ');
                    rows.Append(y).Append(':').Append(redEdges).Append('/').Append(greenEdges);
                }
            }
            return rows.ToString();
        }

        private string DescribeSmaaOutputRows(Bgra8[] data, int width, int height)
        {
            var rows = new StringBuilder();
            for (var y = 37; y <= 57; y++)
            {
                var edgeX = 34f - ((y - 36f) * 30f / 22f);
                var minX = Math.Max(4, (int)MathF.Floor(edgeX) - 2);
                var maxX = Math.Min(34, (int)MathF.Ceiling(edgeX) + 2);
                var row = backend == GraphicsBackend.OpenGL ? height - 1 - y : y;
                var mixedPixels = 0;
                var greenSum = 0;
                for (var x = minX; x <= maxX; x++)
                {
                    var pixel = data[checked(row * width + x)];
                    greenSum += pixel.G;
                    if (pixel.R > 240 && pixel.B > 240 && pixel.G is > 4 and < 251 && pixel.A == 255)
                        mixedPixels++;
                }
                if (rows.Length > 0) rows.Append(' ');
                rows.Append(y).Append(':').Append(mixedPixels).Append('/').Append(greenSum);
            }
            return rows.ToString();
        }

        private static AntialiasMode ParseAaMode(string? value, AntialiasMode fallback) => value?.ToLowerInvariant() switch
        {
            null or "" => fallback,
            "none" => AntialiasMode.None,
            "low" => AntialiasMode.SMAALow,
            "medium" => AntialiasMode.SMAAMedium,
            "high" => AntialiasMode.SMAAHigh,
            "ultra" => AntialiasMode.SMAAUltra,
            var mode => throw new ArgumentException($"Unknown render-context AA mode '{mode}'. Use low, medium, high, or ultra.", nameof(value))
        };

        private void DrawUiProbe()
        {
            var advancedPipeline = !matchedLdr && backend == GraphicsBackend.SDLGpuVulkan && phase is 2 or 4;
            // "none" is a control for the resized HDR probe only; the non-HDR probe needs an AA target.
            var probeMode = phase == 4 ? AntialiasMode.None
                : aaMode == AntialiasMode.None && !advancedPipeline ? AntialiasMode.SMAALow : aaMode;
            activeAntialiasTarget = new AntialiasTarget(RenderContext, Width,
                RenderContext.DrawableSize.Y, probeMode, hdrOutput: advancedPipeline,
                ssao: advancedPipeline);
            activeAntialiasTarget.BloomEnabled = advancedPipeline;
            activeAntialiasTarget.BloomThreshold = 0.5f;
            activeAntialiasTarget.BloomStrength = 1f;
            activeAntialiasTarget.BloomRadius = 2f;
            activeAntialiasTarget.SsaoRadius = 50f;
            activeAntialiasTarget.SsaoStrength = 4f;
            activeAntialiasTarget.SsaoBias = 0.0001f;
            if (advancedPipeline || matchedLdr)
                activeAntialiasTarget.GpuSubpassMarker = (pass, result) =>
                {
                    if (matchedLdr)
                        Console.WriteLine($"Matched LDR subpass {pass}: {result}.");
                    if (pass == SystemRenderSubpass.ScreenSpaceAmbientOcclusion &&
                        result == SystemRenderSubpassEvent.End)
                        ssaoPassEnds++;
                };
            if (advancedPipeline)
            {
                RenderContext.RenderTarget = activeAntialiasTarget.SsaoDepthTarget
                    ?? throw new InvalidOperationException("SDL_GPU HDR/Bloom/SSAO target did not expose its depth texture.");
                RenderContext.ClearDepth();
                ClearDepthRegion(new Rectangle(16, 12, 32, 56), 0.35f);
                ClearDepthRegion(new Rectangle(48, 12, 32, 56), 0.65f);
                ClearDepthRegion(new Rectangle(80, 12, 32, 56), 0.35f);
            }
            RenderContext.RenderTarget = activeAntialiasTarget;
            RenderContext.ClearColor = advancedPipeline ? Color4.Black : expected;
            RenderContext.ClearAll();
            var drawList = RenderContext.Renderer2D.CreateDrawList();
            BuiltRichText? sceneText = null;
            if (matchedLdr || advancedPipeline || backend == GraphicsBackend.OpenGL)
            {
                if (advancedPipeline)
                    drawList.FillRectangle(new Rectangle(0, 0, Width, RenderContext.DrawableSize.Y),
                        new Color4(0.18f, 0.18f, 0.18f, 1f));
                sceneText = AddTexturedAndRichTextUi(drawList);
            }
            drawList.DrawTriangle(aaEdgeTexture!, new Vector2(4, 58), new Vector2(34, 36),
                new Vector2(34, 58), Vector2.Zero, Vector2.UnitX, Vector2.One, Color4.White);
            drawList.FillRectangle(new Rectangle(Width / 2 - 12,
                RenderContext.DrawableSize.Y / 2 - 8, 24, 16), Color4.Lime);
            drawList.Render();
            sceneText?.Dispose();
            RenderContext.RenderTarget = null;
            activeAntialiasTarget.BlitToScreen(Point.Zero);
            if (matchedLdr && backend == GraphicsBackend.OpenGL)
            {
                var immediate = new Bgra8[Width * RenderContext.DrawableSize.Y];
                RenderContext.ReadBackbuffer(immediate, Width, RenderContext.DrawableSize.Y);
                Console.WriteLine($"Matched LDR immediate post-SMAA backbuffer center: {immediate[(RenderContext.DrawableSize.Y / 2) * Width + Width / 2]}.");
            }

            if (!matchedLdr && backend == GraphicsBackend.SDLGpuVulkan)
            {
                var uiDrawList = RenderContext.Renderer2D.CreateDrawList();
                var overlayText = AddTexturedAndRichTextUi(uiDrawList);
                uiDrawList.Render();
                overlayText.Dispose();
            }
        }

        private void ClearDepthRegion(Rectangle region, float depth)
        {
            RenderContext.PushScissor(region, parentClip: false);
            try
            {
                RenderContext.ClearDepth(depth);
            }
            finally
            {
                RenderContext.PopScissor();
            }
        }

        private BuiltRichText AddTexturedAndRichTextUi(DrawList2D uiDrawList)
        {
            uiDrawList.Draw(uiTexture!, new Rectangle(0, 0, 4, 4),
                new Rectangle(8, 8, 24, 24), Color4.White);
            var richText = RenderContext.Renderer2D.RichText.BuildText(new RichTextNode[]
            {
                new RichTextTextNode { FontName = "Arial", FontSize = 14, Contents = "A", Color = Color4.White },
                new RichTextTextNode
                {
                    FontName = "Arial", FontSize = 14, Contents = "B", Bold = true, Italic = true,
                    Color = Color4.Lime
                }
            }, 64);
            RenderContext.Renderer2D.RichText.RenderText(uiDrawList, richText, 66, 22);
            return richText;
        }

        private static bool IsColor(Bgra8 pixel, byte r, byte g, byte b) =>
            Math.Abs(pixel.R - r) <= 5 && Math.Abs(pixel.G - g) <= 5 &&
            Math.Abs(pixel.B - b) <= 5 && pixel.A == 255;

    }
}
