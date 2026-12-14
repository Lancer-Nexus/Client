# SDL3 directory enumeration runtime smoke (2026-11-01)

The Release client smoke exercised a synthetic mixed directory containing one
file, one populated directory and one empty directory. It checked SDL3 entry
enumeration, file/directory classification, empty results and case-insensitive
VFS lookup. The fixture uses only temporary text files; no NAP container or game
assets were used.

Run the SDL3 implementation and then the .NET fallback:

```sh
DOTNET_ROOT=/opt/dotnet-10 DOTNET_ROOT_X64=/opt/dotnet-10 \
  src/lancer/bin/Release/net10.0/lancer --sdl3-directory-enumeration-smoke

librelancer_no_sdl3=1 DOTNET_ROOT=/opt/dotnet-10 DOTNET_ROOT_X64=/opt/dotnet-10 \
  src/lancer/bin/Release/net10.0/lancer --dotnet-directory-enumeration-smoke
```

Both processes exited 0:

```text
Directory enumeration passed via SDL3: mixed entries, empty directory, file/directory classification, and case-insensitive VFS lookup.
Directory enumeration passed via .NET fallback: mixed entries, empty directory, file/directory classification, and case-insensitive VFS lookup.
```

The smoke also confirms that `SDLIOStream.OpenRead` selects `SDLIOStream` in the
first process and `FileStream` when `librelancer_no_sdl3=1`. It ran on Linux's
case-sensitive filesystem; case-insensitive VFS lookup was checked by requesting
mixed-case virtual paths. A native case-insensitive filesystem and the
recursively cached `SysFolder` reparse-point behavior remain unverified.
