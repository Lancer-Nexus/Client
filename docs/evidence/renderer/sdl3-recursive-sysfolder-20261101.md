# SDL3 recursive SysFolder enumeration (2026-11-01)

`SysFolder.WalkDirContents` now obtains file and directory names through
`SDLIOStream.GetFiles` and `SDLIOStream.GetDirectories`. It still checks
`File.GetAttributes` for each child directory and does not recurse when the
`ReparsePoint` flag is set. SDL3 does not expose that attribute in
`SDL_PathInfo`, so the targeted .NET attribute query preserves the existing
no-recursion behavior.

The focused command
`dotnet test src/LibreLancer.Tests/LibreLancer.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~SysFolderCacheMissTests`
passed all four tests on Linux. Coverage includes recursive case-insensitive
lookup, cache misses, case-colliding directories, and a directory symlink whose
target's deeper contents must not be entered by the cache. This confirms the
Linux path only; a native case-insensitive filesystem run remains open.
