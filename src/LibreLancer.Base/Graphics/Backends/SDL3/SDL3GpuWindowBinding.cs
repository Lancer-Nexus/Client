using System;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>
/// Owns the SDL_GPU claim and presentation contract for a platform-owned SDL3 window.
/// A missing swapchain image is a normal result for a minimized or otherwise
/// non-drawable window.
/// </summary>
internal sealed class SDL3GpuWindowBinding : IDisposable
{
    private IntPtr device;
    private IntPtr window;
    private bool claimed;
    private SDL3.SDL_GPUSwapchainComposition composition;
    private SDL3.SDL_GPUPresentMode activePresentMode;
    private SDL3.SDL_GPUPresentMode lastRequestedPresentMode;
    private bool hasActivePresentMode;
    private bool hasLastRequestedPresentMode;
    private bool presentModeFallbackLogged;

    public IntPtr Device => device != IntPtr.Zero
        ? device
        : throw new ObjectDisposedException(nameof(SDL3GpuWindowBinding));

    public SDL3.SDL_GPUTextureFormat SwapchainFormat { get; }

    public SDL3GpuWindowBinding(IntPtr device, IntPtr window,
        SDL3.SDL_GPUSwapchainComposition composition, SDL3.SDL_GPUPresentMode presentMode)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        if (window == IntPtr.Zero)
            throw new ArgumentException("SDL window handle is null.", nameof(window));

        this.device = device;
        this.window = window;
        this.composition = composition;
        if (!SDL3.SDL_ClaimWindowForGPUDevice(device, window))
            throw Failure("Claiming the SDL window for SDL_GPU failed");
        claimed = true;

        try
        {
            SetPresentMode(presentMode);
            SwapchainFormat = SDL3.SDL_GetGPUSwapchainTextureFormat(device, window);
            if (SwapchainFormat == SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID)
                throw Failure("The SDL_GPU window has no valid swapchain format");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void SetPresentMode(SDL3.SDL_GPUPresentMode presentMode)
    {
        ObjectDisposedException.ThrowIf(device == IntPtr.Zero, this);
        if (hasLastRequestedPresentMode && lastRequestedPresentMode == presentMode)
            return;
        lastRequestedPresentMode = presentMode;
        hasLastRequestedPresentMode = true;

        if (SDL3.SDL_WindowSupportsGPUPresentMode(device, window, presentMode) &&
            SDL3.SDL_SetGPUSwapchainParameters(device, window, composition, presentMode))
        {
            activePresentMode = presentMode;
            hasActivePresentMode = true;
            presentModeFallbackLogged = false;
            return;
        }

        if (presentMode == SDL3.SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_VSYNC)
            throw Failure("Setting SDL_GPU vsync present mode failed");

        var reason = SDL3.SDL_WindowSupportsGPUPresentMode(device, window, presentMode)
            ? SDL3.SDL_GetError()
            : "the mode is not supported by this window";
        if (!presentModeFallbackLogged)
        {
            FLLog.Warning("Graphics", $"SDL_GPU present mode {presentMode} is unavailable ({reason}); using vsync.");
            presentModeFallbackLogged = true;
        }

        var fallback = SDL3.SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_VSYNC;
        if (hasActivePresentMode && activePresentMode == fallback)
            return;
        if (!SDL3.SDL_WindowSupportsGPUPresentMode(device, window, fallback) ||
            !SDL3.SDL_SetGPUSwapchainParameters(device, window, composition, fallback))
            throw Failure("Falling back to SDL_GPU vsync present mode failed");
        activePresentMode = fallback;
        hasActivePresentMode = true;
    }

    public bool TryAcquire(IntPtr commandBuffer, out IntPtr texture, out uint width, out uint height)
    {
        ObjectDisposedException.ThrowIf(device == IntPtr.Zero, this);
        if (commandBuffer == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU command buffer handle is null.", nameof(commandBuffer));
        if (!SDL3.SDL_WaitAndAcquireGPUSwapchainTexture(commandBuffer, window,
                out texture, out width, out height))
            throw Failure("Acquiring the SDL_GPU swapchain texture failed");
        if (texture == IntPtr.Zero || width == 0 || height == 0)
        {
            texture = IntPtr.Zero;
            width = height = 0;
            return false;
        }
        return true;
    }

    public void Dispose()
    {
        if (!claimed)
            return;
        claimed = false;
        SDL3.SDL_ReleaseWindowFromGPUDevice(device, window);
        device = IntPtr.Zero;
        window = IntPtr.Zero;
    }

    private static InvalidOperationException Failure(string operation) =>
        new($"{operation}: {SDL3.SDL_GetError()}");
}
