// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace LibreLancer
{

public enum SDL3AudioFormat : uint
{
    Unsigned8 = 8,
    Signed16 = 32784,
    Float32 = 33056
}

[StructLayout(LayoutKind.Sequential)]
internal struct SDL3AudioSpec
{
    public SDL3AudioFormat Format;
    public int Channels;
    public int Frequency;
}

internal static unsafe partial class SDL3
{
    [LibraryImport(nativeLibName, EntryPoint = "SDL_GetNumAudioDrivers")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int SDL3Audio_GetNumAudioDrivers();

    [LibraryImport(nativeLibName, EntryPoint = "SDL_GetAudioDriver")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial IntPtr SDL3Audio_GetAudioDriver(int index);

    [LibraryImport(nativeLibName, EntryPoint = "SDL_GetAudioDeviceFormat")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial SDLBool SDL3Audio_GetAudioDeviceFormat(uint device, out SDL3AudioSpec spec,
        out int sampleFrames);

    [LibraryImport(nativeLibName, EntryPoint = "SDL_GetAudioStreamDevice")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial uint SDL3Audio_GetAudioStreamDevice(IntPtr stream);

    [LibraryImport(nativeLibName, EntryPoint = "SDL_ResumeAudioDevice")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial SDLBool SDL3Audio_ResumeAudioDevice(uint device);

    [LibraryImport(nativeLibName, EntryPoint = "SDL_SetAudioStreamFrequencyRatio")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial SDLBool SDL3Audio_SetAudioStreamFrequencyRatio(IntPtr stream, float ratio);

    [LibraryImport(nativeLibName, EntryPoint = "SDL_GetAudioDeviceGain")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial float SDL3Audio_GetAudioDeviceGain(uint device);

    [LibraryImport(nativeLibName, EntryPoint = "SDL_SetAudioDeviceGain")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial SDLBool SDL3Audio_SetAudioDeviceGain(uint device, float gain);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal unsafe delegate void SDL3AudioPostmixCallback(IntPtr userdata, SDL3AudioSpec* spec,
        float* buffer, int length);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial uint SDL_OpenAudioDevice(uint devid, ref SDL3AudioSpec spec);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial IntPtr SDL_CreateAudioStream(ref SDL3AudioSpec srcSpec, ref SDL3AudioSpec dstSpec);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial SDLBool SDL_BindAudioStream(uint devid, IntPtr stream);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial SDLBool SDL_PutAudioStreamData(IntPtr stream, IntPtr buffer, int length);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int SDL_GetAudioStreamQueued(IntPtr stream);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial SDLBool SDL_SetAudioStreamGain(IntPtr stream, float gain);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial float SDL_GetAudioStreamGain(IntPtr stream);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial SDLBool SDL_FlushAudioStream(IntPtr stream);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial SDLBool SDL_SetAudioPostmixCallback(uint devid, IntPtr callback, IntPtr userdata);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial SDLBool SDL_ResumeAudioStreamDevice(IntPtr stream);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void SDL_UnbindAudioStream(IntPtr stream);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void SDL_DestroyAudioStream(IntPtr stream);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void SDL_CloseAudioDevice(uint devid);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void SDL_Delay(uint ms);
}

}

namespace LibreLancer.Platforms
{

public static class SDL3AudioSmoke
{
    public readonly record struct SpatialEnergy(long LeftEnergy, long RightEnergy, int Frames, double Frequency = double.NaN);

    private sealed class MixerProbe(int frequency)
    {
        private readonly double coefficientA = 2.0 * Math.Cos(2.0 * Math.PI * 440.0 / frequency);
        private readonly double coefficientB = 2.0 * Math.Cos(2.0 * Math.PI * 660.0 / frequency);
        private double a1, a2, b1, b2;
        public int Frames { get; private set; }

        public unsafe void Capture(SDL3AudioSpec* spec, float* samples, int length)
        {
            var channels = Math.Max(1, spec->Channels);
            var frames = length / (sizeof(float) * channels);
            for (var i = 0; i < frames; i++)
            {
                var sample = samples[i * channels];
                var nextA = sample + coefficientA * a1 - a2;
                a2 = a1;
                a1 = nextA;
                var nextB = sample + coefficientB * b1 - b2;
                b2 = b1;
                b1 = nextB;
                Frames++;
            }
        }

        public double Power440 => a1 * a1 + a2 * a2 - coefficientA * a1 * a2;
        public double Power660 => b1 * b1 + b2 * b2 - coefficientB * b1 * b2;
    }

    private sealed class StereoProbe
    {
        private long leftEnergy;
        private long rightEnergy;
        private int frames;
        private float previousSample;
        private long sampleIndex;
        private int crossings;
        private double firstCrossing, lastCrossing, measuredFrequency;
        public double Frequency => Volatile.Read(ref measuredFrequency);


        public unsafe void Capture(SDL3AudioSpec* spec, float* samples, int length)
        {
            if (spec->Channels != 2)
                return;
            var count = length / (sizeof(float) * 2);
            long left = 0;
            long right = 0;
            for (var i = 0; i < count; i++)
            {
                var l = samples[i * 2];
                var r = samples[i * 2 + 1];
                if (previousSample <= 0 && l > 0)
                {
                    var crossing = sampleIndex - 1 + (double)(-previousSample) / (l - previousSample);
                    if (crossings == 0) firstCrossing = crossing;
                    lastCrossing = crossing;
                    crossings++;
                    if (crossings > 1)
                        Volatile.Write(ref measuredFrequency, spec->Frequency * (crossings - 1) / (lastCrossing - firstCrossing));
                }
                previousSample = l;
                sampleIndex++;
                left += (long)(l * l * 1_000_000_000);
                right += (long)(r * r * 1_000_000_000);
            }
            Interlocked.Add(ref leftEnergy, left);
            Interlocked.Add(ref rightEnergy, right);
            Interlocked.Add(ref frames, count);
        }

        public long LeftEnergy => Interlocked.Read(ref leftEnergy);
        public long RightEnergy => Interlocked.Read(ref rightEnergy);
        public int Frames => Volatile.Read(ref frames);
    }

    private const uint DefaultPlaybackDevice = uint.MaxValue;
    private const int QueueChunkBytes = 8192;
    private const int MaxQueuedBytes = 32768;

    public static unsafe int Run()
    {
        const int frames = 4800;
        var samples = new float[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            var sample = (float)(Math.Sin(2.0 * Math.PI * 440.0 * i / 48000) * 0.05);
            samples[i * 2] = sample;
            samples[i * 2 + 1] = sample;
        }
        return RunPcm(MemoryMarshal.AsBytes(samples.AsSpan()).ToArray(), SDL3AudioFormat.Float32, 2, 48000);
    }

    public static int RunDecoded(Stream pcm, SDL3AudioFormat format, int channels, int frequency,
        Action? rewind = null, int repetitions = 1)
    {
        ArgumentNullException.ThrowIfNull(pcm);
        var bytesPerSample = format switch
        {
            SDL3AudioFormat.Unsigned8 => 1,
            SDL3AudioFormat.Signed16 => 2,
            SDL3AudioFormat.Float32 => 4,
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        var blockAlign = checked(channels * bytesPerSample);
        if (channels is < 1 or > 2 || frequency <= 0 || blockAlign <= 0 || repetitions is < 1 or > 16 ||
            (repetitions > 1 && rewind == null))
        {
            Console.Error.WriteLine("SDL3 audio decoder smoke failed: invalid format or loop settings");
            return 1;
        }
        return RunPcm(pcm, format, channels, frequency, rewind, repetitions);
    }

    public static unsafe int RunMixerSmoke()
    {
        _ = Platform.GetHintBoolean("librelancer_audioenabled", true);
        if (!SDL3.Supported || !SDL3.SDL_InitSubSystem(SDL3.SDL_InitFlags.SDL_INIT_AUDIO))
        {
            Console.Error.WriteLine($"SDL3 audio mixer smoke failed to initialize: {SDL3.SDL_GetError()}");
            return 1;
        }

        uint device = 0;
        IntPtr streamA = IntPtr.Zero;
        IntPtr streamB = IntPtr.Zero;
        var boundA = false;
        var boundB = false;
        var postmixRegistered = false;
        GCHandle probeHandle = default;
        SDL3.SDL3AudioPostmixCallback? postmixCallback = null;
        try
        {
            const int outputRate = 48000;
            var output = new SDL3AudioSpec
            {
                Format = SDL3AudioFormat.Float32,
                Channels = 2,
                Frequency = outputRate
            };
            device = SDL3.SDL_OpenAudioDevice(DefaultPlaybackDevice, ref output);
            if (device == 0)
                throw new InvalidOperationException($"SDL_OpenAudioDevice failed: {SDL3.SDL_GetError()}");

            var inputA = new SDL3AudioSpec
            {
                Format = SDL3AudioFormat.Float32,
                Channels = 1,
                Frequency = 44100
            };
            var inputB = new SDL3AudioSpec
            {
                Format = SDL3AudioFormat.Signed16,
                Channels = 1,
                Frequency = 22050
            };
            streamA = SDL3.SDL_CreateAudioStream(ref inputA, ref output);
            if (streamA == IntPtr.Zero)
                throw new InvalidOperationException($"Creating SDL audio source A failed: {SDL3.SDL_GetError()}");
            streamB = SDL3.SDL_CreateAudioStream(ref inputB, ref output);
            if (streamB == IntPtr.Zero)
                throw new InvalidOperationException($"Creating SDL audio source B failed: {SDL3.SDL_GetError()}");
            const float sourceGainA = 0.5f;
            const float sourceGainB = 0.0f;
            if (!SDL3.SDL_SetAudioStreamGain(streamA, sourceGainA) ||
                !SDL3.SDL_SetAudioStreamGain(streamB, sourceGainB))
                throw new InvalidOperationException($"Setting SDL audio source gains failed: {SDL3.SDL_GetError()}");
            if (Math.Abs(SDL3.SDL_GetAudioStreamGain(streamA) - sourceGainA) > 0.001f ||
                Math.Abs(SDL3.SDL_GetAudioStreamGain(streamB) - sourceGainB) > 0.001f)
                throw new InvalidOperationException("SDL audio stream gain readback did not match the requested values.");
            if (!SDL3.SDL_BindAudioStream(device, streamA))
                throw new InvalidOperationException($"Binding SDL audio source A failed: {SDL3.SDL_GetError()}");
            boundA = true;
            if (!SDL3.SDL_BindAudioStream(device, streamB))
                throw new InvalidOperationException($"Binding SDL audio source B failed: {SDL3.SDL_GetError()}");
            boundB = true;
            var probe = new MixerProbe(outputRate);
            probeHandle = GCHandle.Alloc(probe);
            postmixCallback = CapturePostmix;
            if (!SDL3.SDL_SetAudioPostmixCallback(device,
                    Marshal.GetFunctionPointerForDelegate(postmixCallback), GCHandle.ToIntPtr(probeHandle)))
                throw new InvalidOperationException($"Registering SDL audio postmix probe failed: {SDL3.SDL_GetError()}");
            postmixRegistered = true;

            const int durationFrames = 22050; // Half a second per source.
            const int framesPerChunkA = 2048;
            const int framesPerChunkB = 1024;
            var samplesA = new byte[framesPerChunkA * sizeof(float)];
            var samplesB = new byte[framesPerChunkB * sizeof(short)];
            var frameA = 0;
            var frameB = 0;
            var chunksA = 0;
            var chunksB = 0;
            var bytesA = 0;
            var bytesB = 0;
            while (frameA < durationFrames || frameB < durationFrames / 2)
            {
                if (frameA < durationFrames)
                {
                    var count = Math.Min(framesPerChunkA, durationFrames - frameA);
                    for (var i = 0; i < count; i++)
                    {
                        var phase = 2.0 * Math.PI * 440.0 * (frameA + i) / inputA.Frequency;
                        var sample = (float)(Math.Sin(phase) * 0.20);
                        BitConverter.TryWriteBytes(samplesA.AsSpan(i * sizeof(float)), sample);
                    }
                    var length = count * sizeof(float);
                    while (SDL3.SDL_GetAudioStreamQueued(streamA) > MaxQueuedBytes)
                        SDL3.SDL_Delay(10);
                    fixed (byte* data = samplesA)
                    {
                        if (!SDL3.SDL_PutAudioStreamData(streamA, (IntPtr)data, length))
                            throw new InvalidOperationException($"Queueing SDL audio source A failed: {SDL3.SDL_GetError()}");
                    }
                    frameA += count;
                    bytesA += length;
                    chunksA++;
                }

                if (frameB < durationFrames / 2)
                {
                    var count = Math.Min(framesPerChunkB, durationFrames / 2 - frameB);
                    for (var i = 0; i < count; i++)
                    {
                        var phase = 2.0 * Math.PI * 660.0 * (frameB + i) / inputB.Frequency;
                        var sample = (short)Math.Round(Math.Sin(phase) * short.MaxValue * 0.15);
                        BinaryPrimitives.WriteInt16LittleEndian(samplesB.AsSpan(i * sizeof(short)), sample);
                    }
                    var length = count * sizeof(short);
                    while (SDL3.SDL_GetAudioStreamQueued(streamB) > MaxQueuedBytes)
                        SDL3.SDL_Delay(10);
                    fixed (byte* data = samplesB)
                    {
                        if (!SDL3.SDL_PutAudioStreamData(streamB, (IntPtr)data, length))
                            throw new InvalidOperationException($"Queueing SDL audio source B failed: {SDL3.SDL_GetError()}");
                    }
                    frameB += count;
                    bytesB += length;
                    chunksB++;
                }

                if (chunksA == 1 && chunksB == 1)
                {
                    if (SDL3.SDL_GetAudioStreamQueued(streamA) == 0 || SDL3.SDL_GetAudioStreamQueued(streamB) == 0)
                        throw new InvalidOperationException("One of the SDL audio source queues lost its first chunk before playback started.");
                    if (!SDL3.SDL_ResumeAudioStreamDevice(streamA))
                        throw new InvalidOperationException($"Starting the mixed SDL audio device failed: {SDL3.SDL_GetError()}");
                }
            }

            if (!SDL3.SDL_FlushAudioStream(streamA) || !SDL3.SDL_FlushAudioStream(streamB))
                throw new InvalidOperationException($"Flushing SDL resampler state failed: {SDL3.SDL_GetError()}");
            var drainAttempts = 0;
            while ((SDL3.SDL_GetAudioStreamQueued(streamA) > 0 || SDL3.SDL_GetAudioStreamQueued(streamB) > 0) &&
                   drainAttempts++ < 1000)
                SDL3.SDL_Delay(10);
            var remainingA = SDL3.SDL_GetAudioStreamQueued(streamA);
            var remainingB = SDL3.SDL_GetAudioStreamQueued(streamB);
            if (remainingA != 0 || remainingB != 0 || chunksA < 2 || chunksB < 2)
                throw new TimeoutException($"SDL mixed source streams failed to drain: A={remainingA}, B={remainingB}.");
            if (!SDL3.SDL_SetAudioPostmixCallback(device, IntPtr.Zero, IntPtr.Zero))
                throw new InvalidOperationException($"Removing SDL audio postmix probe failed: {SDL3.SDL_GetError()}");
            postmixRegistered = false;
            GC.KeepAlive(postmixCallback);
            if (probe.Frames < outputRate / 4 || probe.Power440 < 10_000)
                throw new InvalidOperationException($"Mixed postmix readback did not contain the active tone: " +
                    $"frames={probe.Frames}, 440Hz power={probe.Power440:F0}, 660Hz power={probe.Power660:F0}.");
            if (probe.Power440 < 10_000 || probe.Power660 > probe.Power440 * 0.001)
                throw new InvalidOperationException($"Muted SDL stream remained audible or the active stream was lost: " +
                    $"440Hz power={probe.Power440:F0}, 660Hz power={probe.Power660:F0}.");

            Console.WriteLine($"SDL3 multi-stream mixer smoke passed: device={device}, " +
                              $"sourceA=440Hz/Float32/44100Hz/gain={sourceGainA:F2}/{bytesA}B/{chunksA} chunks, " +
                              $"sourceB=660Hz/Signed16/22050Hz/gain={sourceGainB:F2}/{bytesB}B/{chunksB} chunks, " +
                              $"output=Float32/2ch/{outputRate}Hz, postmixFrames={probe.Frames}, " +
                              $"tonePower=({probe.Power440:F0},{probe.Power660:F0}), " +
                              $"mutedTonePower={probe.Power660:F0}, " +
                              $"drained=({remainingA},{remainingB}).");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"SDL3 multi-stream mixer smoke failed: {exception.Message}");
            return 1;
        }
        finally
        {
            if (postmixRegistered)
                SDL3.SDL_SetAudioPostmixCallback(device, IntPtr.Zero, IntPtr.Zero);
            GC.KeepAlive(postmixCallback);
            if (probeHandle.IsAllocated) probeHandle.Free();
            if (boundB) SDL3.SDL_UnbindAudioStream(streamB);
            if (boundA) SDL3.SDL_UnbindAudioStream(streamA);
            if (streamB != IntPtr.Zero) SDL3.SDL_DestroyAudioStream(streamB);
            if (streamA != IntPtr.Zero) SDL3.SDL_DestroyAudioStream(streamA);
            if (device != 0) SDL3.SDL_CloseAudioDevice(device);
            SDL3.SDL_QuitSubSystem(SDL3.SDL_InitFlags.SDL_INIT_AUDIO);
        }
    }

    public static unsafe int RunSpatialMixSmoke()
    {
        if (!SDL3.Supported || !SDL3.SDL_InitSubSystem(SDL3.SDL_InitFlags.SDL_INIT_AUDIO))
        {
            Console.Error.WriteLine($"SDL3 spatial mix smoke failed to initialize: {SDL3.SDL_GetError()}");
            return 1;
        }

        uint device = 0;
        try
        {
            var output = new SDL3AudioSpec
            {
                Format = SDL3AudioFormat.Float32,
                Channels = 2,
                Frequency = 48000
            };
            device = SDL3.SDL_OpenAudioDevice(DefaultPlaybackDevice, ref output);
            if (device == 0)
                throw new InvalidOperationException($"Opening SDL playback device failed: {SDL3.SDL_GetError()}");
            var leftOnly = RunSpatialSide(device, output, 1, 0);
            var rightOnly = RunSpatialSide(device, output, 0, 1);
            if (leftOnly.LeftEnergy < leftOnly.RightEnergy * 100 ||
                rightOnly.RightEnergy < rightOnly.LeftEnergy * 100 ||
                leftOnly.Frames < 4800 || rightOnly.Frames < 4800)
                throw new InvalidOperationException(
                    $"SDL split streams did not isolate their expected channels: " +
                    $"left=({leftOnly.LeftEnergy},{leftOnly.RightEnergy};{leftOnly.Frames} frames), " +
                    $"right=({rightOnly.LeftEnergy},{rightOnly.RightEnergy};{rightOnly.Frames} frames).");
            Console.WriteLine($"SDL3 spatial split-stream smoke passed: " +
                              $"left=({leftOnly.LeftEnergy},{leftOnly.RightEnergy}), " +
                              $"right=({rightOnly.LeftEnergy},{rightOnly.RightEnergy}), " +
                              $"frames=({leftOnly.Frames},{rightOnly.Frames}).");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"SDL3 spatial split-stream smoke failed: {exception.Message}");
            return 1;
        }
        finally
        {
            if (device != 0)
                SDL3.SDL_CloseAudioDevice(device);
            SDL3.SDL_QuitSubSystem(SDL3.SDL_InitFlags.SDL_INIT_AUDIO);
        }
    }

    public static unsafe SpatialEnergy RunSpatialPanningProbe(float leftGain, float rightGain, float pitch = 1)
    {
        if (leftGain is < 0 or > 1 || rightGain is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(leftGain), "Spatial gains must be between zero and one.");
        if (!SDL3.Supported || !SDL3.SDL_InitSubSystem(SDL3.SDL_InitFlags.SDL_INIT_AUDIO))
            throw new InvalidOperationException($"SDL3 spatial pan probe failed to initialize: {SDL3.SDL_GetError()}");

        uint device = 0;
        try
        {
            var output = new SDL3AudioSpec
            {
                Format = SDL3AudioFormat.Float32,
                Channels = 2,
                Frequency = 48000
            };
            device = SDL3.SDL_OpenAudioDevice(DefaultPlaybackDevice, ref output);
            if (device == 0)
                throw new InvalidOperationException($"Opening SDL playback device failed: {SDL3.SDL_GetError()}");
            return RunSpatialSide(device, output, leftGain, rightGain, pitch);
        }
        finally
        {
            if (device != 0)
                SDL3.SDL_CloseAudioDevice(device);
            SDL3.SDL_QuitSubSystem(SDL3.SDL_InitFlags.SDL_INIT_AUDIO);
        }
    }

    private static unsafe SpatialEnergy RunSpatialSide(uint device, SDL3AudioSpec output, float leftGain,
        float rightGain, float pitch = 1)
    {
        var input = new SDL3AudioSpec
        {
            Format = SDL3AudioFormat.Float32,
            Channels = 2,
            Frequency = output.Frequency
        };
        var leftStream = SDL3.SDL_CreateAudioStream(ref input, ref output);
        var rightStream = SDL3.SDL_CreateAudioStream(ref input, ref output);
        if (leftStream == IntPtr.Zero || rightStream == IntPtr.Zero)
        {
            if (leftStream != IntPtr.Zero) SDL3.SDL_DestroyAudioStream(leftStream);
            if (rightStream != IntPtr.Zero) SDL3.SDL_DestroyAudioStream(rightStream);
            throw new InvalidOperationException($"Creating spatial SDL streams failed: {SDL3.SDL_GetError()}");
        }

        var leftBound = false;
        var rightBound = false;
        var callbackRegistered = false;
        GCHandle probeHandle = default;
        SDL3.SDL3AudioPostmixCallback? callback = null;
        try
        {
            if (!SDL3.SDL_BindAudioStream(device, leftStream))
                throw new InvalidOperationException($"Binding left SDL stream failed: {SDL3.SDL_GetError()}");
            leftBound = true;
            if (!SDL3.SDL_BindAudioStream(device, rightStream))
                throw new InvalidOperationException($"Binding right SDL stream failed: {SDL3.SDL_GetError()}");
            rightBound = true;
            if (!SDL3.SDL_SetAudioStreamGain(leftStream, leftGain) ||
                !SDL3.SDL_SetAudioStreamGain(rightStream, rightGain))
                throw new InvalidOperationException($"Setting spatial SDL gains failed: {SDL3.SDL_GetError()}");

            if (!SDL3.SDL3Audio_SetAudioStreamFrequencyRatio(leftStream, pitch) ||
                !SDL3.SDL3Audio_SetAudioStreamFrequencyRatio(rightStream, pitch))
                throw new InvalidOperationException("Setting SDL3 probe pitch failed.");
            const int frameCount = 12000;
            var leftTone = new float[frameCount * 2];
            var rightTone = new float[frameCount * 2];
            for (var i = 0; i < frameCount; i++)
            {
                var sample = (float)(Math.Sin(2 * Math.PI * 440 * i / output.Frequency) * 0.1);
                leftTone[i * 2] = sample;
                rightTone[i * 2 + 1] = sample;
            }
            var probe = new StereoProbe();
            probeHandle = GCHandle.Alloc(probe);
            callback = CapturePostmix;
            if (!SDL3.SDL_SetAudioPostmixCallback(device,
                    Marshal.GetFunctionPointerForDelegate(callback), GCHandle.ToIntPtr(probeHandle)))
                throw new InvalidOperationException($"Registering spatial SDL postmix failed: {SDL3.SDL_GetError()}");
            callbackRegistered = true;
            fixed (float* leftSamples = leftTone)
            fixed (float* rightSamples = rightTone)
            {
                var bytes = frameCount * sizeof(float) * 2;
                if (!SDL3.SDL_PutAudioStreamData(leftStream, (IntPtr)leftSamples, bytes) ||
                    !SDL3.SDL_PutAudioStreamData(rightStream, (IntPtr)rightSamples, bytes))
                    throw new InvalidOperationException($"Queueing spatial SDL tone failed: {SDL3.SDL_GetError()}");
            }
            SDL3.SDL_FlushAudioStream(leftStream);
            SDL3.SDL_FlushAudioStream(rightStream);
            if (!SDL3.SDL3Audio_ResumeAudioDevice(device))
                throw new InvalidOperationException($"Starting spatial SDL playback failed: {SDL3.SDL_GetError()}");
            var attempts = 0;
            while ((SDL3.SDL_GetAudioStreamQueued(leftStream) > 0 ||
                    SDL3.SDL_GetAudioStreamQueued(rightStream) > 0) && attempts++ < 300)
                SDL3.SDL_Delay(10);
            if (SDL3.SDL_GetAudioStreamQueued(leftStream) > 0 ||
                SDL3.SDL_GetAudioStreamQueued(rightStream) > 0)
                throw new TimeoutException("Spatial SDL tone streams did not drain.");
            SDL3.SDL_Delay(50);
            if (!SDL3.SDL_SetAudioPostmixCallback(device, IntPtr.Zero, IntPtr.Zero))
                throw new InvalidOperationException($"Removing spatial SDL postmix failed: {SDL3.SDL_GetError()}");
            callbackRegistered = false;
            GC.KeepAlive(callback);
            return new SpatialEnergy(probe.LeftEnergy, probe.RightEnergy, probe.Frames, probe.Frequency);
        }
        finally
        {
            if (callbackRegistered)
                SDL3.SDL_SetAudioPostmixCallback(device, IntPtr.Zero, IntPtr.Zero);
            GC.KeepAlive(callback);
            if (probeHandle.IsAllocated)
                probeHandle.Free();
            if (rightBound) SDL3.SDL_UnbindAudioStream(rightStream);
            if (leftBound) SDL3.SDL_UnbindAudioStream(leftStream);
            SDL3.SDL_DestroyAudioStream(rightStream);
            SDL3.SDL_DestroyAudioStream(leftStream);
        }
    }

    private static unsafe void CapturePostmix(IntPtr userdata, SDL3AudioSpec* spec, float* samples, int length)
    {
        if (userdata == IntPtr.Zero || spec == null || samples == null || length <= 0)
            return;
        try
        {
            var handle = GCHandle.FromIntPtr(userdata);
            if (handle.Target is MixerProbe mixerProbe)
                mixerProbe.Capture(spec, samples, length);
            else if (handle.Target is StereoProbe stereoProbe)
                stereoProbe.Capture(spec, samples, length);
        }
        catch
        {
            // Never allow a managed exception to cross SDL's real-time callback boundary.
        }
    }

    private static unsafe int RunPcm(byte[] pcm, SDL3AudioFormat format, int channels, int frequency)
    {
        using var source = new MemoryStream(pcm, writable: false);
        return RunPcm(source, format, channels, frequency);
    }

    private static unsafe int RunPcm(Stream pcm, SDL3AudioFormat format, int channels, int frequency,
        Action? rewind = null, int repetitions = 1)
    {
        _ = Platform.GetHintBoolean("librelancer_audioenabled", true);
        if (!SDL3.Supported)
        {
            Console.Error.WriteLine("SDL3 audio smoke failed: SDL3 is unavailable");
            return 1;
        }

        if (!SDL3.SDL_InitSubSystem(SDL3.SDL_InitFlags.SDL_INIT_AUDIO))
        {
            Console.Error.WriteLine($"SDL3 audio initialization failed: {SDL3.SDL_GetError()}");
            return 1;
        }

        uint device = 0;
        IntPtr stream = IntPtr.Zero;
        bool bound = false;
        try
        {
            var spec = new SDL3AudioSpec
            {
                Format = format,
                Channels = channels,
                Frequency = frequency
            };
            device = SDL3.SDL_OpenAudioDevice(DefaultPlaybackDevice, ref spec);
            if (device == 0)
                throw new InvalidOperationException($"SDL_OpenAudioDevice failed: {SDL3.SDL_GetError()}");

            stream = SDL3.SDL_CreateAudioStream(ref spec, ref spec);
            if (stream == IntPtr.Zero)
                throw new InvalidOperationException($"SDL_CreateAudioStream failed: {SDL3.SDL_GetError()}");
            if (!SDL3.SDL_BindAudioStream(device, stream))
                throw new InvalidOperationException($"SDL_BindAudioStream failed: {SDL3.SDL_GetError()}");
            bound = true;

            var blockAlign = channels * (format switch
            {
                SDL3AudioFormat.Unsigned8 => 1,
                SDL3AudioFormat.Signed16 => 2,
                SDL3AudioFormat.Float32 => 4,
                _ => throw new ArgumentOutOfRangeException(nameof(format))
            });
            var chunkBytes = QueueChunkBytes - QueueChunkBytes % blockAlign;
            var decodedChunk = new byte[chunkBytes];
            var totalBytes = 0;
            var chunks = 0;
            var completedLoops = 0;
            var currentLoopBytes = 0;
            byte[]? expectedLoopHash = null;
            using var loopHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            bool eof;
            while (completedLoops < repetitions)
            {
                var length = 0;
                eof = false;
                while (length < decodedChunk.Length)
                {
                    var read = pcm.Read(decodedChunk, length, decodedChunk.Length - length);
                    if (read == 0)
                    {
                        eof = true;
                        break;
                    }
                    length += read;
                }

                if (eof && length % blockAlign != 0)
                    throw new InvalidDataException($"Decoded PCM ended with an incomplete {blockAlign}-byte audio frame ({length} trailing bytes).");
                if (length > 0)
                {
                    while (SDL3.SDL_GetAudioStreamQueued(stream) > MaxQueuedBytes)
                        SDL3.SDL_Delay(10);
                    fixed (byte* sampleData = decodedChunk)
                    {
                        if (!SDL3.SDL_PutAudioStreamData(stream, (IntPtr)sampleData, length))
                            throw new InvalidOperationException($"SDL_PutAudioStreamData failed: {SDL3.SDL_GetError()}");
                    }
                    loopHash.AppendData(decodedChunk.AsSpan(0, length));
                    totalBytes += length;
                    currentLoopBytes += length;
                    chunks++;
                    if (chunks == 1)
                    {
                        var queuedBytes = SDL3.SDL_GetAudioStreamQueued(stream);
                        if (queuedBytes < length)
                            throw new InvalidOperationException($"SDL audio stream queued only {queuedBytes} of {length} first-chunk bytes");
                        if (!SDL3.SDL_ResumeAudioStreamDevice(stream))
                            throw new InvalidOperationException($"SDL_ResumeAudioStreamDevice failed: {SDL3.SDL_GetError()}");
                    }
                }

                if (eof)
                {
                    if (currentLoopBytes == 0)
                        throw new InvalidDataException($"Audio decoder loop {completedLoops + 1} produced no PCM frames.");
                    var loopDigest = loopHash.GetHashAndReset();
                    if (expectedLoopHash == null)
                        expectedLoopHash = loopDigest;
                    else if (!CryptographicOperations.FixedTimeEquals(expectedLoopHash, loopDigest))
                        throw new InvalidDataException($"Audio decoder loop {completedLoops + 1} did not reproduce identical PCM.");
                    completedLoops++;
                    if (completedLoops == repetitions)
                        break;
                    rewind!();
                    currentLoopBytes = 0;
                }
            }

            if (totalBytes == 0 || chunks < 2 || completedLoops != repetitions)
                throw new InvalidDataException($"Decoded PCM stream was empty or too short for incremental playback ({totalBytes} bytes in {chunks} chunks).");

            var drainAttempts = 0;
            while (SDL3.SDL_GetAudioStreamQueued(stream) > 0 && drainAttempts++ < 1000)
                SDL3.SDL_Delay(10);
            var remaining = SDL3.SDL_GetAudioStreamQueued(stream);
            if (remaining != 0)
                throw new TimeoutException($"SDL audio stream did not drain; {remaining} bytes remain queued");

            Console.WriteLine($"SDL3 incremental audio stream smoke passed: device={device}, decoded={totalBytes} bytes while playing, loops={completedLoops}, chunks={chunks}, loopPcmIdentical={(repetitions > 1 ? "yes" : "not-tested")}, drained={remaining}, format={format}/{channels}ch/{frequency}Hz");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"SDL3 audio output smoke failed: {e.Message}");
            return 1;
        }
        finally
        {
            if (bound)
                SDL3.SDL_UnbindAudioStream(stream);
            if (stream != IntPtr.Zero)
                SDL3.SDL_DestroyAudioStream(stream);
            if (device != 0)
                SDL3.SDL_CloseAudioDevice(device);
            SDL3.SDL_QuitSubSystem(SDL3.SDL_InitFlags.SDL_INIT_AUDIO);
        }
    }
}
}
