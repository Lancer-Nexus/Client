// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibreLancer;

namespace LibreLancer.Media;

/// <summary>SDL3 playback for one-shot and looping sound effects.</summary>
internal sealed class SDL3AudioDevice : IDisposable
{
    private sealed class Voice(SoundInstance instance, IntPtr leftStream, IntPtr rightStream,
        SoundData.SoundDataRef reference, bool spatial,
        bool looping, int channels, int sampleBytes, int dataPosition)
    {
        public IntPtr LeftStream { get; } = leftStream;
        public SoundInstance Instance { get; } = instance;
        public IntPtr RightStream { get; } = rightStream;
        public SoundData.SoundDataRef Reference { get; } = reference;
        public SoundData Data => Reference.Target;
        public bool Spatial { get; } = spatial;
        public bool Looping { get; } = looping;
        public int Channels { get; } = channels;
        public int SampleBytes { get; } = sampleBytes;
        public int DataPosition { get; set; } = dataPosition;
        public byte[]? LoopInput { get; } = looping ? new byte[LoopChunkFrames * channels * sampleBytes] : null;
        public byte[]? LoopLeft { get; } = looping && spatial ? new byte[LoopChunkFrames * sampleBytes * 2] : null;
        public byte[]? LoopRight { get; } = looping && spatial ? new byte[LoopChunkFrames * sampleBytes * 2] : null;
        public bool QueueWarningLogged { get; set; }
        public float PlaybackPitch { get; set; } = Math.Max(0.001f, instance.SetProperties.Pitch);
    }

    private const uint DefaultPlaybackDevice = uint.MaxValue;
    private const int MaximumVoices = 125;
    private const int OutputFrequency = 48000;
    private const int LoopChunkFrames = 8192;
    private const int MinimumLoopQueuedBytes = 16384;
    private const int MaximumLoopQueuedBytes = 262144;
    private readonly Dictionary<SoundInstance, Voice> voices = new();
    private readonly HashSet<IntPtr> streams = new();
    private uint device;
    private bool ownsAudioSubsystem;
    private bool disposed;
    private long nextDeviceHealthCheck;
    private bool deviceWarningLogged;

    private static string AudioDrivers()
    {
        var count = SDL3.SDL3Audio_GetNumAudioDrivers();
        if (count <= 0)
            return "none compiled";
        return string.Join(", ", Enumerable.Range(0, count).Select(i =>
            System.Runtime.InteropServices.Marshal.PtrToStringUTF8(SDL3.SDL3Audio_GetAudioDriver(i)) ?? "unknown"));
    }

    public bool Open()
    {
        if (!SDL3.Supported)
            return false;
        if (!SDL3.SDL_InitSubSystem(SDL3.SDL_InitFlags.SDL_INIT_AUDIO))
        {
            FLLog.Warning("Audio", $"SDL3 audio initialization failed: {SDL3.SDL_GetError()} (available drivers: {AudioDrivers()})");
            return false;
        }
        ownsAudioSubsystem = true;

        var spec = new SDL3AudioSpec
        {
            Format = SDL3AudioFormat.Float32,
            Channels = 2,
            Frequency = OutputFrequency
        };
        device = SDL3.SDL_OpenAudioDevice(DefaultPlaybackDevice, ref spec);
        if (device == 0)
        {
            FLLog.Warning("Audio", $"SDL3 playback device open failed: {SDL3.SDL_GetError()}");
            Dispose();
            return false;
        }
        if (!SDL3.SDL3Audio_ResumeAudioDevice(device))
        {
            FLLog.Warning("Audio", $"SDL3 playback device resume failed: {SDL3.SDL_GetError()}");
            Dispose();
            return false;
        }
        FLLog.Info("Audio", $"SDL3 playback device opened at {spec.Frequency} Hz, {spec.Channels} channels");
        return true;
    }

    public bool HasVoice(SoundInstance instance) => voices.ContainsKey(instance);
    public uint DeviceId => device;

    public bool BindStream(IntPtr stream)
    {
        if (device == 0 || disposed || !SDL3.SDL_BindAudioStream(device, stream))
            return false;
        streams.Add(stream);
        return true;
    }

    public void UnbindStream(IntPtr stream)
    {
        if (streams.Remove(stream))
            SDL3.SDL_UnbindAudioStream(stream);
    }

