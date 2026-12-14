using System;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace LibreLancer;

public class GameConfiguration
{
    public bool IsSDL { get; private set; }
    public GraphicsBackend Backend { get; private set; } = GraphicsBackend.OpenGL;
    private Action? onTick;
    private int maxIterations;

    private GameConfiguration()
    {
    }

    public static GameConfiguration SDL(GraphicsBackend graphicsBackend = GraphicsBackend.OpenGL) =>
        new GameConfiguration() { IsSDL = true, Backend = graphicsBackend };
    public static GameConfiguration HeadlessTest() => new GameConfiguration() { IsSDL = false };

    public GameConfiguration WithTick(Action tick)
    {
        if (IsSDL) throw new InvalidOperationException("Only valid for HeadlessTest");
        onTick = tick;
        return this;
    }

    public GameConfiguration WithMaxIterations(int maxIterations)
    {
        if (IsSDL) throw new InvalidOperationException("Only valid for HeadlessTest");
        this.maxIterations = maxIterations;
        return this;
    }

    internal IGame GetGame(int width, int height, bool allowScreensaver)
    {
        if (!IsSDL)
        {
            return new NullGame() { OnTick = onTick, MaxIterations = maxIterations };
        }

        if (SDL3.Supported)
            return new SDL3Game(width, height, allowScreensaver, Backend);
        if (Backend != GraphicsBackend.OpenGL)
            FLLog.Warning("Graphics", "SDL_GPU Vulkan requires SDL3; this installation only provides SDL2, falling back to OpenGL.");
        return new SDL2Game(width, height, allowScreensaver);

    }
}
