using System;
using System.Numerics;
using System.Runtime.InteropServices;
using LibreLancer.Media;
using LibreLancer.Platforms;

namespace LibreLancer.Media;

internal static unsafe class AudioBackendSpatialParitySmoke
{
    private const int Frequency = 48000;
    private const int Frames = 12000;
    private const int AlcFrequency = 0x1007;
    private const int AlcFormatChannelsSoft = 0x1990;
    private const int AlcFormatTypeSoft = 0x1991;
    private const int AlcStereoSoft = 0x1501;
    private const int AlcFloatSoft = 0x1406;
    private const int AlcHrtfSoft = 0x1992;
    private const int AlcHrtfStatusSoft = 0x1993;
    private const int AlcOutputModeSoft = 0x19AC;
    private const int AlcStereoBasicSoft = 0x19AE;
    private const int AlFormatMono16 = 0x1101;
    private const int AlBuffer = 0x1009;
    private const int AlPosition = 0x1004;
    private const int AlLooping = 0x1007;
    private const int AlReferenceDistance = 0x1020;
    private const int AlRolloffFactor = 0x1021;
    private const int AlMaxDistance = 0x1023;
    private const int AlOrientation = 0x100F;

    private readonly record struct Energy(double Left, double Right, double Frequency);

    public static int Run()
    {
        try
        {
            if (!AudioManager.LoadALSoft())
                throw new InvalidOperationException("OpenAL Soft could not be loaded.");
            if (!Alc.alcIsExtensionPresent(IntPtr.Zero, "ALC_SOFT_loopback"))
                throw new NotSupportedException("OpenAL Soft does not expose ALC_SOFT_loopback.");

            using var loopback = new OpenALLoopback(useHrtf: false);
            using var hrtfLoopback = new OpenALLoopback(useHrtf: true);
            var positions = new (string Name, float X, float Y, float Z)[]
            {
                ("center", 0, 0, -10),
                ("10deg-right", 1.736482f, 0, -9.848078f),
                ("20deg-right", 3.420201f, 0, -9.396926f),
                ("30deg-right", 5, 0, -8.660254f),
                ("40deg-right", 6.427876f, 0, -7.660444f),
                ("45deg-right", 7.071068f, 0, -7.071068f),
                ("60deg-right", 8.660254f, 0, -5),
                ("75deg-right", 9.659258f, 0, -2.588190f),
                ("90deg-right", 10, 0, 0),
                ("30deg-left", -5, 0, -8.660254f),
                ("45deg-left", -7.071068f, 0, -7.071068f),
                ("rear-center", 0, 0, 10),
                ("rear-right", 5, 0, 8.660254f),
                ("rear-left", -5, 0, 8.660254f),
                ("above", 0, 10, 0),
                ("below", 0, -10, 0),
                ("elevated-right", 5, 7.071068f, -5),
                ("elevated-left", -5, 7.071068f, -5),
                ("lower-right", 5, -7.071068f, -5)
            };

            Console.WriteLine("SDL3/OpenAL Soft spatial stereo comparison: same 440 Hz mono PCM, " +
                              "48 kHz float stereo output; OpenAL uses SOFT_loopback.");
            foreach (var position in positions)
            {
                var sourcePosition = new System.Numerics.Vector3(position.X, position.Y, position.Z);
                var gains = AudioManager.CalculateSpatialPanGains(-sourcePosition,
                    new System.Numerics.Vector3(0, 0, -1), System.Numerics.Vector3.UnitY);
                var sdl = SDL3AudioSmoke.RunSpatialPanningProbe(gains.Left, gains.Right);
                var openAl = loopback.Render(sourcePosition);
                var sdlDb = RatioDb(sdl.LeftEnergy, sdl.RightEnergy);
                var openAlDb = RatioDb(openAl.Left, openAl.Right);
                var hrtf = hrtfLoopback.Render(sourcePosition);
                var hrtfDb = RatioDb(hrtf.Left, hrtf.Right);
                Console.WriteLine($"{position.Name}: SDL3 L/R={sdlDb:F2} dB " +
                                  $"({sdl.LeftEnergy},{sdl.RightEnergy}; {sdl.Frames} frames), " +
                                  $"OpenAL basic L/R={openAlDb:F2} dB ({openAl.Left:F5},{openAl.Right:F5}), " +
                                  $"delta={sdlDb - openAlDb:F2} dB; " +
                                  $"HRTF L/R={hrtfDb:F2} dB ({hrtf.Left:F5},{hrtf.Right:F5}), " +
                                  $"delta={sdlDb - hrtfDb:F2} dB.");
            }
            foreach (var (name, rotation) in new[]
                     {
                         ("yaw90", Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2)),
                         ("pitch60", Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 3)),
                         ("roll90", Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2)),
                         ("combined", Quaternion.CreateFromYawPitchRoll(0.7f, -0.4f, 0.9f))
                     })
            {
                var position = Vector3.Transform(new Vector3(5, 0, -8.660254f), rotation);
                var forward = Vector3.Transform(-Vector3.UnitZ, rotation);
                var up = Vector3.Transform(Vector3.UnitY, rotation);
                var gains = AudioManager.CalculateSpatialPanGains(-position, forward, up);
                var sdl = SDL3AudioSmoke.RunSpatialPanningProbe(gains.Left, gains.Right);
                var openAl = loopback.Render(position, rotation);
                var delta = RatioDb(sdl.LeftEnergy, sdl.RightEnergy) - RatioDb(openAl.Left, openAl.Right);
                Console.WriteLine($"listener-{name}: SDL3/OpenAL basic channel-balance delta={delta:F4} dB.");
                if (!double.IsFinite(delta) || Math.Abs(delta) > 0.05)
                    throw new InvalidOperationException($"Rotated listener parity failed: {name}, delta={delta} dB.");
            }
            foreach (var (listenerSpeed, sourceSpeed) in new[] { (0f, 100f), (0f, -100f), (-100f, 0f), (100f, 0f), (100f, 100f), (0f, 0f) })
            {
                var listenerVelocity = Vector3.UnitZ * listenerSpeed;
                var sourceVelocity = Vector3.UnitZ * sourceSpeed;
                var expected = 440 * AudioManager.CalculateSpatialPitch(1, true, Vector3.UnitZ * 10,
                    listenerVelocity, sourceVelocity);
                var sdlPitch = SDL3AudioSmoke.RunSpatialPanningProbe(0.5f, 0.5f, expected / 440);
                Console.WriteLine($"SDL3 Doppler postmix: expected={expected:F3} Hz, measured={sdlPitch.Frequency:F3} Hz.");
                if (!double.IsFinite(sdlPitch.Frequency) || Math.Abs(sdlPitch.Frequency - expected) > 0.5)
                    throw new InvalidOperationException("SDL3 postmix Doppler frequency mismatch.");
                var rendered = loopback.Render(new Vector3(0, 0, -10), null, listenerVelocity, sourceVelocity);
                Console.WriteLine($"Doppler listener={listenerSpeed}, source={sourceSpeed}: predicted={expected:F3} Hz, rendered OpenAL={rendered.Frequency:F3} Hz.");
                if (!double.IsFinite(rendered.Frequency) || Math.Abs(rendered.Frequency - expected) > 0.5)
                    throw new InvalidOperationException("Rendered OpenAL Doppler frequency differs from SDL3 pitch calculation.");
            }
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Spatial backend comparison failed: {exception}");
            return 1;
        }
    }

    private static double RatioDb(double left, double right)
    {
        if (left <= 0 && right <= 0)
            return 0;
        if (left <= 0)
            return double.NegativeInfinity;
        if (right <= 0)
            return double.PositiveInfinity;
        return 10 * Math.Log10(left / right);
    }

    private sealed class OpenALLoopback : IDisposable
    {
        private readonly IntPtr device;
        private readonly IntPtr context;
        private uint buffer;
        private uint source;
        private readonly delegate* unmanaged<IntPtr, IntPtr, int, int, byte> renderFormatSupported;
        private readonly delegate* unmanaged<IntPtr, IntPtr, int, void> renderSamples;

        public OpenALLoopback(bool useHrtf)
        {
            var openDevice = (delegate* unmanaged<IntPtr, IntPtr>)Alc.GetProcAddress(IntPtr.Zero,
                "alcLoopbackOpenDeviceSOFT");
            renderFormatSupported = (delegate* unmanaged<IntPtr, IntPtr, int, int, byte>)Alc.GetProcAddress(
                IntPtr.Zero, "alcIsRenderFormatSupportedSOFT");
            renderSamples = (delegate* unmanaged<IntPtr, IntPtr, int, void>)Alc.GetProcAddress(IntPtr.Zero,
                "alcRenderSamplesSOFT");
            if (openDevice == null || renderFormatSupported == null || renderSamples == null)
                throw new NotSupportedException("OpenAL Soft loopback entry points are unavailable.");

            device = openDevice(IntPtr.Zero);
            if (device == IntPtr.Zero)
                throw new InvalidOperationException("Opening the OpenAL Soft loopback device failed.");
            if (renderFormatSupported(device, Frequency, AlcStereoSoft, AlcFloatSoft) == 0)
                throw new NotSupportedException("OpenAL Soft loopback does not support 48 kHz float stereo.");

            var hrtfExtensionAvailable = Alc.alcIsExtensionPresent(device, "ALC_SOFT_HRTF");
            var useOutputMode = Alc.alcIsExtensionPresent(device, "ALC_SOFT_output_mode");
            var attributes = stackalloc int[11];
            var attributeCount = 0;
            attributes[attributeCount++] = AlcFormatChannelsSoft;
            attributes[attributeCount++] = AlcStereoSoft;
            attributes[attributeCount++] = AlcFormatTypeSoft;
            attributes[attributeCount++] = AlcFloatSoft;
            attributes[attributeCount++] = AlcFrequency;
            attributes[attributeCount++] = Frequency;
            if (useHrtf)
            {
                if (!hrtfExtensionAvailable)
                    throw new NotSupportedException("OpenAL Soft does not expose ALC_SOFT_HRTF.");
                attributes[attributeCount++] = AlcHrtfSoft;
                attributes[attributeCount++] = 1;
            }
            else if (useOutputMode)
            {
                attributes[attributeCount++] = AlcOutputModeSoft;
                attributes[attributeCount++] = AlcStereoBasicSoft;
            }
            attributes[attributeCount] = 0;
            context = Alc.alcCreateContext(device, (IntPtr)attributes);
            if (context == IntPtr.Zero)
                throw new InvalidOperationException("Creating the OpenAL Soft loopback context failed.");
            Alc.alcMakeContextCurrent(context);
            Console.WriteLine($"OpenAL loopback implementation: {Al.GetString(0xB002)}; renderer: {Al.GetString(0xB003)}.");
            var outputMode = 0;
            if (useHrtf)
            {
                var hrtfStatus = 0;
                Alc.alcGetIntegerv(device, AlcHrtfStatusSoft, 1, &hrtfStatus);
                if (hrtfStatus != 1)
                    throw new InvalidOperationException($"OpenAL Soft HRTF request was not honored; status=0x{hrtfStatus:X}.");
                Console.WriteLine("OpenAL loopback output mode: HRTF enabled.");
            }
            else if (useOutputMode)
            {
                Alc.alcGetIntegerv(device, AlcOutputModeSoft, 1, &outputMode);
                if (outputMode != AlcStereoBasicSoft)
                    throw new InvalidOperationException($"OpenAL Soft selected output mode 0x{outputMode:X}, expected basic stereo.");
                Console.WriteLine("OpenAL loopback output mode: basic stereo.");
            }
            else
                Console.WriteLine("OpenAL loopback output mode could not be selected; ALC_SOFT_output_mode is unavailable.");

            var samples = new short[Frames];
            for (var i = 0; i < samples.Length; i++)
                samples[i] = (short)(Math.Sin(2 * Math.PI * 440 * i / Frequency) * short.MaxValue * 0.1);
            uint generatedBuffer = 0;
            fixed (short* pcm = samples)
            {
                Al.Native.alGenBuffers(1, &generatedBuffer);
                Al.Native.alBufferData(generatedBuffer, AlFormatMono16, (IntPtr)pcm, samples.Length * sizeof(short), Frequency);
            }
            buffer = generatedBuffer;
            uint generatedSource = 0;
            Al.Native.alGenSources(1, &generatedSource);
            source = generatedSource;
            Al.Native.alSourcei(source, AlBuffer, (int)buffer);
            Al.Native.alSourcei(source, AlLooping, 0);
            Al.Native.alSourcef(source, AlReferenceDistance, 1);
            Al.Native.alSourcef(source, AlRolloffFactor, 1);
            Al.Native.alSourcef(source, AlMaxDistance, 1000);
            var orientation = stackalloc float[6] { 0, 0, -1, 0, 1, 0 };
            Al.Native.alListenerfv(AlOrientation, orientation);
            var error = Al.Native.alGetError();
            if (error != Al.AL_NO_ERROR)
                throw new InvalidOperationException($"Preparing the OpenAL loopback probe failed: 0x{error:X4}.");
        }

        public Energy Render(System.Numerics.Vector3 position, Quaternion? rotation = null, Vector3 listenerVelocity = default, Vector3 sourceVelocity = default)
        {
            Alc.alcMakeContextCurrent(context);
            var forward = Vector3.Transform(-Vector3.UnitZ, rotation ?? Quaternion.Identity);
            var up = Vector3.Transform(Vector3.UnitY, rotation ?? Quaternion.Identity);
            var orientation = stackalloc float[6] { forward.X, forward.Y, forward.Z, up.X, up.Y, up.Z };
            Al.Native.alListenerfv(AlOrientation, orientation);
            fixed (uint* sourcePointer = &source)
                Al.Native.alSourceStopv(1, sourcePointer);
            Al.Native.alSource3f(source, AlPosition, position.X, position.Y, position.Z);
            Al.alDopplerFactor(0.1f);
            Al.alListener3f(0x1006, listenerVelocity.X, listenerVelocity.Y, listenerVelocity.Z);
            Al.Native.alSource3f(source, 0x1006, sourceVelocity.X, sourceVelocity.Y, sourceVelocity.Z);
            Al.Native.alSourcePlay(source);
            var samples = new float[Frames * 2];
            fixed (float* output = samples)
                renderSamples(device, (IntPtr)output, Frames);
            var left = 0.0;
            var right = 0.0;
            for (var i = 0; i < Frames; i++)
            {
                left += samples[i * 2] * samples[i * 2];
                right += samples[i * 2 + 1] * samples[i * 2 + 1];
            }
            double firstCrossing = 0, lastCrossing = 0;
            var crossings = 0;
            for (var i = 1025; i < Frames; i++)
            {
                var before = samples[(i - 1) * 2];
                var after = samples[i * 2];
                if (before <= 0 && after > 0)
                {
                    var crossing = i - 1 + (double)(-before) / (after - before);
                    if (crossings == 0) firstCrossing = crossing;
                    lastCrossing = crossing;
                    crossings++;
                }
            }
            var frequency = crossings > 1 ? Frequency * (crossings - 1) / (lastCrossing - firstCrossing) : double.NaN;
            return new Energy(left, right, frequency);
        }

        public void Dispose()
        {
            Alc.alcMakeContextCurrent(IntPtr.Zero);
            if (context != IntPtr.Zero)
                Alc.alcDestroyContext(context);
            if (device != IntPtr.Zero)
                Alc.alcCloseDevice(device);
        }
    }
}
