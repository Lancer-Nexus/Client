// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.IO;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

namespace LibreLancer.Media;

public unsafe class AudioManager
{
    // openal-soft has a max of 256 sources
    // but we don't want priority-based culling to take too long.
    private const int MAX_SOURCES = 128;

    public MusicPlayer Music { get; }
    internal IUIThread UIThread;
    private float _masterVolume = 1.0f;
    private float _sfxVolumeValue = 1.0f;
    private float _voiceVolumeValue = 1.0f;
    private Thread audioThread;
    private SDL3AudioDevice? sdlAudio;

    public float UpdateTime;
    public int FreeSources;
    public int PlayingInstances;

    internal uint SDL3AudioDeviceIdForSmoke => sdlAudio?.DeviceId ?? 0;

    internal Task<bool> ReopenSDL3DeviceForSmoke()
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        QueueMessage(new AudioEventMessage
        {
            Type = AudioEvent.ReopenSDL3DeviceForSmoke,
            Completion = completion
        });
        return completion.Task;
    }


    internal Task<float> InspectSDLVoiceGainForSmoke(SoundInstance instance)
    {
        var completion = new TaskCompletionSource<float>(TaskCreationOptions.RunContinuationsAsynchronously);
        QueueMessage(new AudioEventMessage { Type = AudioEvent.InspectSDLVoiceGainForSmoke,
            Instance = instance, GainCompletion = completion });
        return completion.Task;
    }

    // public API
    public AudioManager(IUIThread uithread)
    {
        UIThread = uithread;
        Music = new(this);
        audioThread = new Thread(AudioThread) { Name = "Audio Thread", IsBackground = true };
        audioThread.Start();
    }

    public float MasterVolume
    {
        get { return _masterVolume; }
        set
        {
            _masterVolume = value;
            QueueMessage(new AudioEventMessage()
            {
                Type = AudioEvent.SetMasterGain, Data = new Vector3(
                    ALUtils.ClampVolume(ALUtils.LinearToAlGain(_masterVolume)), 0, 0)
            });
        }
    }

    private float[] volumes =
    [
        1.0f,
        1.0f,
        1.0f,
        1.0f
    ];

    private float[] gains =
    [
        1.0f,
        1.0f,
        1.0f,
        1.0f
    ];

    public float GetVolume(SoundCategory category) =>
        volumes[(int)category];

    public void SetVolume(SoundCategory category, float volume)
    {
        volumes[(int)category] = volume;
        QueueMessage(new AudioEventMessage()
        {
            Type = AudioEvent.SetCategoryGain,
            Data = new Vector3(ALUtils.LinearToAlGain(volume), (int)category, 0)
        });
    }

    private static bool IsVectorValid(Vector3 v)
    {
        return !float.IsNaN(v.X) && !float.IsNaN(v.Y) && !float.IsNaN(v.Z);
    }

    public SoundInstance CreateInstance(SoundData data, SoundCategory category)
    {
        return new SoundInstance(this, data, category);
    }

    public void PlayStream(Stream stream)
    {
        var soundData = new SoundData();
        soundData.LoadStream(stream);
        var instance = CreateInstance(soundData, SoundCategory.Sfx);
        if (instance != null)
        {
            instance.OnStop = () => soundData.Dispose();
            instance.Play();
        }
    }

    public void StopAllSfx()
    {
        QueueMessage(new AudioEventMessage() { Type = AudioEvent.StopAll });
    }

    public void SetListenerPosition(Vector3 pos)
    {
        if (IsVectorValid(pos))
        {
            QueueMessage(new AudioEventMessage()
            {
                Type = AudioEvent.SetListenerPosition,
                Data = pos
            });
        }
    }

    public void SetListenerVelocity(Vector3 pos)
    {
        if (IsVectorValid(pos))
        {
            QueueMessage(new AudioEventMessage()
            {
                Type = AudioEvent.SetListenerVelocity,
                Data = pos
            });
        }
    }

    public void SetListenerOrientation(Vector3 forward, Vector3 up)
    {
        if (!IsVectorValid(forward) || forward.Length() <= float.Epsilon ||
            !IsVectorValid(up) || up.Length() <= float.Epsilon)
            return;
        QueueMessage(new AudioEventMessage()
        {
            Type = AudioEvent.SetListenerOrientation,
            Data = forward,
            Data2 = up
        });
    }

    public void Dispose()
    {
        QueueMessage(new AudioEventMessage() { Type = AudioEvent.Quit });
        audioThread.Join(5000);
    }

    // shared state
    internal void QueueMessage(AudioEventMessage msg) => messages.Enqueue(msg);
    private ConcurrentQueue<AudioEventMessage> messages = new();

    // AudioThread only
    private List<SoundInstance> playingSounds = new();
    private List<SoundInstance> allocatedSounds = new();
    private Vector3 listenerPosition;
    private Vector3 listenerVelocity;
    private Vector3 listenerForward = new(0, 0, -1);
    private Vector3 listenerUp = Vector3.UnitY;
    private Queue<uint> freeSources = new Queue<uint>();

    private delegate* unmanaged<uint, int, IntPtr, IntPtr, IntPtr, void>
        alBufferDataStatic; // pointers are context specific


    private void SetAttenuation(uint src, float attenuation, SoundCategory category)
    {
        Al.alSourcef(src, Al.AL_GAIN,
            ALUtils.ClampVolume(ALUtils.DbToAlGain(attenuation) * gains[(int)category]));
    }

    private (float Left, float Right) GetSDLGains(SoundInstance instance)
    {
        var properties = instance.SetProperties;
        var gain = ALUtils.ClampVolume(ALUtils.DbToAlGain(properties.Attenuation) *
                                       gains[(int)instance.Category]);
        if (!properties.Is3D)
            return (gain, gain);

        var sourceToListener = listenerPosition - properties.Position;
        var distance = sourceToListener.Length();
        var referenceDistance = Math.Max(0.001f, properties.ReferenceDistance);
        var maxDistance = Math.Max(0.001f, properties.MaxDistance);
        if (distance >= maxDistance)
            return (0, 0);
        var clampedDistance = Math.Max(referenceDistance, distance);
        gain *= referenceDistance / (referenceDistance + clampedDistance - referenceDistance);

        if (properties.ConeOuterAngle < 360 && properties.Direction.LengthSquared() > 1e-8f && distance > 1e-5f)
        {
            var direction = Vector3.Normalize(properties.Direction);
            var towardListener = sourceToListener / distance;
            var angle = MathF.Acos(Math.Clamp(Vector3.Dot(direction, towardListener), -1, 1)) *
                        (360f / MathF.PI);
            var inner = Math.Clamp(properties.ConeInnerAngle, 0, 360);
            var outer = Math.Clamp(properties.ConeOuterAngle, inner, 360);
            var coneGain = angle <= inner
                ? 1f
                : angle >= outer || outer <= inner
                    ? properties.ConeOuterGain
                    : 1f + (properties.ConeOuterGain - 1f) * ((angle - inner) / (outer - inner));
            gain *= Math.Clamp(coneGain, 0, 1);
        }

        var (leftPan, rightPan) = CalculateSpatialPanGains(sourceToListener, listenerForward, listenerUp);
        return (Math.Clamp(gain * leftPan, 0, 1), Math.Clamp(gain * rightPan, 0, 1));
    }

    internal static (float Left, float Right) CalculateSpatialPanGains(Vector3 sourceToListener,
        Vector3 listenerForward, Vector3 listenerUp)
    {
        var distance = sourceToListener.Length();
        if (distance <= 1e-5f)
            return (MathF.Sqrt(0.5f), MathF.Sqrt(0.5f));

        var forward = listenerForward.LengthSquared() > 1e-8f
            ? Vector3.Normalize(listenerForward) : new Vector3(0, 0, -1);
        var up = listenerUp.LengthSquared() > 1e-8f ? Vector3.Normalize(listenerUp) : Vector3.UnitY;
        var right = Vector3.Cross(forward, up);
        if (right.LengthSquared() <= 1e-8f)
            return (MathF.Sqrt(0.5f), MathF.Sqrt(0.5f));
        right = Vector3.Normalize(right);
        var direction = -sourceToListener / distance;
        var lateral = Vector3.Dot(direction, right);
        var frontal = Vector3.Dot(direction, forward);
        var horizontal = Math.Clamp(MathF.Sqrt(lateral * lateral + frontal * frontal), 0, 1);
        var azimuth = MathF.Atan2(lateral, frontal);
        if (MathF.Abs(azimuth) < MathF.PI * 0.5f)
            azimuth = MathF.CopySign(Math.Min(MathF.Abs(azimuth) * 1.5f, MathF.PI * 0.5f), azimuth);

        // First-order stereo decoding, matching OpenAL Soft basic pairwise output.
        // HRTF is a separate filter path and remains on OpenAL in automatic mode.
        var side = 0.5f * MathF.Sin(azimuth) * horizontal;
        var common = 0.5f + 0.095662f * MathF.Cos(azimuth) * horizontal;
        return (Math.Max(0, common - side), Math.Max(0, common + side));
    }

    private float GetSDLPitch(SoundInstance instance) => CalculateSpatialPitch(
        instance.SetProperties.Pitch, instance.SetProperties.Is3D,
        listenerPosition - instance.SetProperties.Position, listenerVelocity, instance.SetProperties.Velocity);

    internal static float CalculateSpatialPitch(float pitch, bool is3D, Vector3 sourceToListener,
        Vector3 listenerVelocity, Vector3 sourceVelocity)
    {
        pitch = Math.Max(0.001f, pitch);
        const float dopplerFactor = 0.1f;
        const float speedOfSound = 343.3f;
        if (!is3D)
            return pitch;

        if (sourceToListener.LengthSquared() <= 1e-8f)
            return pitch;
        sourceToListener = Vector3.Normalize(sourceToListener);
        var maxRadialVelocity = speedOfSound / dopplerFactor;
        var listenerRadialVelocity = Math.Clamp(Vector3.Dot(listenerVelocity, sourceToListener),
            -maxRadialVelocity, maxRadialVelocity);
        var sourceRadialVelocity = Math.Clamp(Vector3.Dot(sourceVelocity, sourceToListener),
            -maxRadialVelocity, maxRadialVelocity);
        var doppler = (speedOfSound - dopplerFactor * listenerRadialVelocity) /
                      Math.Max(0.001f, speedOfSound - dopplerFactor * sourceRadialVelocity);
        return Math.Clamp(pitch * doppler, 0.001f, 16f);
    }

    private void UpdateSDLSpatialVoice(SoundInstance instance)
    {
        if (sdlAudio?.HasSpatialVoice(instance) != true)
            return;
        var (left, right) = GetSDLGains(instance);
        sdlAudio.SetGain(instance, left, right);
        sdlAudio.SetPitch(instance, GetSDLPitch(instance));
    }

    private void UpdateAllSDLSpatialVoices()
    {
        foreach (var instance in playingSounds)
            UpdateSDLSpatialVoice(instance);
    }

    private void InitSourceProperties(uint src, ref SoundInstance.SourceProperties prop, SoundCategory category)
    {
        Al.alSourcei(src, Al.AL_SOURCE_RELATIVE, prop.Is3D ? 0 : 1);
        SetAttenuation(src, prop.Attenuation, category);
        Al.alSourcef(src, Al.AL_PITCH, Math.Max(0.001f, prop.Pitch)); // Clamp pitch > 0
        if (prop.Is3D)
        {
            Al.alSource3f(src, Al.AL_POSITION, prop.Position.X, prop.Position.Y, prop.Position.Z);
            Al.alSource3f(src, Al.AL_VELOCITY, prop.Velocity.X, prop.Velocity.Y, prop.Velocity.Z);
            Al.alSource3f(src, Al.AL_DIRECTION, prop.Direction.X, prop.Direction.Y, prop.Direction.Z);
            Al.alSourcef(src, Al.AL_REFERENCE_DISTANCE, Math.Max(0.001f, prop.ReferenceDistance));
            Al.alSourcef(src, Al.AL_MAX_DISTANCE, Math.Max(0.001f, prop.MaxDistance));
            Al.alSourcef(src, Al.AL_CONE_INNER_ANGLE, Math.Clamp(prop.ConeInnerAngle, 0, 360));
            Al.alSourcef(src, Al.AL_CONE_OUTER_ANGLE, Math.Clamp(prop.ConeOuterAngle, 0, 360));
            Al.alSourcef(src, Al.AL_CONE_OUTER_GAIN, Math.Clamp(prop.ConeOuterGain, 0, 1));
        }
        else
        {
            // 2D sound
            Al.alSource3f(src, Al.AL_POSITION, 0, 0, 0);
            Al.alSource3f(src, Al.AL_VELOCITY, 0, 0, 0);
            Al.alSource3f(src, Al.AL_DIRECTION, 0, 0, 0);
            Al.alSourcef(src, Al.AL_REFERENCE_DISTANCE, 0);
            Al.alSourcef(src, Al.AL_MAX_DISTANCE, 1_000_000_000);
            Al.alSourcef(src, Al.AL_CONE_INNER_ANGLE, 0);
            Al.alSourcef(src, Al.AL_CONE_OUTER_ANGLE, 360);
            Al.alSourcef(src, Al.AL_CONE_OUTER_GAIN, 1);
        }
    }

    private bool InRange(SoundInstance instance)
    {
        return !instance.SetProperties.Is3D ||
               Vector3.Distance(instance.SetProperties.Position, listenerPosition) <
               instance.SetProperties.MaxDistance;
    }

    private void AlSetListenerOrientation(Vector3 forward, Vector3 up)
    {
        Vector3* ori = stackalloc Vector3[2];
        ori[0] = forward;
        ori[1] = up;
        Al.alListenerfv(Al.AL_ORIENTATION, (IntPtr)ori);
    }

    private uint BufferData(SoundData.SoundDataRef reference)
    {
        var id = Al.GenBuffer();
        var data = reference.Target;
        if (alBufferDataStatic == null)
        {
            Al.BufferData(id, data.Format, data.Data!.Handle, data.DataLength, data.Frequency);
        }
        else
        {
            alBufferDataStatic(id, data.Format, data.Data!.Handle, data.DataLength, data.Frequency);
        }

        return id;
    }

    private static void UnBufferData(uint buffer)
    {
        Al.alDeleteBuffers(1, ref buffer);
    }

    private void StartSource(SoundInstance instance, float offset, bool looping)
    {
        if (instance.Source != -1)
        {
            uint sid = (uint)instance.Source;
            Al.alSourceStopv(1, ref sid);
            Al.alSourcef(sid, Al.AL_SEC_OFFSET, offset);
            Al.alSourcei(sid, Al.AL_LOOPING, looping ? 1 : 0);
            Al.alSourcePlay(sid);
        }
        else
        {
            if (freeSources.Count == 0)
            {
                // Remove a sound with lesser priority
                var prio = instance.Priority;
                int idx = -1;
                for (int i = 0; i < allocatedSounds.Count; i++)
                {
                    Al.alGetSourcei((uint)allocatedSounds[i].Source, Al.AL_SOURCE_STATE, out var state);
                    if (state == Al.AL_STOPPED)
                    {
                        // stopped source we haven't picked up in an update yet
                        idx = i;
                        break;
                    }

                    if (allocatedSounds[i].Priority < prio)
                    {
                        idx = i;
                        prio = allocatedSounds[i].Priority;
                    }
                }

                if (idx != -1)
                {
                    StopSource(allocatedSounds[idx]);
                    //StopSource queues up a free source
                    //So count will == 1 after this
                }
                else
                {
                    return;
                }
            }

            uint sid = freeSources.Dequeue();
            instance.Source = (int)sid;
            InitSourceProperties(sid, ref instance.SetProperties, instance.Category);
            instance.Buffer = BufferData(instance.CurrentReference!);
            Al.alSourcei(sid, Al.AL_BUFFER, (int)instance.Buffer);
            Al.alSourcef(sid, Al.AL_SEC_OFFSET, offset);
            Al.alSourcei(sid, Al.AL_LOOPING, looping ? 1 : 0);
            Al.alSourcePlay(sid);
            allocatedSounds.Add(instance);
        }
    }

    private void StopSource(SoundInstance instance)
    {
        sdlAudio?.Stop(instance);
        instance.PlayingOnSDL3 = false;
        instance.SDL3RemainingDuration = 0;
        if (instance.Source != -1)
        {
            uint sid = (uint)instance.Source;
            Al.alSourceStopv(1, ref sid);
            Al.alSourcei(sid, Al.AL_BUFFER, 0);
            UnBufferData(instance.Buffer);
            instance.Source = -1;
            freeSources.Enqueue(sid);
            allocatedSounds.Remove(instance);
        }
    }

    private void InstanceStopped(SoundInstance snd)
    {
        snd.CurrentReference?.Dispose();
        snd.CurrentReference = null;
        snd.Active = false;
        UIThread.QueueUIThread(() => snd.Playing = false);
        var cb = snd.OnStop;
        if (cb != null)
        {
            UIThread.QueueUIThread(cb);
        }
    }

    private static int defaultDeviceChanges = 0;

    [UnmanagedCallersOnly]
    private static void AlcEventCallback(int eventType, int deviceType, IntPtr device, IntPtr length, IntPtr message,
        IntPtr userParam)
    {
        if (eventType == Alc.ALC_EVENT_TYPE_DEFAULT_DEVICE_CHANGED_SOFT)
        {
            Interlocked.Increment(ref defaultDeviceChanges);
        }
    }

    private const int SLEEP_TIME_COUNT = 64;
    private CircularBuffer<TimeSpan> sleepTimes = new CircularBuffer<TimeSpan>(SLEEP_TIME_COUNT);

    private TimeSpan sleepPrecision = TimeSpan.FromMilliseconds(1);

    private void UpdateSleepPrecision(TimeSpan sleepTime)
    {
        if (sleepTime > TimeSpan.FromMilliseconds(5))
            sleepTime = TimeSpan.FromMilliseconds(5);
        sleepTimes.Enqueue(sleepTime);
        var precision = TimeSpan.MinValue;
        for (int i = 0; i < sleepTimes.Count; i++)
        {
            if (sleepTimes[i] > precision)
                precision = sleepTimes[i];
        }

        sleepPrecision = precision;
    }

    private TimeSpan accumulatedTime;
    private TimeSpan lastTime;
    private Stopwatch audioClock = new();
    private TimeSpan timeStep = TimeSpan.FromTicks(166667);

    private TimeSpan Accumulate()
    {
        var current = audioClock.Elapsed;
        var diff = (current - lastTime);
        accumulatedTime += diff;
        lastTime = current;
        return diff;
    }

    private static IntPtr alsoftDll = IntPtr.Zero;

    private static readonly string libraryName =
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? "soft_oal.dll"
            : RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                ? "/opt/homebrew/opt/openal-soft/lib/libopenal.dylib"
                : "libopenal.so.1";

    internal static bool LoadALSoft()
    {
        if (!NativeLibrary.TryLoad(libraryName, out alsoftDll))
            return false;
        Alc.LoadFunctions(alsoftDll);
        Al.Native.LoadFunctions(alsoftDll);
        // Set logging
        delegate* unmanaged<void*, void*, void> alsoft_set_log_callback =
            (delegate* unmanaged<void*, void*, void>)Alc.GetProcAddress(IntPtr.Zero, "alsoft_set_log_callback");
        if (alsoft_set_log_callback != null)
        {
            delegate* unmanaged<IntPtr, byte, IntPtr, int, void> log = &LogCallback;
            alsoft_set_log_callback(log, null);
        }

        return true;
    }

    static bool CreateContext(IntPtr devName, out IntPtr dev, out IntPtr ctx)
    {
        ctx = IntPtr.Zero;
        dev = Alc.alcOpenDevice(devName);
        if (dev == IntPtr.Zero)
        {
            FLLog.Warning("Audio", "alcOpenDevice failed.");
            return false;
        }

        ctx = Alc.alcCreateContext(dev, IntPtr.Zero);
        if (ctx == IntPtr.Zero)
        {
            FLLog.Warning("Audio", "alcCreateContext failed.");
            Alc.alcCloseDevice(dev);
            dev = IntPtr.Zero;
            return false;
        }

        return true;
    }

    [UnmanagedCallersOnly]
    static void LogCallback(IntPtr userptr, byte level, IntPtr message, int length)
    {
        var msg = Marshal.PtrToStringUTF8(message, length);
        FLLog.Info("AL", msg);
    }

    static int ByteStrLen(byte* ptr)
    {
        int i = 0;
        while (*ptr++ != 0)
        {
            i++;
        }
        return i;
    }


    private void AudioThread()
    {
        Platform.RegisterDllMap(typeof(AudioManager).Assembly);

        bool deviceEnabled = false;
        bool nonDefaultDevice = false;
        bool tryRecoverAudio = false;
        int defaultDeviceCounter = 0;
        var requestedBackend = "auto";

        IntPtr dev = IntPtr.Zero, ctx = IntPtr.Zero;

        var audioEnabled = Platform.GetHintBoolean("librelancer_audioenabled", true);
        if (!audioEnabled)
        {
            FLLog.Info("Audio", "Audio backend disabled");
        }
        else
        {
            requestedBackend = Platform.GetHintString("librelancer_audio_backend", "auto");
            if (!requestedBackend.Equals("auto", StringComparison.OrdinalIgnoreCase) &&
                !requestedBackend.Equals("openal", StringComparison.OrdinalIgnoreCase) &&
                !requestedBackend.Equals("sdl3", StringComparison.OrdinalIgnoreCase))
            {
                FLLog.Warning("Audio", $"Unknown audio backend '{requestedBackend}'; using auto");
                requestedBackend = "auto";
            }
            if (!requestedBackend.Equals("openal", StringComparison.OrdinalIgnoreCase))
            {
                var candidate = new SDL3AudioDevice();
                if (candidate.Open())
                {
                    sdlAudio = candidate;
                    sdlAudio.SetMasterGain(ALUtils.ClampVolume(ALUtils.LinearToAlGain(_masterVolume)));
                    FLLog.Info("Audio", "SDL3 handles SFX and music streams; OpenAL remains available as a fallback");
                }
                else
                {
                    candidate.Dispose();
                }
            }
        }

        if (audioEnabled && LoadALSoft())
        {
            FLLog.Info("Audio", "Opening default device");
            if (!CreateContext(IntPtr.Zero, out dev, out ctx))
            {
                if (!Alc.alcIsExtensionPresent(IntPtr.Zero, "ALC_ENUMERATE_ALL_EXT"))
                {
                    FLLog.Error("Audio", "Unable to open audio device and no enumeration available. Sound disabled.");
                }
                else
                {
                    FLLog.Info("Audio", "Default device failed, attempting to open first available device");
                    byte* lst = (byte*)Alc.alcGetString(IntPtr.Zero, Alc.ALC_ALL_DEVICES_SPECIFIER);
                    while (*lst != 0)
                    {
                        if (CreateContext((IntPtr)lst, out dev, out ctx))
                        {
                            deviceEnabled = true;
                            nonDefaultDevice = true;
                            break;
                        }
                        lst += ByteStrLen(lst) + 1;
                    }
                    if (!deviceEnabled)
                    {
                        FLLog.Error("Audio", "Unable to open audio device. Sound disabled.");
                    }
                }
            }
            else
            {
                deviceEnabled = true;
            }
        }
        else if (audioEnabled)
        {
            if (sdlAudio != null)
                FLLog.Warning("Audio", "OpenAL unavailable; supported SDL3 SFX and music streams remain available");
            else
                FLLog.Error("Audio", "Unable to load OpenAL library. Sound disabled.");
        }

        var hrtfActive = deviceEnabled && IsOpenAlHrtfActive(dev);
        if (sdlAudio != null && ShouldKeepOpenAlForHrtf(requestedBackend, hrtfActive))
        {
            sdlAudio.Dispose();
            sdlAudio = null;
            FLLog.Info("Audio", "OpenAL HRTF is active; auto mode keeps all playback on OpenAL to preserve headphone spatialization");
        }
        else if (sdlAudio != null && hrtfActive)
        {
            FLLog.Warning("Audio", "SDL3 was explicitly requested while OpenAL HRTF is active; SDL3 spatial audio does not reproduce HRTF filtering");
        }

        delegate* unmanaged<IntPtr, IntPtr, IntPtr, bool> alcReopenDeviceSOFT = null;

        if (deviceEnabled)
        {
            Alc.alcMakeContextCurrent(ctx);
            alBufferDataStatic =
                (delegate* unmanaged<uint, int, IntPtr, IntPtr, IntPtr, void>)Al.alGetProcAddress("alBufferDataStatic");
            Al.alDopplerFactor(0.1f);
            for (int i = 0; i < (MAX_SOURCES - 3); i++)
            {
                freeSources.Enqueue(Al.GenSource());
            }
            Al.alListenerf(Al.AL_GAIN, ALUtils.ClampVolume(ALUtils.LinearToAlGain(_masterVolume)));
        }

        if (sdlAudio != null)
        {
            if (deviceEnabled)
                Music.Init(sdlAudio, Al.GenSource(), Al.GenSource(), Al.GenSource());
            else
                Music.Init(sdlAudio);
        }
        else if (deviceEnabled)
        {
            Music.Init(null, Al.GenSource(), Al.GenSource(), Al.GenSource());
        }

        if (deviceEnabled && !nonDefaultDevice)
        {
            alcReopenDeviceSOFT = (delegate* unmanaged<IntPtr, IntPtr, IntPtr, bool>)Alc.GetProcAddress(dev, "alcReopenDeviceSOFT");
            try
            {
                Al.alDisable(Al.AL_STOP_SOURCES_ON_DISCONNECT_SOFT);
                var alcEventControlSOFT = (delegate* unmanaged<IntPtr, IntPtr, int, int>)Alc.GetProcAddress(dev, "alcEventControlSOFT");
                var alcEventCallbackSOFT = (delegate* unmanaged<IntPtr, IntPtr, void>)Alc.GetProcAddress(dev, "alcEventCallbackSOFT");
                tryRecoverAudio = alcReopenDeviceSOFT != null && alcEventCallbackSOFT != null && alcEventControlSOFT != null;
                if (tryRecoverAudio)
                {
                    int ev = Alc.ALC_EVENT_TYPE_DEFAULT_DEVICE_CHANGED_SOFT;
                    alcEventControlSOFT(1, (IntPtr)(&ev), 1);
                    alcEventCallbackSOFT((IntPtr)(delegate* unmanaged<int, int, IntPtr, IntPtr, IntPtr, IntPtr, void>)(&AlcEventCallback), IntPtr.Zero);
                }
            }
            // ReSharper disable once EmptyGeneralCatchClause
            catch
            {
            }
        }


        audioClock = Stopwatch.StartNew();
        FLLog.Debug("Audio", "Audio initialised");

        bool quitRequested = false;
        var last = audioClock.Elapsed.TotalSeconds;

        while (!quitRequested)
        {
            //approximate 60 updates
            Accumulate();
            while (accumulatedTime + sleepPrecision < timeStep)
            {
                Thread.Sleep(1);
                UpdateSleepPrecision(Accumulate());
            }
            while (accumulatedTime < timeStep)
            {
                Thread.SpinWait(1);
                Accumulate();
            }
            // don't run too many in a row without sleeping
            if (accumulatedTime > timeStep * 4)
            {
                accumulatedTime = timeStep * 3;
            }
            accumulatedTime -= timeStep;

            var startTime = audioClock.Elapsed.TotalSeconds;
            if (tryRecoverAudio) {
                int connected = 1;
                Alc.alcGetIntegerv(dev, Alc.ALC_CONNECTED, 1, &connected);
                var devCounter = defaultDeviceChanges;
                if(devCounter > defaultDeviceCounter)
                {
                    FLLog.Info("Audio", "Default device changed");
                }
                if (connected == 0 ||  devCounter > defaultDeviceCounter)
                {
                    defaultDeviceCounter = devCounter;
                    alcReopenDeviceSOFT(dev, IntPtr.Zero, IntPtr.Zero);
                }
            }
            bool updateGain = false;

            while (messages.TryDequeue(out var message))
            {
                switch (message.Type)
                {
                    case AudioEvent.Play:
                    {
                        // Take ownership of reference or dispose
                        if (message.Instance.CurrentReference == null)
                        {
                            message.Instance.CurrentReference = message.DataRef;
                        }
                        else
                        {
                            message.DataRef?.Dispose();
                        }

                        message.Instance.Looping = message.Data.Y > 0;
                        var spatial = message.Instance.SetProperties.Is3D;
                        var (leftGain, rightGain) = GetSDLGains(message.Instance);
                        var startedOnSdl = sdlAudio != null &&
                                           InRange(message.Instance) &&
                                           sdlAudio.TryStart(message.Instance, message.Data.X,
                                               leftGain, rightGain, spatial, message.Instance.Looping);
                        message.Instance.PlayingOnSDL3 = startedOnSdl;
                        message.Instance.SDL3RemainingDuration = startedOnSdl && !message.Instance.Looping
                            ? Math.Max(0, message.Instance.Duration - Math.Clamp(message.Data.X, 0, message.Instance.Duration)) /
                              GetSDLPitch(message.Instance) + 0.05
                            : message.Instance.Looping && startedOnSdl ? double.PositiveInfinity : 0;
                        if (!startedOnSdl && InRange(message.Instance) && deviceEnabled)
                        {
                            StartSource(message.Instance, message.Data.X, message.Instance.Looping);
                        }

                        message.Instance.StartTime = audioClock.Elapsed.TotalSeconds;
                        if (!message.Instance.Active)
                        {
                            message.Instance.Active = true;
                            playingSounds.Add(message.Instance);
                        }
                        break;
                    }
                    case AudioEvent.Stop:
                        if (message.Instance.Active)
                        {
                            playingSounds.Remove(message.Instance);
                            StopSource(message.Instance);
                            InstanceStopped(message.Instance);
                        }
                        break;
                    case AudioEvent.Set3D:
                    {
                        var wasSdlVoice = sdlAudio?.HasVoice(message.Instance) == true;
                        if (wasSdlVoice)
                        {
                            sdlAudio!.Stop(message.Instance);
                            message.Instance.PlayingOnSDL3 = false;
                        }
                        message.Instance.SetProperties.Is3D = true;
                        if (message.Instance.Source != -1)
                        {
                            InitSourceProperties((uint)message.Instance.Source, ref message.Instance.SetProperties, message.Instance.Category);
                        }
                        else if (wasSdlVoice && message.Instance.Active && InRange(message.Instance))
                        {
                            var elapsed = (float)(audioClock.Elapsed.TotalSeconds - message.Instance.StartTime);
                            var offset = Math.Max(0, elapsed * message.Instance.SetProperties.Pitch);
                            var (leftGain, rightGain) = GetSDLGains(message.Instance);
                            if (sdlAudio != null &&
                                sdlAudio.TryStart(message.Instance, offset, leftGain, rightGain, true,
                                    message.Instance.Looping))
                            {
                                message.Instance.PlayingOnSDL3 = true;
                                message.Instance.SDL3RemainingDuration = message.Instance.Looping
                                    ? double.PositiveInfinity
                                    : Math.Max(0, message.Instance.Duration - offset) / GetSDLPitch(message.Instance) + 0.05;
                            }
                            else if (deviceEnabled)
                            {
                                StartSource(message.Instance, offset, false);
                            }
                        }
                        break;
                    }
                    case AudioEvent.SetPosition:
                        if (message.Instance.Source != -1)
                        {
                            Al.alSource3f((uint)message.Instance.Source,
                                Al.AL_POSITION, message.Data.X, message.Data.Y, message.Data.Z);
                        }
                        message.Instance.SetProperties.Position = message.Data;
                        UpdateSDLSpatialVoice(message.Instance);
                        break;
                    case AudioEvent.SetVelocity:
                        if (message.Instance.Source != -1)
                        {
                            Al.alSource3f((uint)message.Instance.Source,
                                Al.AL_VELOCITY, message.Data.X, message.Data.Y, message.Data.Z);
                        }
                        message.Instance.SetProperties.Velocity = message.Data;
                        UpdateSDLSpatialVoice(message.Instance);
                        break;
                    case AudioEvent.SetDirection:
                        if (message.Instance.Source != -1 && deviceEnabled)
                        {
                            Al.alSource3f((uint)message.Instance.Source,
                                Al.AL_DIRECTION, message.Data.X, message.Data.Y, message.Data.Z);
                        }
                        message.Instance.SetProperties.Direction = message.Data;
                        UpdateSDLSpatialVoice(message.Instance);
                        break;
                    case AudioEvent.SetPitch:
                        if (message.Instance.Source != -1)
                        {
                            Al.alSourcef((uint)message.Instance.Source,
                                Al.AL_PITCH, Math.Max(0.001f, message.Data.X));
                        }
                        message.Instance.SetProperties.Pitch = Math.Max(0.001f, message.Data.X);
                        sdlAudio?.SetPitch(message.Instance, GetSDLPitch(message.Instance));
                        break;
                    case AudioEvent.SetAttenuation:
                        if (message.Instance.Source != -1)
                        {
                            SetAttenuation((uint)message.Instance.Source, message.Data.X, message.Instance.Category);
                        }
                        message.Instance.SetProperties.Attenuation = message.Data.X;
                        UpdateSDLSpatialVoice(message.Instance);
                        if (!message.Instance.SetProperties.Is3D)
                        {
                            var (left, right) = GetSDLGains(message.Instance);
                            sdlAudio?.SetGain(message.Instance, left, right);
                        }
                        break;
                    case AudioEvent.SetCone:
                        if (message.Instance.Source != -1)
                        {
                            Al.alSourcef((uint)message.Instance.Source,
                                Al.AL_CONE_INNER_ANGLE, Math.Clamp(message.Data.X, 0, 360));
                            Al.alSourcef((uint)message.Instance.Source,
                                Al.AL_CONE_OUTER_ANGLE, Math.Clamp(message.Data.Y, 0, 360));
                            Al.alSourcef((uint)message.Instance.Source,
                                Al.AL_CONE_OUTER_GAIN, Math.Clamp(message.Data.Z, 0, 1));
                        }
                        message.Instance.SetProperties.ConeInnerAngle = Math.Clamp(message.Data.X, 0, 360);
                        message.Instance.SetProperties.ConeOuterAngle = Math.Clamp(message.Data.Y, 0, 360);
                        message.Instance.SetProperties.ConeOuterGain = Math.Clamp(message.Data.Z, 0, 1);
                        UpdateSDLSpatialVoice(message.Instance);
                        break;
                    case AudioEvent.SetDistance:
                        if (message.Instance.Source != -1)
                        {
                            Al.alSourcef((uint)message.Instance.Source,
                                Al.AL_REFERENCE_DISTANCE, Math.Max(0.001f, message.Data.X));
                            Al.alSourcef((uint)message.Instance.Source,
                                Al.AL_MAX_DISTANCE, Math.Max(0.001f, message.Data.Y));
                        }
                        message.Instance.SetProperties.ReferenceDistance = Math.Max(0.001f, message.Data.X);
                        message.Instance.SetProperties.MaxDistance = Math.Max(0.001f, message.Data.Y);
                        UpdateSDLSpatialVoice(message.Instance);
                        break;
                    case AudioEvent.SetListenerPosition:
                        if(deviceEnabled)
                            Al.alListener3f(Al.AL_POSITION, message.Data.X,  message.Data.Y,  message.Data.Z);
                        listenerPosition = message.Data;
                        UpdateAllSDLSpatialVoices();
                        break;
                    case AudioEvent.SetListenerVelocity:
                        if(deviceEnabled)
                            Al.alListener3f(Al.AL_VELOCITY, message.Data.X, message.Data.Y, message.Data.Z);
                        listenerVelocity = message.Data;
                        UpdateAllSDLSpatialVoices();
                        break;
                    case AudioEvent.SetListenerOrientation:
                        if(deviceEnabled)
                            AlSetListenerOrientation(message.Data, message.Data2);
                        listenerForward = message.Data;
                        listenerUp = message.Data2;
                        UpdateAllSDLSpatialVoices();
                        break;

                    case AudioEvent.StopAll:
                        for (int i = 0; i < playingSounds.Count; i++)
                        {
                            var snd = playingSounds[i];
                            StopSource(snd);
                            InstanceStopped(snd);
                        }
                        playingSounds.Clear();
                        break;
                    case AudioEvent.SetMasterGain:
                        if(deviceEnabled)
                            Al.alListenerf(Al.AL_GAIN, message.Data.X);
                        sdlAudio?.SetMasterGain(message.Data.X);
                        break;
                    case AudioEvent.SetCategoryGain:
                        gains[(int)message.Data.Y] = message.Data.X;
                        updateGain = true;
                        foreach (var snd in playingSounds)
                            if (snd.Category == (SoundCategory)(int)message.Data.Y)
                            {
                                var (left, right) = GetSDLGains(snd);
                                sdlAudio?.SetGain(snd, left, right);
                            }
                        break;
                    case AudioEvent.MusicPlay:
                        Music.PlayInternal(message.Stream, message.Data.X, message.Data.Y, message.Data.Z > 0);
                        break;
                    case AudioEvent.MusicStop:
                        Music.StopInternal(message.Data.X);
                        break;
                    case AudioEvent.ReopenSDL3DeviceForSmoke:
                        message.Completion?.TrySetResult(sdlAudio?.ReopenDefaultDeviceForSmoke() ?? false);
                        break;
                    case AudioEvent.InspectSDLVoiceGainForSmoke:
                        message.GainCompletion?.TrySetResult(sdlAudio?.InspectVoiceGainForSmoke(message.Instance) ?? float.NaN);
                        break;
                    case AudioEvent.Quit:
                        quitRequested = true;
                        break;
                    default:
                        throw new NotImplementedException(message.Type.ToString());
                }
            }

            var total = audioClock.Elapsed.TotalSeconds;
            var updateElapsed = total - last;
            last = total;
            Music.Update(updateElapsed);
            sdlAudio?.Update();

            for (int i = 0; i < playingSounds.Count; i++)
            {
                var snd = playingSounds[i];
                if (sdlAudio?.HasVoice(snd) == true)
                {
                    if (snd.Looping)
                        continue;
                    snd.SDL3RemainingDuration -= updateElapsed * GetSDLPitch(snd);
                    if (snd.SDL3RemainingDuration <= 0)
                    {
                        StopSource(snd);
                        InstanceStopped(snd);
                        playingSounds.RemoveAt(i);
                        i--;
                    }
                    continue;
                }
                if (snd.Source != -1) // We've allocated a source for this
                {
                    // check playing
                    Al.alGetSourcei((uint)snd.Source, Al.AL_SOURCE_STATE, out var state);
                    if (state == Al.AL_STOPPED)
                    {
                        StopSource(snd);
                        InstanceStopped(snd);
                        playingSounds.RemoveAt(i);
                        i--;
                    }
                    else if (!InRange(snd))
                    {
                        StopSource(snd); // cull
                    }
                    else if (updateGain)
                    {
                        SetAttenuation((uint)snd.Source, snd.SetProperties.Attenuation, snd.Category);
                    }
                }
                else
                {
                    var elapsed = audioClock.Elapsed.TotalSeconds - snd.StartTime;
                    if (!snd.Looping &&
                        elapsed >= snd.Duration)
                    {
                        snd.Active = false;
                        InstanceStopped(snd);
                        playingSounds.RemoveAt(i);
                        i--;
                    }
                    else if (InRange(snd) && deviceEnabled)
                    {
                        StartSource(snd, (float)(elapsed % snd.Duration), snd.Looping);
                    }
                }
            }

            var endTime = audioClock.Elapsed.TotalSeconds;
            UpdateTime = (float)((endTime - startTime) * 1000.0);
            FreeSources = freeSources.Count;
            PlayingInstances = playingSounds.Count;
        }
        FLLog.Debug("Audio", "Quit music");
        Music.StopInternal(0);
        sdlAudio?.Dispose();
        sdlAudio = null;
        //Delete context
        if (deviceEnabled)
        {
            Alc.alcMakeContextCurrent(IntPtr.Zero);
            Alc.alcDestroyContext(ctx);
            Alc.alcCloseDevice(dev);
        }

    }

    internal static bool ShouldKeepOpenAlForHrtf(string requestedBackend, bool hrtfActive) =>
        hrtfActive && requestedBackend.Equals("auto", StringComparison.OrdinalIgnoreCase);

    private static bool IsOpenAlHrtfActive(IntPtr device)
    {
        if (device == IntPtr.Zero || !Alc.alcIsExtensionPresent(device, "ALC_SOFT_HRTF"))
            return false;

        var active = 0;
        Alc.alcGetIntegerv(device, Alc.ALC_HRTF_SOFT, 1, &active);
        return active != 0;
    }
}
