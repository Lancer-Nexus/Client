using System;
using LibreLancer;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace lancer;

/// <summary>OpenGL MSAA allocation, resolve-pixel, HDR tone-map, and replacement runtime probe.</summary>
internal static class GLRenderTargetResizeSmoke
{
    public static int Run()
    {
        try
        {
            var game = new TargetResizeGame();
            game.Run();
            return game.ExitCode;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"OpenGL render-target resize smoke failed: {exception}");
            return 1;
        }
    }

    private sealed class TargetResizeGame() : Game(128, 96, false, GameConfiguration.SDL())
    {
        private static readonly (int Width, int Height, int X, int Y)[] cases =
        [
            (128, 96, 0, 0),
            (95, 63, 16, 16),
            (65, 47, 32, 24),
            (128, 96, 0, 0)
        ];

        private static readonly Color4 clearColor = Color4.Black;
        private static readonly Color4 hdrClearColor = new(0.5f, 0.5f, 0.5f, 1f);
        private bool viewportPrimed;
        private bool minimizedSmokeComplete;
        private int minimizedWaitFrames;
        private int windowResizePhase;
        private int resizeWaitFrames;
        public int ExitCode { get; private set; } = 1;

        protected override void Draw(double elapsed)
        {
            if (!viewportPrimed)
            {
                // SwapWindow refreshes the drawable height used to convert screen viewports and scissors.
                RenderContext.PushViewport(0, 0, 128, 96);
                viewportPrimed = true;
                return;
            }

            if (!minimizedSmokeComplete)
            {
                if (minimizedWaitFrames == 0)
                    SetWindowMinimizedForSmoke(true);
                if (++minimizedWaitFrames > 120)
                {
                    Console.WriteLine("OpenGL minimize smoke skipped: SDL did not report a minimized window within 120 frames.");
                    SetWindowMinimizedForSmoke(false);
                    minimizedSmokeComplete = true;
                    return;
                }
                if (!IsWindowMinimizedForSmoke())
                    return;

                RenderContext.ClearColor = clearColor;
                RenderContext.ClearAll();
                var drawable = RenderContext.DrawableSize;
                var readbackWidth = Math.Max(1, drawable.X);
                var readbackHeight = Math.Max(1, drawable.Y);
                RenderContext.ReadBackbuffer(new Bgra8[checked(readbackWidth * readbackHeight)],
                    readbackWidth, readbackHeight);
                Console.WriteLine($"OpenGL minimized window clear/readback completed at drawable {drawable.X}x{drawable.Y}.");
                SetWindowMinimizedForSmoke(false);
                minimizedSmokeComplete = true;
                return;
            }

            if (windowResizePhase < 3)
            {
                if (++resizeWaitFrames > 120)
                    throw new TimeoutException($"Window resize phase {windowResizePhase} timed out at {Width}x{Height}.");
                switch (windowResizePhase)
                {
                    case 0:
                        SetWindowSizeForSmoke(160, 120);
                        windowResizePhase = 1;
                        resizeWaitFrames = 0;
                        return;
                    case 1 when Width == 160 && Height == 120:
                        Console.WriteLine($"SDL window resize: {Width}x{Height}.");
                        SetWindowSizeForSmoke(95, 71);
                        windowResizePhase = 2;
                        resizeWaitFrames = 0;
                        return;
                    case 2 when Width == 95 && Height == 71:
                        Console.WriteLine($"SDL window resize: {Width}x{Height}.");
                        SetWindowSizeForSmoke(128, 96);
                        windowResizePhase = 3;
                        resizeWaitFrames = 0;
                        return;
                    case 3:
                        break;
                    default:
                        return;
                }
            }

            if (Width != 128 || Height != 96)
            {
                if (++resizeWaitFrames > 120)
                    throw new TimeoutException($"Window resize back to 128x96 timed out at {Width}x{Height}.");
                return;
            }
            if (windowResizePhase == 3)
            {
                Console.WriteLine($"SDL window resize: {Width}x{Height} (restored).");
                windowResizePhase = 4;
            }

            try
            {
                var pixels = new Bgra8[128 * 96];
                foreach (var (width, height, x, y) in cases)
                    CheckLdrMsaaTarget(width, height, x, y, pixels);

                CheckHdrMsaaToneMap(pixels);

                Console.WriteLine("OpenGL render targets passed LDR MSAA allocation, edge-coverage resolve, " +
                                  "resize replacement, HDR RGBA16F resolve, ACES tone-map, and GPU completion checks.");
                ExitCode = 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"OpenGL render-target resize smoke failed: {exception}");
                ExitCode = 1;
            }
            Exit();
        }

        private void CheckLdrMsaaTarget(int width, int height, int x, int y, Bgra8[] pixels)
        {
            using var target = new AntialiasTarget(RenderContext, width, height, AntialiasMode.MSAA2x);
            if (target.Samples != 2 || !target.HasColor || !target.HasDepth || target.HasStencil ||
                target.HdrOutputEnabled ||
                target.MultisampleStorageFormat == SystemRenderAttachmentFormat.Rgba16Float)
                throw new InvalidOperationException(
                    $"LDR MSAA target contract failed at {width}x{height}: samples={target.Samples}, " +
                    $"format={target.MultisampleStorageFormat}, color={target.HasColor}, " +
                    $"depth={target.HasDepth}, stencil={target.HasStencil}.");

            RenderContext.RenderTarget = target;
            RenderContext.ColorWrite = true;
            RenderContext.ClearColor = clearColor;
            RenderContext.ClearAll();
            RenderContext.PushScissor(new Rectangle(width / 4, height / 4,
                Math.Max(1, width / 2), Math.Max(1, height / 2)), parentClip: false);
            try
            {
                RenderContext.ClearDepth(0.5f);
            }
            finally
            {
                RenderContext.PopScissor();
            }
            RenderContext.ClearDepth();
            var edgeX = width / 2 + 0.5f;
            RenderContext.PushViewport(0, 0, width, height);
            try
            {
                var draw = RenderContext.Renderer2D.CreateDrawList();
                draw.FillRectangleColors(new RectangleF(edgeX, 0, width - edgeX, height),
                    Color4.White, Color4.White, Color4.White, Color4.White);
                draw.Render();
            }
            finally
            {
                RenderContext.PopViewport();
            }

            RenderContext.RenderTarget = null;
            target.BlitToScreen(new Point(x, y));
            RenderContext.ReadBackbuffer(pixels, 128, 96);
            var row = (y + height / 2) * 128 + x;
            var boundary = width / 2;
            var dark = pixels[row + boundary - 1];
            var edge = pixels[row + boundary];
            var bright = pixels[row + boundary + 2];
            if (dark.R > 2 || dark.G > 2 || dark.B > 2 ||
                bright.R < 253 || bright.G < 253 || bright.B < 253 ||
                edge.R is < 16 or > 239 || edge.G is < 16 or > 239 || edge.B is < 16 or > 239 ||
                Math.Abs(edge.R - edge.G) > 1 || Math.Abs(edge.G - edge.B) > 1 || edge.A != 255)
                throw new InvalidOperationException(
                    $"MSAA edge resolve failed at {width}x{height}: " +
                    $"dark=({dark.R},{dark.G},{dark.B}), edge=({edge.R},{edge.G},{edge.B},{edge.A}), " +
                    $"bright=({bright.R},{bright.G},{bright.B}).");

            Console.WriteLine($"MSAA edge {width}x{height}: dark={dark.R}, coverage={edge.R}, bright={bright.R}.");
            RenderContext.CompletePendingGpuWork();
        }

        private void CheckHdrMsaaToneMap(Bgra8[] pixels)
        {
            foreach (var (width, height, _, _) in cases)
            {
                using var target = new AntialiasTarget(RenderContext, width, height,
                    AntialiasMode.MSAA2x, hdrOutput: true);
                if (target.Samples != 2 || !target.HasColor || !target.HasDepth || target.HasStencil ||
                    !target.HdrOutputEnabled ||
                    target.MultisampleStorageFormat != SystemRenderAttachmentFormat.Rgba16Float)
                    throw new InvalidOperationException(
                        $"HDR MSAA target contract failed at {width}x{height}: samples={target.Samples}, " +
                        $"format={target.MultisampleStorageFormat}, color={target.HasColor}, " +
                        $"depth={target.HasDepth}, stencil={target.HasStencil}.");

                RenderContext.RenderTarget = target;
                RenderContext.ColorWrite = true;
                RenderContext.ClearColor = hdrClearColor;
                RenderContext.ClearAll();
                RenderContext.RenderTarget = null;

                // A magenta sentinel proves the tone-map pass replaced the backbuffer.
                RenderContext.ColorWrite = true;
                RenderContext.ClearColor = Color4.Magenta;
                RenderContext.ClearColorOnly();
                target.BlitToScreen(Point.Zero);
                RenderContext.ReadBackbuffer(pixels, 128, 96);

                var row = (96 - height / 2) * 128;
                var dark = pixels[row + width / 4];
                var center = pixels[row + width / 2];
                var bright = pixels[row + width * 3 / 4];
                if (dark.R is < 151 or > 156 || center.R is < 151 or > 156 || bright.R is < 151 or > 156 ||
                    dark.G != dark.R || dark.B != dark.R || center.G != center.R || center.B != center.R ||
                    bright.G != bright.R || bright.B != bright.R || dark.A != 255 || center.A != 255 || bright.A != 255)
                    throw new InvalidOperationException(
                        $"HDR MSAA tone-map failed at {width}x{height}: " +
                        $"dark=({dark.R},{dark.G},{dark.B},{dark.A}), " +
                        $"center=({center.R},{center.G},{center.B},{center.A}), " +
                        $"bright=({bright.R},{bright.G},{bright.B},{bright.A}), " +
                        $"target={width}x{height}, sampled-row={96 - height / 2}.");

                Console.WriteLine($"HDR MSAA tone-map {width}x{height}: " +
                                  $"dark={dark.R}, center={center.R}, bright={bright.R}.");
                RenderContext.CompletePendingGpuWork();
            }
        }
    }
}