    internal float InspectVoiceGainForSmoke(SoundInstance instance) => instance == null
        ? SDL3.SDL3Audio_GetAudioDeviceGain(device) : voices.TryGetValue(instance, out var voice)
        ? SDL3.SDL_GetAudioStreamGain(voice.LeftStream) : float.NaN;

    public bool HasSpatialVoice(SoundInstance instance) =>
        voices.TryGetValue(instance, out var voice) && voice.Spatial;

    public int QueuedBytes(SoundInstance instance)
    {
        if (!voices.TryGetValue(instance, out var voice))
            return 0;
        var queued = SDL3.SDL_GetAudioStreamQueued(voice.LeftStream);
        return voice.Spatial ? Math.Min(queued, SDL3.SDL_GetAudioStreamQueued(voice.RightStream)) : queued;
    }

    public unsafe bool TryStart(SoundInstance instance, float offset, float leftGain, float rightGain,
        bool spatial, bool looping)
    {
        if (device == 0 || disposed || instance.SoundData.Data is null || instance.SoundData.DataLength <= 0)
            return false;
        Stop(instance);
        if (voices.Count >= MaximumVoices)
        {
            Voice? lowestPriority = null;
            foreach (var activeVoice in voices.Values)
            {
                if (lowestPriority == null || activeVoice.Instance.Priority < lowestPriority.Instance.Priority)
                    lowestPriority = activeVoice;
            }

            // Match AudioManager's OpenAL source policy: a new sound may replace
            // only a strictly lower-priority voice. Equal-priority sounds keep
            // their existing slot, so playback remains deterministic at capacity.
            if (lowestPriority == null || instance.Priority <= lowestPriority.Instance.Priority)
                return false;

            Stop(lowestPriority.Instance);
            lowestPriority.Instance.PlayingOnSDL3 = false;
        }

        var (format, channels, sampleBytes) = instance.SoundData.Format switch
        {
            Al.AL_FORMAT_MONO8 => (SDL3AudioFormat.Unsigned8, 1, 1),
            Al.AL_FORMAT_MONO16 => (SDL3AudioFormat.Signed16, 1, 2),
            Al.AL_FORMAT_STEREO8 => (SDL3AudioFormat.Unsigned8, 2, 1),
            Al.AL_FORMAT_STEREO16 => (SDL3AudioFormat.Signed16, 2, 2),
            _ => (default, 0, 0)
        };
        if (channels == 0)
        {
            FLLog.Warning("Audio", $"SDL3 cannot play OpenAL format 0x{instance.SoundData.Format:X4}; using OpenAL fallback");
            return false;
        }
        var inputSpec = new SDL3AudioSpec
        {
            Format = format,
            Channels = spatial ? 2 : channels,
            Frequency = instance.SoundData.Frequency
        };
        var outputSpec = new SDL3AudioSpec
        {
            Format = SDL3AudioFormat.Float32,
            Channels = 2,
            Frequency = OutputFrequency
        };
        var leftStream = SDL3.SDL_CreateAudioStream(ref inputSpec, ref outputSpec);
        if (leftStream == IntPtr.Zero)
        {
            FLLog.Warning("Audio", $"SDL3 sound stream creation failed: {SDL3.SDL_GetError()}");
            return false;
        }
        var rightStream = spatial ? SDL3.SDL_CreateAudioStream(ref inputSpec, ref outputSpec) : IntPtr.Zero;
        if (spatial && rightStream == IntPtr.Zero)
        {
            FLLog.Warning("Audio", $"SDL3 spatial right-channel stream creation failed: {SDL3.SDL_GetError()}");
            SDL3.SDL_DestroyAudioStream(leftStream);
            return false;
        }

        var dataReference = instance.SoundData.Acquire();
        var retained = true;
        var leftBound = false;
        var rightBound = false;
        try
        {
            if (!BindStream(leftStream))
                throw new InvalidOperationException($"SDL3 left sound stream bind failed: {SDL3.SDL_GetError()}");
            leftBound = true;
            if (spatial)
            {
                if (!BindStream(rightStream))
                    throw new InvalidOperationException($"SDL3 right sound stream bind failed: {SDL3.SDL_GetError()}");
                rightBound = true;
            }
            var frameBytes = channels * sampleBytes;
            var startFrame = Math.Clamp((long)(Math.Max(0, offset) * instance.SoundData.Frequency), 0,
                instance.SoundData.DataLength / frameBytes);
            var startByte = checked((int)(startFrame * frameBytes));
            var byteCount = instance.SoundData.DataLength - startByte;
            var pcm = IntPtr.Add(instance.SoundData.Data.Handle, startByte);
            if (byteCount > 0 && looping)
            {
                var voice = new Voice(instance, leftStream, rightStream, dataReference, spatial, true,
                    channels, sampleBytes, startByte);
                QueueLoopData(voice, GetLoopTargetQueuedBytes(voice));
                if (SDL3.SDL_GetAudioStreamQueued(leftStream) <= 0 ||
                    (spatial && SDL3.SDL_GetAudioStreamQueued(rightStream) <= 0))
                    throw new InvalidOperationException("SDL3 loop stream was not initially queued.");
                if (!SDL3.SDL_SetAudioStreamGain(leftStream, Math.Clamp(leftGain, 0, 1)) ||
                    (spatial && !SDL3.SDL_SetAudioStreamGain(rightStream, Math.Clamp(rightGain, 0, 1))))
                    throw new InvalidOperationException($"SDL3 sound gain setup failed: {SDL3.SDL_GetError()}");
                var loopPitch = Math.Max(0.001f, instance.SetProperties.Pitch);
                if (!SDL3.SDL3Audio_SetAudioStreamFrequencyRatio(leftStream, loopPitch) ||
                    (spatial && !SDL3.SDL3Audio_SetAudioStreamFrequencyRatio(rightStream, loopPitch)))
                    throw new InvalidOperationException($"SDL3 sound pitch setup failed: {SDL3.SDL_GetError()}");
                voices.Add(instance, voice);
                instance.SDL3QueuedBytes = QueuedBytesForVoice(voice);
                retained = false;
                return true;
            }
            if (byteCount > 0 && spatial)
            {
                var (leftPcm, rightPcm) = SplitSpatialPcm(pcm, byteCount, channels, sampleBytes);
                fixed (byte* leftData = leftPcm)
                fixed (byte* rightData = rightPcm)
                {
                    var stereoBytes = leftPcm.Length;
                    if (!SDL3.SDL_PutAudioStreamData(leftStream, (IntPtr)leftData, stereoBytes) ||
                        !SDL3.SDL_PutAudioStreamData(rightStream, (IntPtr)rightData, stereoBytes))
                        throw new InvalidOperationException($"SDL3 spatial sound queue failed: {SDL3.SDL_GetError()}");
                }
            }
            else if (byteCount > 0 && !SDL3.SDL_PutAudioStreamData(leftStream, pcm, byteCount))
            {
                throw new InvalidOperationException($"SDL3 sound queue failed: {SDL3.SDL_GetError()}");
            }
            if (!SDL3.SDL_SetAudioStreamGain(leftStream, Math.Clamp(leftGain, 0, 1)) ||
                (spatial && !SDL3.SDL_SetAudioStreamGain(rightStream, Math.Clamp(rightGain, 0, 1))))
                throw new InvalidOperationException($"SDL3 sound gain setup failed: {SDL3.SDL_GetError()}");
            var pitch = Math.Max(0.001f, instance.SetProperties.Pitch);
            if (!SDL3.SDL3Audio_SetAudioStreamFrequencyRatio(leftStream, pitch) ||
                (spatial && !SDL3.SDL3Audio_SetAudioStreamFrequencyRatio(rightStream, pitch)))
                throw new InvalidOperationException($"SDL3 sound pitch setup failed: {SDL3.SDL_GetError()}");
            var oneShotVoice = new Voice(instance, leftStream, rightStream, dataReference, spatial, false,
                channels, sampleBytes, instance.SoundData.DataLength);
            voices.Add(instance, oneShotVoice);
            instance.SDL3QueuedBytes = QueuedBytesForVoice(oneShotVoice);
            retained = false;
            return true;
        }
        catch (Exception exception)
        {
            FLLog.Warning("Audio", $"SDL3 sound playback setup failed: {exception.Message}");
            if (rightBound)
                UnbindStream(rightStream);
            if (leftBound)
                UnbindStream(leftStream);
            if (rightStream != IntPtr.Zero)
                SDL3.SDL_DestroyAudioStream(rightStream);
            SDL3.SDL_DestroyAudioStream(leftStream);
            return false;
        }
        finally
        {
            if (retained)
                dataReference.Dispose();
        }
    }

