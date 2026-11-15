# SDL3 data and audio feasibility audit (2026-11-01)

## Current implementation status

The initial recommendations below have since been implemented in the Client patch
series. Synchronous client, editor and asset-package file streams use
`SDLIOStream` when SDL3 is available, with managed stream fallbacks for tools and
headless processes. Loose-VFS, game-configuration and keymap file-existence
checks now use `SDL_GetPathInfo` under SDL3 with .NET fallback. Shallow
loose-VFS directory listings use `SDL_EnumerateDirectory` and classify entries
with `SDL_GetPathInfo`; older SDL3 libraries and environments without SDL3 fall
back to .NET. The recursively cached case-insensitive provider keeps .NET
enumeration because it deliberately avoids following reparse points. Remaining
direct `File.*` operations are primarily asynchronous I/O, exclusive
`CreateNew`, atomic rename and durable flush. Those should move only if an SDL3
API can preserve the required contract.

The Linux Release client smoke passed the SDL3 and forced .NET paths against
the same synthetic mixed/empty directory fixture, including file/directory
classification and case-insensitive VFS paths. A native case-insensitive
filesystem and recursive-cache reparse-point behavior remain unverified; see
the [runtime log](sdl3-directory-enumeration-smoke-20261101.md).

`AudioManager` now routes supported one-shot and looping SFX, spatial SFX and
streamed music through SDL3 by default, with OpenAL retained for explicit
selection and fallback. The remaining work is acceptance, not the initial backend
implementation: compare both backends with identical fixtures, listen to real
in-game playlists and spatial audio, and verify loop continuity, prioritization,
real device changes/loss and recovery. The physical output comparison remains
unverified because the last host output was muted. See the open items in
[`data-client-todo.md`](../../data-client-todo.md#sdl3-für-datenzugriffe-und-audio).

## Data access

`LibreLancer.Data.IO.FileSystem` resolves assets through `IFileProvider.Open`,
which returns managed `Stream` instances. Providers currently include loose
directories and archive/container-backed sources; the newer NAP provider also
needs priority and overlay behavior. `GameDataManager.GetAudioStream` already
uses this same VFS boundary for audio assets.

Patch 2829 adds focused SDL IO bindings and a read-only `SDLIOStream`. The
indexed and quick-init loose-directory VFS providers use it for file streams,
with `File.OpenRead` fallback when SDL3 is unavailable. `SysFolderQuickInit`
also backs the Freelancer DATA overlay provider, so loose overlay assets use the
same path. Its shallow file/directory enumeration and case-insensitive path
resolution now use `SDL_EnumerateDirectory`; `SDL_GetPathInfo` distinguishes
files from directories. The recursively cached `SysFolder` tree still uses
.NET enumeration to retain its reparse-point handling. ZIP and LRPK continue using their existing archive parsers, with
SDL-backed streams for their underlying files; NAP keeps its container stream
and overlay order. `FileSystem.FromPath`, `SoundData.LoadFile`, standalone INI,
resource-DLL, asteroid-INI and StateGraph readers now open path-based files
through `SDLIOStream` as well. When SDL3 is unavailable, the stream wrapper
falls back to `File.OpenRead`. SDL path discovery/base-directory migration and
read-throughput measurements remain open; no evidence currently establishes a
performance advantage.

## Audio

`LibreLancer.Media.AudioManager` owns a dedicated audio thread and uses OpenAL
sources and buffers. Its active behavior includes 2D and 3D sounds, positional
velocity/direction, listener orientation, reference/max distance, cone gain,
Doppler, streaming buffer queues, per-category gain and device-disconnect
recovery through OpenAL extensions.

SDL3 provides audio devices, audio streams, format conversion, queueing and
callbacks, but not a built-in 3D source/mixer model. `AudioManager` now routes
supported SFX and streamed music through SDL3 and implements source gain,
distance/cone attenuation, stereo panning, Doppler, streaming, loop refill and
device rebind. OpenAL remains selectable and is the fallback for unsupported
formats. The remaining work is parity and acceptance: the controlled OpenAL
Soft basic-stereo probe found channel-balance deltas of 7.91 dB at 30 degrees
and 14.87 dB at 45 degrees. The probe does not establish the intended in-game
mix or audible parity; see the
[measurement](sdl3-openal-spatial-pan-20261101.md).

## Recommended next steps

1. Compare SDL3 directory-entry results against the .NET fallback for empty and
   mixed directories, case-sensitive and case-insensitive paths, and the
   recursive cache's reparse-point behavior.
2. Investigate and correct the measured spatial-panning delta against the
   selected OpenAL output mode, then compare loop continuity, decoded samples,
   categories, source priority and output latency.
3. Hear room playlists and spatial sources in the actual client, and verify
   physical device changes/loss and recovery on supported operating systems.

## SDL3 audio output prototype

The Client exposes `lancer --sdl3-audio-smoke` for a synthetic float stereo
tone and `lancer --sdl3-audio-decoder-smoke` for decoded Freelancer PCM. Both
open the default playback device, bind an SDL audio stream, feed PCM in bounded
chunks, and release the stream/device/subsystem. The decoder smoke uses the
embedded Vorbis bell fixture through the production `AudioDecoder`, maps its
sample format, submits multiple chunks with queue backpressure, and waits for
the queue to drain. It is separate from `AudioManager`: it verifies decoding,
device/stream lifecycle, queued PCM acceptance and stream draining, not audible
hardware output, AudioManager integration, 3D attenuation, music crossfades,
hotplug recovery or latency parity. Keep OpenAL as the production backend until
those behaviors are implemented and compared.

The initial Release smoke passed against the bundled Linux x64 SDL3 runtime with
`SDL_AUDIO_DRIVER=dummy`; it returned exit code 0 and reported 38,400 queued
bytes before playback resumed. The decoded-fixture stream run is recorded below.
Neither run captures physical output.

The decoder smoke also passed against the bundled runtime and dummy driver.
It passes the production `AudioDecoder` stream directly to SDL's bounded queue
feeder instead of copying the full decoded track into memory first. SDL playback
resumes after the first chunk; decoding and queue submission continue in
frame-aligned chunks under queue backpressure. The one-pass fixture produced
100,332 bytes of signed 16-bit stereo PCM at 44.1 kHz in 13 chunks, then drained
to zero.

`lancer --sdl3-audio-loop-smoke` additionally rewinds that decoder twice at EOF
and submits all three passes to the same SDL stream without clearing its queue.
It streamed 300,996 bytes in 39 chunks, drained to zero, and matched the
incremental SHA-256 digest for every pass. This verifies deterministic decoder
replay and uninterrupted queue submission, not audible loop-edge quality on a
physical device. AudioManager-backed source management, long-form music, device
hotplug and hardware latency remain untested.

## SDL3 multiple-source mixer probe

`lancer --sdl3-audio-mixer-smoke` binds two independent streams to one playback
device. Source A is a 440 Hz mono float stream at 44.1 kHz; source B is a 660 Hz
mono signed-16 stream at 22.05 kHz. Both are fed in eleven chunks while the
device runs, converted to 48 kHz stereo float, and drained from their separate
queues. SDL's documented behavior is to mix all streams bound to a playback
device ([`SDL_BindAudioStreams`](https://wiki.libsdl.org/SDL3/SDL_BindAudioStreams)).

The probe installs SDL's device postmix callback and analyzes the resulting
float buffer at both source frequencies. The 2026-11-01 dummy-driver run
captured 24,576 frames, with Goertzel powers 5,760,190 at 440 Hz and 3,239,895
at 660 Hz; both source queues drained to zero. This is direct software-mixer
evidence, not an acoustic or hardware-latency test. The follow-up smoke sets
source A to gain 0.50 and source B to gain 0.00, checks both gain readbacks,
and confirms from the postmix that the 440 Hz tone remains while the muted
660 Hz tone falls to near zero (power 3,292,147 versus 34 across 24,576
frames). This verifies SDL stream gain and mute behavior, but not AudioManager
integration or category-gain combination. Spatialization, doppler, hotplug,
music transitions, physical output and perceptual loop quality also remain
unverified. The postmix API is documented at
[`SDL_SetAudioPostmixCallback`](https://wiki.libsdl.org/SDL3/SDL_SetAudioPostmixCallback).

The bindings are declared in focused files instead of enabling the generated
`SDL3_FULL` audio header block, which also exposes unrelated APIs. SDL3 IOStream
access covers loose-directory VFS files, the DATA overlay provider, ZIP/LRPK
backing files and standalone path readers. VFS consumers still receive normal
.NET streams. `Nexus.Assets` also keeps its SDL-independent interface and now
accepts an optional package-file stream provider for Client-side NAP reads.

## AudioManager first production route

The first production slice routes non-positional, non-looping `SoundInstance`
effects through independent SDL audio streams, using source and category gain,
master gain and pitch. The OpenAL source/buffer path remains the fallback for
unsupported PCM formats and the active path for positional sounds, loops and
music. `librelancer_audio_backend` accepts `auto` (default), `sdl3` or `openal`;
the latter forces OpenAL, while `sdl3` prefers the SDL route but retains the
OpenAL fallback where it is available. If OpenAL cannot initialize, SDL one-shot
effects remain available, but spatial sounds and music do not.

`lancer` Release build succeeds with this integration. The existing SDL mixer
smoke validates independent streams and stream gain but does not itself
exercise `AudioManager`; the separate routing smoke is documented below.
Spatialization, loops, streamed music, source prioritization, hotplug and
physical-output listening remain open.

## SDL3 IOStream versus FileStream

A warm-cache microbenchmark compared a 32 MiB synthetic file through the
bundled SDL3 runtime and .NET 10.0.114 on Linux x64 / Intel Core i9-13900H.
The harness confirmed `SDLIOStream` as the active stream type and used the
same precomputed random offsets for both implementations. Seven sequential
passes and five random-access passes were timed in randomized order; each
random sample performed 100,000 seek/read operations. Median elapsed times:

| Access pattern | FileStream | SDLIOStream | Buffered SDLIOStream |
| --- | ---: | ---: | ---: |
| Sequential, 16 KiB reads (40 × 32 MiB) | 92.9 ms | 93.9 ms | 94.5 ms |
| Random, 512-byte reads (100,000 ops) | 58.8 ms | 72.9 ms | 113.6 ms |
| Random, 4 KiB reads (100,000 ops) | 56.1 ms | 104.0 ms | 108.7 ms |
| Random, 16 KiB reads (100,000 ops) | 112.3 ms | 162.7 ms | 167.0 ms |

This synthetic warm-cache run suggests parity for large sequential access and
a measurable SDL overhead for random seeks; `BufferedStream` did not remove
that overhead. It is not a cold-storage, retail-asset, archive-parser, or
end-to-end startup benchmark. Keep the existing SDL path where it provides a
platform integration benefit, but do not expand it for performance reasons
without workload-specific measurements. The NAP package workload was not
included.

## Active NAP package through SDLIOStream

`Nexus.Assets` now accepts an optional `Func<string, Stream>` for package-file
reads without depending on SDL. Client startup, LancerEdit and the NAP renderer
diagnostics supply `SDLIOStream.OpenRead`; server and packaging-CLI callers
retain the default `FileStream`. The selected provider is used to hash and parse
the active NAP package from the same stream, then again for each seekable
chunk-backed entry stream.

A QA archive was built from the generated fixture under
`Data/NAP/QA/sdl3-nap-io-smoke/source/` into
`Data/NAP/QA/sdl3-nap-io-smoke/app/packages/`. `nexus-pack verify-active`
confirmed its archive hash and manifest before the runtime probe. The probe
loaded the active package with `SDLIOStream.OpenRead`, read all 600,000 payload
bytes through the NAP entry stream and matched the source SHA-256. The stream
factory reported three `SDLIOStream` instances: one for the active manifest,
one for package hashing/parsing and one for chunk payload reads. This confirms
the Client NAP path, not physical audio output or cold-storage performance.

## OpenAL reference-path correction

A source audit found two property-routing mistakes in `AudioManager`: listener
velocity was sent to `AL_POSITION`, and per-source direction was sent to
`AL_VELOCITY` while also overwriting the stored velocity. Both now target their
corresponding OpenAL properties, and direction updates preserve the direction
field. This repairs the OpenAL reference behavior used for future SDL3 parity
comparisons. The change has been build-checked; a 3D scene/listener runtime
comparison remains outstanding.

## AudioManager SDL3 one-shot runtime smoke

`lancer --sdl3-audiomanager-smoke` creates a synthetic 440 Hz mono PCM one-shot
and sends it through the production `AudioManager`. The diagnostic records
whether the instance was actually routed through SDL3 and fails if it only
completes through the manager's no-device timeout path. On 2026-11-01 it passed
with `SDL_AUDIO_DRIVER=dummy`, `librelancer_audio_backend=sdl3`, and
`ALSOFT_DRIVERS=invalid`; the log confirmed SDL3 device/stream playback while
OpenAL failed to open. This proves AudioManager routing and one-shot lifecycle
against SDL's dummy output, not audible output on physical hardware. One initial
run exposed an invalid SDL output-stream specification; the spec is now set to
stereo float at 48 kHz, and the corrected route passed. Unsupported PCM formats,
3D spatialization, loops, music and device changes remain outside this slice.

## Linux SDL3 runtime audio driver

The bundled SDL3 runtime initially reported only `disk, dummy` as available
audio drivers, so it could not open the host's ALSA/PipeWire playback device.
`BuildLL` now detects ALSA headers plus the versioned `libasound.so.2` runtime
library and configures SDL's ALSA backend for dynamic loading. This covers Linux
images that omit the unversioned `libasound.so` development symlink while
retaining the SDL runtime dependency at load time.

The `BuildSDL3` target configured SDL 3.2.0 with `SDL_ALSA=ON` and
`SDL_ALSA_SHARED=ON`, rebuilt the bundled native library, and the clean Client
Release build copied the same SHA-256 runtime into the app output. The
AudioManager smoke then passed with `SDL_AUDIO_DRIVER=alsa`, OpenAL unavailable,
and the ALSA default routed through PipeWire. `wpctl status` showed the default
speaker sink at volume 0.00 and muted, so this verifies opening and feeding the
real system audio route but not audible output. The SDL runtime continues to
use its dummy driver in builds where ALSA headers or runtime library are absent.

## Spatial mono one-shot routing

`AudioManager` now routes supported mono and stereo one-shots through SDL3. Its software
spatial path applies inverse-distance attenuation, source-cone gain,
listener-relative equal-power stereo panning, and Doppler pitch updates as the
source or listener moves. Spatial stereo PCM is downmixed to mono, then expanded
into two isolated stereo source streams so each output side can be independently
gained. Looping SFX use a bounded queue refilled in chunks of at most 8,192
frames. Its target buffers about 80 ms at the current pitch, with a 16 KiB
minimum and 256 KiB maximum; this avoids queuing repeated copies of the full
sound buffer while accounting for pitch shifts. SDL3 music streaming is
implemented and its AudioManager lifecycle is covered below. Source
prioritization and physical-device loss recovery still need parity/runtime
acceptance.

The `--sdl3-audio-spatial-mix-smoke` postmix probe confirmed isolated channel
output: left-only energy `(59999997020, 0)` and right-only energy
`(0, 59999997020)`, over 14,336 captured frames per run. The production
`--sdl3-audiomanager-smoke` also completed moving mono and stereo 3D one-shots,
then kept a spatial loop active for more than two sample durations and stopped
it cleanly. Each was confirmed on the SDL3 route. Release build passed with zero errors.
Dummy and ALSA/PipeWire device-route runs passed with OpenAL disabled. The host
output remained muted, so these runs do not verify audible balance or Doppler
perception on physical speakers.

## SDL3 streamed music

`MusicPlayer` now uses an SDL3 music stream when SDL3 is active. It keeps the
existing decoder streaming boundary and queues at most a 64 KiB high-water
target, refilling below 32 KiB. Looping rewinds the decoder as chunks reach
EOF. The existing per-track gain/crossfade path also updates SDL stream gain;
Stop disposes active and fading streams. At non-loop EOF, the SDL stream is
flushed so converter residue cannot prevent `MusicPlayer` from reaching its
stopped state. If SDL3 stream setup fails and OpenAL is available, the track
falls back to the existing `StreamingSource`.

The AudioManager diagnostic played the embedded Vorbis fixture as a loop,
started a second stream with a crossfade, checked that the active SDL queue
remained populated, stopped both tracks, and played a non-looping stream to its
terminal state. It passed with OpenAL unavailable on SDL dummy and ALSA/PipeWire.
The system output remains muted, so this confirms decoder/queue lifecycle but
not audible quality. In-game playlist handoff, long-session scheduling and
device-loss recovery remain unverified.

## Fresh Debug audio route rerun (2026-11-01)

The current Debug configuration built successfully with 22 projects, zero
errors and 169 compiler warnings. Running
`SDL_AUDIO_DRIVER=dummy ALSOFT_DRIVERS=invalid
src/lancer/bin/Debug/net10.0/lancer --sdl3-audiomanager-smoke` again confirmed
the SDL3 device opened at 48 kHz stereo while OpenAL could not open a device.
The production `AudioManager` then reported successful SDL3 routing for the
one-shot, moving mono and stereo spatial one-shots, spatial loop, and embedded
Vorbis music loop/crossfade/stop/natural-end sequence. The process exited 0.
This is a fresh software-route and lifecycle check; the dummy sink cannot
establish audible quality, in-game playlist scheduling, or physical-device
hotplug recovery.

## System default device migration

`SDL3AudioDevice.Open()` opens `SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK` and binds
the effect and music streams to that SDL device. SDL3's
[migration notes](https://wiki.libsdl.org/SDL3/README-migration) state that
SDL3 migrates open playback devices to the new physical device when the system
default changes. The client's two-second health check verifies the logical
device format and stream bindings; if they fail, it opens the system default
again and rebinds the active streams.

The repeated logical-device rebind path now has a controlled runtime check:
`--sdl3-audiomanager-smoke` forces a second default-device open while a looping
SFX stream and later a looping music stream are active. The smoke verifies that
the logical device ID changes and both SDL queues remain active. It passed with
`SDL_AUDIO_DRIVER=dummy` and OpenAL unavailable; the log is
[`sdl3-data-audio-device-rebind-20261101.log`](sdl3-data-audio-device-rebind-20261101.log).
This does not simulate unplugging a physical device. Device unplug/reconnect,
route continuity, in-game playlist handoff and audible output still need live
acceptance.
