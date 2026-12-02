// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace LibreLancer.Media;

internal interface IMusicStream : IDisposable
{
    float Gain { set; }
    void Begin(bool looping);
    bool Update();
}

public class MusicPlayer
{
    private IMusicStream? sound;
    private IMusicStream? oldSound;
    private SDL3AudioDevice? sdlAudio;

    public float Volume
    {
        get { return _volume; }
        set { _volume = value; }
    }

    internal Queue<uint> Buffers = new Queue<uint>();
    private uint[] sources = [];

    private int sourceIdx = 0;
    private bool inited = false;

    private uint GetSource()
    {
        if (sourceIdx >= sources.Length)
        {
            sourceIdx = 0;
        }

        return sources[sourceIdx++];
    }

    private AudioManager audio;
    internal MusicPlayer(AudioManager audio)
    {
        this.audio = audio;
    }

    internal void Init(SDL3AudioDevice? sdlAudio, params uint[] sources)
    {
        inited = true;
        this.sdlAudio = sdlAudio;
        this.sources = sources;
        if (sources.Length > 0)
            for (int i = 0; i < 24; i++)
                Buffers.Enqueue(Al.GenBuffer());
    }

    internal bool UsingSDL3 => sound is SDL3MusicStream;
    internal int SDL3QueuedBytes => sound is SDL3MusicStream sdlStream ? sdlStream.QueuedBytes : 0;


    private float _volume = 1.0f;
    private float currentAttenuation = 0;
    private float oldAttenuation = 0;

    private double crossFadeTime = 0;
    private double crossFadeDuration = 0;

    internal void Update(double elapsed)
    {
        if (!inited)
            return;
        if (oldSound != null)
        {
            bool oldActive;
            try
            {
                oldActive = oldSound.Update();
            }
            catch (Exception exception)
            {
                FLLog.Warning("Music", $"Fading music stream failed: {exception.Message}");
                oldActive = false;
            }
            if (oldActive)
            {
                crossFadeTime += elapsed;
                if (crossFadeTime >= crossFadeDuration)
                {
                    crossFadeTime = crossFadeDuration = 0;
                    oldSound.Dispose();
                    oldSound = null;
                    FLLog.Debug("Music", "Fade complete");
                }
                else if (crossFadeDuration > 0)
                {
                    oldSound.Gain = GetGain(1.0 - (crossFadeTime / crossFadeDuration), oldAttenuation);
                }
            }
            else
            {
                oldSound.Dispose();
                oldSound = null;
            }
        }

        if (sound != null)
        {
            var active = false;
            try
            {
                UpdateGain();
                active = sound.Update();
            }
            catch (Exception exception)
            {
                FLLog.Warning("Music", $"Music stream failed: {exception.Message}");
            }
            if (!active)
            {
                FLLog.Debug("Music", "Streaming source reached its terminal state");
                sound.Dispose();
                sound = null;
                State = PlayState.Stopped;
            }
        }
    }

    internal void StopInternal(float fadeOut)
    {
        if (!inited)
            return;
        oldSound?.Dispose();
        oldSound = null;
        if (sound != null)
        {
            if (fadeOut > 0)
            {
                oldSound = sound;
                oldAttenuation = currentAttenuation;
                sound = null;
                crossFadeDuration = fadeOut;
                crossFadeTime = 0;
            }
            else
            {
                FLLog.Debug("Music", "Stop() no fade");
                sound.Dispose();
                sound = null;
            }
        }
    }

    public void Play(Stream stream, float crossFade, float attenuation = 0, bool loop = false)
    {
        State = PlayState.Playing;
        audio.QueueMessage(new AudioEventMessage()
        {
            Type = AudioEvent.MusicPlay,
            Data = new Vector3(crossFade, attenuation, loop ? 1 : 0),
            Stream = stream
        });
    }

    internal void PlayInternal(Stream stream, float crossFade, float attenuation, bool loop)
    {
        if (!inited)
            return;
        if (oldSound != null)
        {
            oldSound.Dispose();
            oldSound = null;
        }

        if (crossFade <= 0)
        {
            FLLog.Debug("Music", "Play() no fade");
            if (sound != null)
            {
                sound.Dispose();
                sound = null;
            }
        }
        else
        {
            crossFadeDuration = crossFade;
            crossFadeTime = 0;
            oldSound = sound;
            oldAttenuation = currentAttenuation;
        }

        var data = SoundLoader.Open(stream);
        if (sdlAudio != null)
        {
            try
            {
                sound = new SDL3MusicStream(sdlAudio, data);
            }
            catch (Exception exception)
            {
                if (sources.Length > 0)
                {
                    FLLog.Warning("Music", $"SDL3 stream setup failed; falling back to OpenAL: {exception.Message}");
                    sound = new StreamingSource(this, data, GetSource(), "Music Stream");
                }
                else
                {
                    FLLog.Warning("Music", $"SDL3 stream setup failed and OpenAL is unavailable: {exception.Message}");
                    data.Dispose();
                    sound = null;
                    State = PlayState.Stopped;
                    return;
                }
            }
        }
        else
        {
            sound = new StreamingSource(this, data, GetSource(), "Music Stream");
        }
        currentAttenuation = attenuation;
        UpdateGain();
        try
        {
            sound.Begin(loop);
        }
        catch (Exception exception)
        {
            FLLog.Warning("Music", $"Music stream could not start: {exception.Message}");
            sound.Dispose();
            sound = null;
            State = PlayState.Stopped;
        }
    }

    private float GetGain(double amount, float attenuation)
    {
        return ALUtils.LinearToAlGain((float)amount * _volume) * ALUtils.DbToAlGain(attenuation);
    }

    private void UpdateGain()
    {
        sound?.Gain = crossFadeDuration > 0
            ? GetGain(crossFadeTime / crossFadeDuration, currentAttenuation)
            : GetGain(1, currentAttenuation);
    }

    public void Stop(float fadeOut)
    {
        State = PlayState.Stopped;
        audio.QueueMessage(new AudioEventMessage() { Type = AudioEvent.MusicStop, Data = new Vector3(fadeOut, 0, 0)});
    }

    public PlayState State { get; private set; } = PlayState.Stopped;
}