    public unsafe void Update()
    {
        CheckDeviceHealth();
        foreach (var pair in voices)
        {
            var voice = pair.Value;
            if (!voice.Looping)
                continue;
            try
            {
                var target = GetLoopTargetQueuedBytes(voice);
                if (QueuedBytesForVoice(voice) < target)
                    QueueLoopData(voice, target);
                voice.QueueWarningLogged = false;
                pair.Key.SDL3QueuedBytes = QueuedBytesForVoice(voice);
            }
            catch (Exception exception)
            {
                if (!voice.QueueWarningLogged)
                    FLLog.Warning("Audio", $"SDL3 loop refill failed: {exception.Message}");
                voice.QueueWarningLogged = true;
                pair.Key.SDL3QueuedBytes = QueuedBytesForVoice(voice);
            }
        }
    }

    private void CheckDeviceHealth()
    {
        var now = Environment.TickCount64;
        if (now < nextDeviceHealthCheck || device == 0 || disposed)
            return;
        nextDeviceHealthCheck = now + 2000;

        var healthy = SDL3.SDL3Audio_GetAudioDeviceFormat(device, out _, out _);
        if (healthy)
        {
            foreach (var stream in streams)
            {
                if (SDL3.SDL3Audio_GetAudioStreamDevice(stream) != device)
                {
                    healthy = false;
                    break;
                }
            }
        }
        if (healthy)
        {
            deviceWarningLogged = false;
            return;
        }

        if (TryReopenDefaultDevice())
        {
            deviceWarningLogged = false;
            return;
        }
        if (!deviceWarningLogged)
            FLLog.Warning("Audio", $"SDL3 playback device is unavailable; retrying the system default: {SDL3.SDL_GetError()}");
        deviceWarningLogged = true;
    }

