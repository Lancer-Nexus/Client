# SDL3 Linux x64 bundle build (2026-11-01)

## Pinned source and build

SDL 3.2.0 is the version already shipped as `SDL3.dll` in the Windows native
dependencies. BuildLL now uses the matching official source archive:

- Source: `https://www.libsdl.org/release/SDL3-3.2.0.tar.gz`
- SHA-256: `bf308f92c5688b1479faf5cfe24af72f3cd4ce08d0c0670d6ce55bc2ec1e9a5e`
- Target: Linux x64 shared library, ABI name `libSDL3.so.0`
- Enabled backends: X11, OpenGL, Vulkan/SDL_GPU and offscreen video
- SDL3 shared library dependencies reported by `ldd`: libc and libm; X11 is
  loaded dynamically by SDL

The initial configure failed because this host lacked Xext development headers.
The follow-up build used the distribution's `libxext-dev` package extracted
under `obj/sdl3-sysroot`; it did not install or modify system packages. Its
development package lacked the linked Xext runtime soname, so the test sysroot
was completed with a link to the system `libXext.so.6`. The resulting SDL build
selected `libXext.so.6` for its dynamic X11 module and built all shared-library
targets. Normal builds require `libx11-dev`, `libxext-dev`, CMake and a C
compiler. This Linux bundle currently selects X11; Wayland and non-x64 Linux
packages remain open.

BuildLL verifies the downloaded archive hash before extraction. Its standalone
`BuildSDL3` target passed and `BuildNatives` depends on it. The target builds SDL3
and copies the versioned library bytes to
`bin/natives/x64/libSDL3.so.0`, and includes the upstream license in the release
package. The Linux DllImport resolver loads that package-local file first, then
retains the system `libSDL3.so.0` mapping for development layouts.

The generated library SHA-256 is
`926a2a312f016a95e4148a155dec735e3b7082e2456b6a1a6e91be0baa6f970f`; `ldd`
reports only libc and libm. A self-contained Release publish under `obj/`
automatically copied that exact library into `x64/` from `bin/natives/x64/`.
The client ran with no `LD_LIBRARY_PATH`; `LD_DEBUG=libs` confirms it loaded
the package-local file. SDL 3.2.0 initialized the X11 driver and its Vulkan
smoke exited 0 after PBR HDR/LDR readback and GPU resource-retirement checks.
The OpenGL context also initialized on Mesa Intel Iris Xe and passed the first
solid, four-quadrant texture and rich-text pixel probes. The full OpenGL
lifecycle smoke did not finish: this X display did not deliver its expected
resize event. A full BuildNatives/package build remains unverified because the
existing root CMake cache points at deleted Fontconfig/HarfBuzz development
files under `/tmp`.

## Windows x64 packaged runtime resolution

The existing Windows release includes `lib/x64/SDL3.dll`. The DLL in the
release output and `bin/natives/x64/SDL3.dll` has SHA-256
`5a269cf6db3bc10383079d76fa5951191942f32612445907a0f38ef375dc4646`, matching
the `SDL3.dll` extracted from the official
[`SDL3-3.2.0-win32-x64.zip`](https://www.libsdl.org/release/SDL3-3.2.0-win32-x64.zip)
archive (archive SHA-256 `9312c562370dc2d9218620be28221bd9ddbf90c7fc5f59e2f642c7637d01c947`).
The native resolver now checks `x64/` beside the application and beside the
managed assembly, covering both Linux and Windows release layouts. A Windows
SDL3 startup under Wine or native Windows has not yet been captured.
