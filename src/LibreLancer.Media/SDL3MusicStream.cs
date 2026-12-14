// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.IO;

namespace LibreLancer.Media;

/// <summary>Incrementally decodes and queues music PCM into an SDL3 audio stream.</summary>
internal sealed class SDL3MusicStream : IMusicStream
{
    private const int ChunkBytes = 8192;
    private const int HighWaterBytes = 65536;
    private const int LowWaterBytes = 32768;

    private readonly SDL3AudioDevice owner;
    private readonly StreamingSound sound;
    private readonly byte[] buffer;
    private readonly int blockAlign;
    private IntPtr stream;
    private bool looping;
    private bool ended;
    private bool flushed;
    private bool readSinceLoopStart;
    private bool playing;
    private float gain = 1;

    public int QueuedBytes => stream == IntPtr.Zero ? 0 : Math.Max(0, SDL3.SDL_GetAudioStreamQueued(stream));

    public float Gain
    {
        set
        {
            gain = Math.Clamp(value, 0, 1);
            if (stream != IntPtr.Zero && !SDL3.SDL_SetAudioStreamGain(stream, gain))
                FLLog.Warning("Music", $"SDL3 music gain update failed: {SDL3.SDL_GetError()}");
        }
    }

    public SDL3MusicStream(SDL3AudioDevice device, StreamingSound sound)
    {
        owner = device;
        this.sound = sound;
        var (format, channels, sampleBytes) = sound.Format switch
        {
            Al.AL_FORMAT_MONO8 => (SDL3AudioFormat.Unsigned8, 1, 1),
            Al.AL_FORMAT_MONO16 => (SDL3AudioFormat.Signed16, 1, 2),
            Al.AL_FORMAT_STEREO8 => (SDL3AudioFormat.Unsigned8, 2, 1),
            Al.AL_FORMAT_STEREO16 => (SDL3AudioFormat.Signed16, 2, 2),
            _ => (default, 0, 0)
        };
        if (channels == 0)
            throw new NotSupportedException($"SDL3 music does not support PCM format 0x{sound.Format:X4}.");
        if (sound.Frequency <= 0)
            throw new InvalidDataException("Music decoder reported an invalid sample rate.");

        blockAlign = channels * sampleBytes;
        buffer = new byte[ChunkBytes];
        var input = new SDL3AudioSpec { Format = format, Channels = channels, Frequency = sound.Frequency };
        var output = new SDL3AudioSpec { Format = SDL3AudioFormat.Float32, Channels = 2, Frequency = 48000 };
        stream = SDL3.SDL_CreateAudioStream(ref input, ref output);
        if (stream == IntPtr.Zero)
            throw new InvalidOperationException($"SDL3 music stream creation failed: {SDL3.SDL_GetError()}");
        if (!device.BindStream(stream))
        {
            var error = SDL3.SDL_GetError();
            SDL3.SDL_DestroyAudioStream(stream);
            stream = IntPtr.Zero;
            throw new InvalidOperationException($"SDL3 music stream bind failed: {error}");
        }
    }

    public void Begin(bool looping)
    {
        this.looping = looping;
        ended = false;
        flushed = false;
        readSinceLoopStart = false;
        if (!SDL3.SDL_SetAudioStreamGain(stream, gain))
            throw new InvalidOperationException($"SDL3 music gain setup failed: {SDL3.SDL_GetError()}");
        FillToHighWater();
        if (QueuedBytes > 0 && !SDL3.SDL_ResumeAudioStreamDevice(stream))
            throw new InvalidOperationException($"SDL3 music stream resume failed: {SDL3.SDL_GetError()}");
        playing = QueuedBytes > 0;
    }

    public bool Update()
    {
        if (stream == IntPtr.Zero || !playing)
            return false;
        if (!ended && QueuedBytes < LowWaterBytes)
            FillToHighWater();
        if (ended && !looping && !flushed)
        {
            if (!SDL3.SDL_FlushAudioStream(stream))
                FLLog.Warning("Music", $"SDL3 music stream flush failed: {SDL3.SDL_GetError()}");
            flushed = true;
        }
        if (ended && QueuedBytes == 0)
        {
            playing = false;
            return false;
        }
        return true;
    }

    private unsafe void FillToHighWater()
    {
        while (!ended && QueuedBytes < HighWaterBytes)
        {
            var length = ReadChunk();
            if (length > 0)
            {
                fixed (byte* pcm = buffer)
                {
                    if (!SDL3.SDL_PutAudioStreamData(stream, (IntPtr)pcm, length))
                        throw new InvalidOperationException($"SDL3 music PCM queue failed: {SDL3.SDL_GetError()}");
                }
                readSinceLoopStart = true;
                continue;
            }

            if (looping && readSinceLoopStart)
            {
                sound.Data.Seek(0, SeekOrigin.Begin);
                readSinceLoopStart = false;
                continue;
            }
            ended = true;
        }
    }

    private int ReadChunk()
    {
        var length = 0;
        while (length < buffer.Length)
        {
            var count = sound.Data.Read(buffer, length, buffer.Length - length);
            if (count == 0)
                break;
            length += count;
        }
        var aligned = length - length % blockAlign;
        if (aligned != length)
            FLLog.Warning("Music", $"Dropping {length - aligned} trailing bytes from an incomplete PCM frame.");
        return aligned;
    }

    public void Dispose()
    {
        playing = false;
        if (stream != IntPtr.Zero)
        {
            // Device disposal may already have invalidated the binding.
            // UnbindStream is idempotent and keeps the device's recovery list current.
            // The device reference is retained for the whole track lifetime.
            owner.UnbindStream(stream);
            SDL3.SDL_DestroyAudioStream(stream);
            stream = IntPtr.Zero;
        }
        sound.Dispose();
    }
}