    private bool TryReopenDefaultDevice()
    {
        var output = new SDL3AudioSpec
        {
            Format = SDL3AudioFormat.Float32,
            Channels = 2,
            Frequency = OutputFrequency
        };
        var replacement = SDL3.SDL_OpenAudioDevice(DefaultPlaybackDevice, ref output);
        if (replacement == 0)
            return false;

        var previous = device;
        foreach (var stream in streams)
            SDL3.SDL_UnbindAudioStream(stream);

        var rebound = new List<IntPtr>();
        var success = true;
        foreach (var stream in streams)
        {
            if (!SDL3.SDL_BindAudioStream(replacement, stream))
            {
                success = false;
                break;
            }
            rebound.Add(stream);
            if (!SDL3.SDL_ResumeAudioStreamDevice(stream))
            {
                success = false;
                break;
            }
        }
        if (success && SDL3.SDL3Audio_ResumeAudioDevice(replacement))
        {
            device = replacement;
            SDL3.SDL3Audio_SetAudioDeviceGain(device, Math.Clamp(masterGain, 0, 1));
            if (previous != 0)
                SDL3.SDL_CloseAudioDevice(previous);
            FLLog.Info("Audio", $"SDL3 playback recovered on the system default at {output.Frequency} Hz");
            return true;
        }

        foreach (var stream in rebound)
            SDL3.SDL_UnbindAudioStream(stream);
        foreach (var stream in streams)
        {
            if (!SDL3.SDL_BindAudioStream(previous, stream))
            {
                FLLog.Error("Audio", "SDL3 failed to restore an audio stream to the previous device");
                continue;
            }
            if (!SDL3.SDL_ResumeAudioStreamDevice(stream))
                FLLog.Error("Audio", "SDL3 failed to resume an audio stream on the previous device");
        }
        SDL3.SDL_CloseAudioDevice(replacement);
        return false;
    }

    internal bool ReopenDefaultDeviceForSmoke() => TryReopenDefaultDevice();

    private static int QueuedBytesForVoice(Voice voice)
    {
        var queued = SDL3.SDL_GetAudioStreamQueued(voice.LeftStream);
        return voice.Spatial ? Math.Min(queued, SDL3.SDL_GetAudioStreamQueued(voice.RightStream)) : queued;
    }

    private static int GetLoopTargetQueuedBytes(Voice voice)
    {
        var channels = voice.Spatial ? 2 : voice.Channels;
        var streamFrameBytes = channels * voice.SampleBytes;
        return CalculateLoopQueueTarget(voice.Data.Frequency, voice.PlaybackPitch, streamFrameBytes);
    }

    internal static int CalculateLoopQueueTarget(int frequency, float playbackPitch, int streamFrameBytes)
    {
        var pitch = Math.Clamp(playbackPitch, 0.1f, 16f);
        var bufferedFrames = (int)Math.Ceiling(frequency * pitch * 0.08);
        return Math.Clamp(bufferedFrames * streamFrameBytes,
            MinimumLoopQueuedBytes, MaximumLoopQueuedBytes);
    }

    private static unsafe void QueueLoopData(Voice voice, int targetQueuedBytes)
    {
        var input = voice.LoopInput!;
        var dataFrameBytes = voice.Channels * voice.SampleBytes;
        var streamFrameBytes = (voice.Spatial ? 2 : voice.Channels) * voice.SampleBytes;
        var leftQueued = SDL3.SDL_GetAudioStreamQueued(voice.LeftStream);
        var rightQueued = voice.Spatial ? SDL3.SDL_GetAudioStreamQueued(voice.RightStream) : leftQueued;
        var queued = Math.Min(leftQueued, rightQueued);
        while (queued < targetQueuedBytes)
        {
            var requestedFrames = Math.Min(LoopChunkFrames,
                Math.Max(1, (targetQueuedBytes - queued + streamFrameBytes - 1) / streamFrameBytes));
            var inputBytes = checked(requestedFrames * dataFrameBytes);
            var written = 0;
            while (written < inputBytes)
            {
                if (voice.DataPosition >= voice.Data.DataLength)
                    voice.DataPosition = 0;
                var count = Math.Min(inputBytes - written, voice.Data.DataLength - voice.DataPosition);
                if (count <= 0 || count % dataFrameBytes != 0)
                    throw new InvalidDataException("SDL3 loop PCM has an invalid frame boundary.");
                System.Runtime.InteropServices.Marshal.Copy(
                    IntPtr.Add(voice.Data.Data!.Handle, voice.DataPosition), input, written, count);
                voice.DataPosition += count;
                written += count;
            }

            var queuedBytes = inputBytes;
            fixed (byte* inputData = input)
            {
                if (voice.Spatial)
                {
                    FillSpatialPcm(input, inputBytes, voice.Channels, voice.SampleBytes,
                        voice.LoopLeft!, voice.LoopRight!);
                    fixed (byte* leftData = voice.LoopLeft)
                    fixed (byte* rightData = voice.LoopRight)
                    {
                        queuedBytes = requestedFrames * streamFrameBytes;
                        if (!SDL3.SDL_PutAudioStreamData(voice.LeftStream, (IntPtr)leftData, queuedBytes) ||
                            !SDL3.SDL_PutAudioStreamData(voice.RightStream, (IntPtr)rightData, queuedBytes))
                            throw new InvalidOperationException($"SDL3 spatial loop queue failed: {SDL3.SDL_GetError()}");
                    }
                }
                else if (!SDL3.SDL_PutAudioStreamData(voice.LeftStream, (IntPtr)inputData, inputBytes))
                {
                    throw new InvalidOperationException($"SDL3 loop queue failed: {SDL3.SDL_GetError()}");
                }
            }
            queued += queuedBytes;
        }
    }

    private static (byte[] Left, byte[] Right) SplitSpatialPcm(IntPtr source, int byteCount,
        int channels, int sampleBytes)
    {
        var sourceBytesPerFrame = checked(channels * sampleBytes);
        if (byteCount % sourceBytesPerFrame != 0)
            throw new InvalidDataException("Spatial PCM ended with an incomplete audio frame.");
        var frames = byteCount / sourceBytesPerFrame;
        var input = new byte[byteCount];
        System.Runtime.InteropServices.Marshal.Copy(source, input, 0, input.Length);
        var left = new byte[checked(frames * sampleBytes * 2)];
        var right = new byte[left.Length];
        FillSpatialPcm(input, byteCount, channels, sampleBytes, left, right);
        return (left, right);
    }

    private static void FillSpatialPcm(byte[] input, int byteCount, int channels, int sampleBytes,
        byte[] left, byte[] right)
    {
        var sourceBytesPerFrame = checked(channels * sampleBytes);
        var frames = byteCount / sourceBytesPerFrame;
        var silence = sampleBytes == 1 ? (byte)128 : (byte)0;
        for (var i = 0; i < frames; i++)
        {
            var inputOffset = i * sourceBytesPerFrame;
            var outputOffset = i * sampleBytes * 2;
            if (sampleBytes == 1)
            {
                var mono = channels == 1
                    ? input[inputOffset]
                    : (byte)((input[inputOffset] + input[inputOffset + 1]) / 2);
                left[outputOffset] = mono;
                right[outputOffset + 1] = mono;
            }
            else
            {
                var leftSample = BinaryPrimitives.ReadInt16LittleEndian(input.AsSpan(inputOffset, 2));
                var mono = channels == 1
                    ? leftSample
                    : (leftSample + BinaryPrimitives.ReadInt16LittleEndian(input.AsSpan(inputOffset + 2, 2))) / 2;
                BinaryPrimitives.WriteInt16LittleEndian(left.AsSpan(outputOffset, 2), (short)mono);
                BinaryPrimitives.WriteInt16LittleEndian(right.AsSpan(outputOffset + 2, 2), (short)mono);
            }
            left.AsSpan(outputOffset + sampleBytes, sampleBytes).Fill(silence);
            right.AsSpan(outputOffset, sampleBytes).Fill(silence);
        }
    }

    public void SetGain(SoundInstance instance, float leftGain, float rightGain)
    {
        if (!voices.TryGetValue(instance, out var voice))
            return;
        var leftSuccess = SDL3.SDL_SetAudioStreamGain(voice.LeftStream, Math.Clamp(leftGain, 0, 1));
        var rightSuccess = !voice.Spatial ||
                           SDL3.SDL_SetAudioStreamGain(voice.RightStream, Math.Clamp(rightGain, 0, 1));
        if (!leftSuccess || !rightSuccess)
            FLLog.Warning("Audio", $"SDL3 source gain update failed: {SDL3.SDL_GetError()}");
    }

    public void SetPitch(SoundInstance instance, float pitch)
    {
        if (!voices.TryGetValue(instance, out var voice))
            return;
        var ratio = Math.Max(0.001f, pitch);
        var leftSuccess = SDL3.SDL3Audio_SetAudioStreamFrequencyRatio(voice.LeftStream, ratio);
        var rightSuccess = !voice.Spatial ||
                           SDL3.SDL3Audio_SetAudioStreamFrequencyRatio(voice.RightStream, ratio);
        if (!leftSuccess || !rightSuccess)
            FLLog.Warning("Audio", $"SDL3 source pitch update failed: {SDL3.SDL_GetError()}");
        else
            voice.PlaybackPitch = ratio;
    }

    public void SetMasterGain(float gain)
    {
        masterGain = Math.Clamp(gain, 0, 1);
        if (device != 0 && !SDL3.SDL3Audio_SetAudioDeviceGain(device, masterGain))
            FLLog.Warning("Audio", $"SDL3 master gain update failed: {SDL3.SDL_GetError()}");
    }

    private float masterGain = 1;

    public void Stop(SoundInstance instance)
    {
        if (!voices.Remove(instance, out var voice))
            return;
        instance.SDL3QueuedBytes = 0;
        UnbindStream(voice.LeftStream);
        if (voice.Spatial)
            UnbindStream(voice.RightStream);
        SDL3.SDL_DestroyAudioStream(voice.LeftStream);
        if (voice.Spatial)
            SDL3.SDL_DestroyAudioStream(voice.RightStream);
        voice.Reference.Dispose();
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        foreach (var instance in new List<SoundInstance>(voices.Keys))
            Stop(instance);
        if (device != 0)
        {
            SDL3.SDL_CloseAudioDevice(device);
            device = 0;
        }
        if (ownsAudioSubsystem)
        {
            SDL3.SDL_QuitSubSystem(SDL3.SDL_InitFlags.SDL_INIT_AUDIO);
            ownsAudioSubsystem = false;
        }
    }
}
