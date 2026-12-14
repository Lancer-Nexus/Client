using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using static Bullseye.Targets;
using static BuildLL.Runtime;

namespace BuildLL
{
    class Program
    {
        private static string versionSetting = "git";
        private static string prefix = "/usr/local/";
        private static string buildTool = "make";
        private static string genTool = "Unix Makefiles";
        private static int parallel = -1;
        private static string? serverRid = null;
        private static bool buildDebug = false;
        private static bool buildO0 = false;
        private static bool withWin32 = false;
        private static bool withWin64 = false;
        private static bool withUpdates = true;
        private static bool withNexusClusterServer = false;
        private static string updateChannel = "daily";
        private static VSVersion vsVersion = VSVersion.Any;

        private static DateTime Invoked = DateTime.UtcNow;
        public static void Options()
        {

            IntArg("-j|--jobs", x => parallel = x, "Parallelism for native build step");

            FlagArg("--debug", () => buildDebug = true, "Build natives with debug info");
            FlagArg("--O0", () => buildO0 = true, "Build natives with -O0 debug");
            FlagArg("--with-win32", () => withWin32 = true, "Also build for 32-bit windows");
            FlagArg("--with-win64", () => withWin64 = true, "(Linux only) Also build for 64-bit windows");
            FlagArg("--no-updates", () => withUpdates = false, "Disables built in updater (SDK only)");
            FlagArg("--nexus-cluster-server", () => withNexusClusterServer = true, "Build LLServer with optional Lancer Nexus Cluster and FLHookCompat integrations");

            StringArg("--prefix", x => prefix = x, "Set cmake install prefix");
            StringArg("--assemblyversion", x => versionSetting = x, "Set generated version");
            StringArg("-r|--rid", x => serverRid = x, "Set runtime identifier for server-only build");
            StringArg("--update-channel", v => updateChannel = v, "Sets update channel for this build (SDK only)");
            StringArg("-g|--generator", x => {
                genTool = x.Equals("ninja", StringComparison.OrdinalIgnoreCase) ? "Ninja" : "Unix Makefiles";
                buildTool = x.Equals("ninja", StringComparison.OrdinalIgnoreCase) ? "ninja" : "make";
            }, "Set CMake generator (UNIX only)");
            StringArg("--vsversion", v =>
            {
                if (!Enum.TryParse(v, true, out vsVersion))
                {
                    throw new Exception($"Unrecognised VS version: {v}");
                }
            }, $"Sets Visual Studio version ({string.Join(',', Enum.GetNames<VSVersion>())})");
        }

        static readonly string[] sdkProjects = {
            "src/lancer/lancer.csproj",
            "src/LLServer/LLServer.csproj",
            "src/LLServerGui/LLServerGui.csproj",
            "src/Editor/InterfaceEdit/InterfaceEdit.csproj",
            "src/Editor/LancerEdit/LancerEdit.csproj",
            "src/Editor/lleditscript/lleditscript.csproj",
            "src/Launcher/Launcher.csproj"
        };

        static readonly string[] engineProjects = {
            "src/lancer/lancer.csproj",
            "src/Launcher/Launcher.csproj",
            "src/LLServer/LLServer.csproj",
            "src/LLServerGui/LLServerGui.csproj",
        };

        static void Clean()
        {
            Dotnet.Clean("src/LLShaderCompiler/LLShaderCompiler.csproj", "Debug");
            Dotnet.Clean("LibreLancer.sln", "Debug");
            Dotnet.Clean("LibreLancer.sln");
            RmDir("./obj/");
            RmDir("./bin/");
        }

        static async Task HeadlessBuild(string rid)
        {
            var objDir = "./obj/artifacts-headless";
            var binDir = "./bin/librelancer-server-";
            var outdir = binDir + rid;
            Dotnet.Restore("LibreLancer.sln", rid, objDir, ClusterBuildProperties);
            var settings = new DotnetPublishSettings()
            {
                Configuration = "Release",
                OutputDirectory = objDir,
                Runtime = rid,
                SelfContained = true,
                Extra = "-p:DisableShaders=True " + ClusterBuildPropertiesForServer
            };
            Dotnet.Publish("src/LLServer/LLServer.csproj", settings);
            await CustomPublish.MergeAndPatch(objDir, binDir + rid, rid, ["LLServer"]);
            CopyDataOverlay(outdir);
            CopyFile("Credits.txt", outdir);
            CopyFile("LICENSE", outdir);
        }

        private static string ClusterBuildPropertiesForServer => withNexusClusterServer
            ? "-p:EnableClusterIntegration=true -p:EnableFlHookCompat=true"
            : string.Empty;

        private static string ClusterBuildProperties => withNexusClusterServer
            ? ClusterBuildPropertiesForServer
            : string.Empty;

        private static HashSet<string> published = [];

        static async Task FullBuild(string rid, bool sdk)
        {
            var projs = sdk ? sdkProjects : engineProjects;
            var objDir = "./obj/artifacts";
            var binDir = sdk ? "./bin/librelancer-sdk-" : "./bin/librelancer-";
            var outdir = binDir + rid;
            Dotnet.Restore("LibreLancer.sln", rid, objDir, ClusterBuildProperties);
            foreach (var proj in projs)
            {
                if (!published.Add($"{proj}:{rid}"))
                    continue;
                var settings = new DotnetPublishSettings()
                {
                    Configuration = "Release",
                    OutputDirectory = objDir,
                    Runtime = rid,
                    SelfContained = true,
                    Extra = Path.GetFileNameWithoutExtension(proj) == "LLServer" ? ClusterBuildPropertiesForServer : null
                };
                Dotnet.Publish(proj, settings);
            }
            await CustomPublish.MergeAndPatch(objDir, binDir + rid, rid,
                projs.Select(x => Path.GetFileNameWithoutExtension(x)).ToArray());
            CopyDataOverlay(outdir);
            if (sdk)
            {
                var docsdir = Path.Combine(outdir, "lib/Docs");
                Directory.CreateDirectory(docsdir);
                CustomPublish.CopyFilesRecursively(new DirectoryInfo("./bin/docs"),
                    new DirectoryInfo(docsdir));
            }
            CopyFile("Credits.txt", outdir);
            if (IsWindows) {
                CopyFile("deps/openal-soft-license.txt", outdir);
                CopyFile("deps/openal-soft-sourceurl.txt", outdir);
            }
            if (rid == "linux-x64")
                File.Copy("obj/sdl3-source/SDL3-3.2.0/LICENSE.txt",
                    Path.Combine(outdir, "SDL3-LICENSE.txt"), true);
            CopyFile("LICENSE", outdir);
            var unixTime = (long)((Invoked - new DateTime(1970, 1, 1, 0, 0, 0)).TotalSeconds);
            if (sdk && withUpdates) {
                File.WriteAllText(Path.Combine(outdir, "lib", "updates.ini"), $"[Updates]\nserver=https://librelancer.net/builds/\nchannel={updateChannel}");
                File.WriteAllText(Path.Combine(outdir,"lib","build.txt"), $"{rid};{unixTime}");
                if(rid.StartsWith("win"))
                    CopyFile("src/updater.win32/updater.exe", Path.Combine(outdir,"lib/"));
                var manifest =
                    Directory.EnumerateFiles(outdir, "*.*", SearchOption.AllDirectories)
                        .Select(x => Path.GetRelativePath(outdir, x).Replace('\\', '/')).ToArray();
                File.WriteAllLines(Path.Combine(outdir, "lib", "manifest.txt"), manifest);
            }

            if (sdk)
            {
                Directory.CreateDirectory(Path.Combine(outdir, "blender"));
                await using var blAddon = File.Create(Path.Combine(outdir, "blender", "librelancer_addon.zip"));
                ZipFile.CreateFromDirectory("src/Editor/librelancer_blender_addon", blAddon, CompressionLevel.Optimal,
                    true);
            }
        }

        static void CopyDataOverlay(string outputDirectory)
        {
            var source = new DirectoryInfo("./data");
            if (source.Exists)
                CustomPublish.CopyFilesRecursively(source,
                    new DirectoryInfo(Path.Combine(outputDirectory, "lib", "data")));
        }

        static string GetLinuxRid()
        {
            var uname = Bash("uname -m", false).Trim().ToLowerInvariant();

            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                if (uname.StartsWith("arm64"))
                    return "osx-arm64";
                return "osx-x64";
            }
            else
            {
                if(uname.StartsWith("aarch64"))
                    return "linux-arm64";
                if(uname.StartsWith("armv"))
                    return "linux-arm";
                if(uname.StartsWith("x86_64"))
                    return "linux-x64";
                return "linux-x86";
            }
        }

        static void FindDXC()
        {
            if (IsWindows)
            {
                if (Config.GetBool("USE_SYSTEM_DXC") && FindExeWin32("dxc.exe", []) != null)
                {
                    Console.WriteLine("dxc.exe located on PATH");
                    return;
                }
                if (File.Exists("bin/builddeps/bin/x64/dxc.exe"))
                {
                    Console.WriteLine("dxc.exe located");
                    return;
                }
                if (!File.Exists("obj/dxc.zip"))
                {
                    DownloadFile(Config["DXC_WINX64"], "obj/dxc.zip");
                }
                using var zip = File.OpenRead("obj/dxc.zip");
                ZipFile.ExtractToDirectory(zip, "bin/builddeps", true);
                Console.WriteLine("Pre-built dxc extracted");
                return;
            }
            if (Config.GetBool("USE_SYSTEM_DXC") && UnixHasCommand("dxc"))
            {
                Console.WriteLine("dxc located on PATH");
                return;
            }
            if (File.Exists("bin/builddeps/bin/dxc"))
            {
                Console.WriteLine("dxc located");
                return;
            }

            var rid = GetLinuxRid();
            if (rid == "linux-x64")
            {
                if (!File.Exists("obj/dxc.tar.gz"))
                {
                    DownloadFile(Config["DXC_LINUXX64"], "obj/dxc.tar.gz");
                }
                using var tar = new GZipStream(File.OpenRead("obj/dxc.tar.gz"), CompressionMode.Decompress);
                TarFile.ExtractToDirectory(tar, "bin/builddeps", true);
                Console.WriteLine("Pre-built dxc extracted");
                return;
            }

            if(!File.Exists("obj/dxc-source/CMakeLists.txt"))
            {
                string gitArgs = $"clone {Quote(Config["DXC_SOURCE"])} {Quote(Path.GetFullPath("obj/dxc-source"))}";
                string checkoutArgs = $"checkout {Config["DXC_COMMIT"]}";
                RunCommand("git", gitArgs);
                RunCommand("git", checkoutArgs, "obj/dxc-source");
                RunCommand("git", "submodule update --init --recursive", "obj/dxc-source");
                Console.WriteLine("dxc source cloned");
            }

            var srcDir = Path.GetFullPath("obj/dxc-source");
            Directory.CreateDirectory("obj/dxc-build");
            CMake.Run(srcDir, new CMakeSettings()
            {
                OutputPath = "obj/dxc-build",
                Generator = genTool,
                Options = [ "-DSPIRV_WERROR=OFF" ],
                Cache = Path.Combine(srcDir, "cmake/caches/PredefinedParams.cmake"),
                BuildType = "Release"
            });
            string pl = "";
            if (parallel > 0) pl = "-j" + parallel;
            RunCommand(buildTool, pl, "obj/dxc-build");
            Directory.CreateDirectory("bin/builddeps/bin");
            File.CreateSymbolicLink(Path.GetFullPath("bin/builddeps/bin/dxc"), Path.GetFullPath("obj/dxc-build/bin/dxc"));
        }

        static void BuildSDL3LinuxX64()
        {
            const string sourceUrl = "https://www.libsdl.org/release/SDL3-3.2.0.tar.gz";
            const string sourceSha256 = "bf308f92c5688b1479faf5cfe24af72f3cd4ce08d0c0670d6ce55bc2ec1e9a5e";
            const string archivePath = "obj/sdl3-3.2.0.tar.gz";
            const string sourceRoot = "obj/sdl3-source";
            const string sourcePath = "obj/sdl3-source/SDL3-3.2.0";
            const string extractionMarker = "obj/sdl3-source/.sdl3-3.2.0-extracted";
            const string buildPath = "obj/sdl3-linux-x64";
            const string outputPath = "bin/natives/x64/libSDL3.so.0";

            if (!File.Exists(archivePath))
                DownloadFile(sourceUrl, archivePath);

            using (var archive = File.OpenRead(archivePath))
            {
                var actualHash = Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant();
                if (!actualHash.Equals(sourceSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"SDL3 source archive SHA-256 mismatch: {actualHash}");
            }

            if (!File.Exists(extractionMarker) ||
                File.ReadAllText(extractionMarker) != sourceSha256)
            {
                if (Directory.Exists(sourcePath))
                    Directory.Delete(sourcePath, true);
                Directory.CreateDirectory(sourceRoot);
                RunCommand("tar", $"-xzf {Quote(Path.GetFullPath(archivePath))} -C {Quote(Path.GetFullPath(sourceRoot))}");
                if (!File.Exists(Path.Combine(sourcePath, "CMakeLists.txt")))
                    throw new InvalidDataException("SDL3 source archive did not contain the expected source root");
                File.WriteAllText(extractionMarker, sourceSha256);
            }

            var sdlOptions = new List<string>
            {
                "-DSDL_SHARED=ON", "-DSDL_STATIC=OFF", "-DSDL_TEST_LIBRARY=OFF",
                "-DSDL_TESTS=OFF", "-DSDL_EXAMPLES=OFF", "-DSDL_INSTALL=OFF",
                "-DSDL_GPU=ON", "-DSDL_VULKAN=ON", "-DSDL_OPENGL=ON",
                "-DSDL_X11=ON", "-DSDL_X11_SHARED=ON", "-DSDL_WAYLAND=OFF",
                "-DSDL_OFFSCREEN=ON", "-DSDL_ALSA=ON", "-DSDL_ALSA_SHARED=ON"
            };
            var alsaInclude = new[] { "/usr/include", "/usr/local/include" }
                .FirstOrDefault(path => File.Exists(Path.Combine(path, "alsa", "asoundlib.h")));
            var asoundLibrary = new[]
                {
                    "/lib/x86_64-linux-gnu/libasound.so.2", "/usr/lib/x86_64-linux-gnu/libasound.so.2",
                    "/lib64/libasound.so.2", "/usr/lib64/libasound.so.2",
                    "/lib/libasound.so.2", "/usr/lib/libasound.so.2"
                }
                .FirstOrDefault(File.Exists);
            if (alsaInclude != null && asoundLibrary != null)
            {
                // SDL's dynamic ALSA driver only needs the versioned runtime
                // library. Some Linux images ship headers and libasound.so.2
                // without the unversioned libasound.so development symlink.
                sdlOptions.Add($"-DALSA_INCLUDE_DIR={alsaInclude}");
                sdlOptions.Add($"-DALSA_LIBRARY={asoundLibrary}");
                sdlOptions.Add($"-DASOUND_LIB={asoundLibrary}");
            }
            else
            {
                Console.WriteLine("SDL3 ALSA audio driver unavailable: ALSA headers or libasound.so.2 were not found");
            }

            CMake.Run(sourcePath, new CMakeSettings
            {
                OutputPath = buildPath,
                Generator = genTool,
                BuildType = "Release",
                Options = sdlOptions.ToArray()
            });

            var buildArgs = parallel > 0 ? "-j" + parallel : "";
            RunCommand(buildTool, buildArgs, buildPath);

            var builtLibrary = Path.Combine(buildPath, "libSDL3.so.0.2.0");
            if (!File.Exists(builtLibrary))
                throw new FileNotFoundException("SDL3 build did not produce the pinned Linux x64 library", builtLibrary);
            File.Copy(builtLibrary, outputPath, true);
            Console.WriteLine($"Bundled SDL3 runtime: {outputPath}");
        }

        private static string VersionString = "";
        public static void Targets()
        {
            if(parallel > 0) Dotnet.CPUCount = parallel;
            /* webhook things */
            Target("default", DependsOn("BuildAll"));
            Target("BuildAll", DependsOn("BuildEngine", "BuildSdk"));

            Target("GenerateVersion", () =>
            {
                var version = versionSetting;
                if (version == "git")
                {
                    var lastSha = Git.ShaTip(".");
                    version = string.Format("{0}-git ({1})", lastSha.Substring(0, 7),
                        DateTime.Now.ToString("yyyyMMdd"));
                }

                string msvcDefine = IsWindows ? "<DefineConstants>MSVC_BUILD</DefineConstants>" : "";
                string commonVersion =
                    $"<!-- This file is AutoGenerated -->\n<Project><PropertyGroup><IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion><InformationalVersion>{version}</InformationalVersion>{msvcDefine}</PropertyGroup></Project>";
                Console.WriteLine($"Version: {version}");
                VersionString = version;
                if (!File.Exists("./src/CommonVersion.props") ||
                    File.ReadAllText("./src/CommonVersion.props") != commonVersion)
                {
                    File.WriteAllText("./src/CommonVersion.props", commonVersion);
                    Console.WriteLine("Updated version file ./src/CommonVersion.props");
                }
            });

            Target("GenerateInterface", DependsOn("GenerateVersion", "ShaderDependencies"), () =>
            {
                Dotnet.Run("src/Editor/InterfaceEdit/InterfaceEdit.csproj","obj/interface", "--compile");
            });

            Target("ShaderDependencies", () =>
            {
                Directory.CreateDirectory("bin/builddeps");
                Directory.CreateDirectory("obj/spirvcross");
                string[] spvOpts = ["-DSPIRV_CROSS_SHARED=ON", "-DSPIRV_CROSS_STATIC=OFF", "-DSPIRV_CROSS_CLI=OFF", "-DSPIRV_CROSS_ENABLE_TESTS=OFF"];
                if (IsWindows)
                {
                    WindowsNatives.Build("extern/SPIRV-Cross", "obj/spirvcross", "SPIRV-Cross", "MinSizeRel",
                        VSVersion.Any, MSBuildPlatform.x64, spvOpts);
                } else {
                    CMake.Run("extern/SPIRV-Cross", new CMakeSettings()
                    {
                        OutputPath = "obj/spirvcross",
                        Generator = genTool,
                        BuildType = "MinSizeRel",
                        Options = spvOpts
                    });
                    string pl = "";
                    if (parallel > 0) pl = "-j" + parallel;
                    RunCommand(buildTool, pl, "obj/spirvcross");
                }
                CopyDirContents("obj/spirvcross", "bin/builddeps", false, "*.so");
                CopyDirContents("obj/spirvcross", "bin/builddeps", false, "*.dll");
                CopyDirContents("obj/spirvcross", "bin/builddeps", false, "*.dylib");
                if(IsWindows)
                {
                    CopyDirContents("obj/spirvcross/MinSizeRel", "bin/builddeps", false, "*.dll");
                }
                FindDXC();
                Dotnet.BuildDebug("src/LLShaderCompiler/LLShaderCompiler.csproj");
            });

            Target("BuildSDL3", () =>
            {
                if (!IsWindows && GetLinuxRid() == "linux-x64")
                    BuildSDL3LinuxX64();
            });

            Target("BuildNatives", DependsOn("BuildSDL3"), () =>
            {
                if (buildDebug) Console.WriteLine("Building natives with debug info");
                if (buildO0) Console.WriteLine("Building natives with O0 level debug");
                Directory.CreateDirectory("obj");
                Directory.CreateDirectory("bin/natives/x86");
                Directory.CreateDirectory("bin/natives/x64");
                string config = buildDebug ? "RelWithDebInfo" : "MinSizeRel";
                if(buildO0)
                    config = "Debug";
                if (IsWindows)
                {
                    Directory.CreateDirectory("obj/x86");
                    Directory.CreateDirectory("obj/x64");
                    CopyDirContents("./deps/x64/", "./bin/natives/x64", false, "*.dll");
                    if (withWin32)
                    {
                        CopyDirContents("./deps/x86/", "./bin/natives/x86", false, "*.dll");
                        //build 32-bit
                        WindowsNatives.Build(".", "obj/x86", "librelancernatives", config,
                            vsVersion, MSBuildPlatform.x86);
                        CopyDirContents("./obj/x86/binaries/", "./bin/natives/x86", false, "*.dll");
                        if (buildDebug || buildO0) CopyDirContents("./obj/x86/binaries/", "./bin/natives/x86", false, "*.pdb");
                    }
                    //build 64-bit
                    WindowsNatives.Build(".", "obj/x64", "librelancernatives", config,
                        vsVersion, MSBuildPlatform.x64);
                    CopyDirContents("./obj/x64/binaries/", "./bin/natives/x64", false, "*.dll");
                    if (buildDebug || buildO0) CopyDirContents("./obj/x64/binaries/", "./bin/natives/x64", false, "*.pdb");

                }
                else
                {
                    string args = "";
                    if (parallel > 0) args = "-j" + parallel;

                    if (withWin32) {
                        Directory.CreateDirectory("obj/x86-mingw");
                        CopyDirContents("./deps/x86/", "./bin/natives/x86", false, "*.dll");
                        CMake.Run(".", new CMakeSettings()
                        {
                            OutputPath = "obj/x86-mingw",
                            Options = new[] { "-DCMAKE_INSTALL_PREFIX=" + prefix, "-DCMAKE_TOOLCHAIN_FILE=./scripts/mingw-w64-i686.cmake" },
                            BuildType = config
                        });
                        RunCommand(buildTool, args, "obj/x86-mingw");
                        CopyDirContents("obj/x86-mingw/binaries/", "./bin/natives/x86/", false, "*.dll");
                        MingwDeps.CopyMingwDependencies("i686-w64-mingw32","./bin/natives/x86/");
                    }
                    if (withWin64)
                    {
                        Directory.CreateDirectory("obj/x64-mingw");
                        CopyDirContents("./deps/x64/", "./bin/natives/x64", false, "*.dll");
                        CMake.Run(".", new CMakeSettings()
                        {
                            OutputPath = "obj/x64-mingw",
                            Options = new[] { "-DCMAKE_INSTALL_PREFIX=" + prefix, "-DCMAKE_TOOLCHAIN_FILE=./scripts/mingw-w64-x86_64.cmake" },
                            BuildType = config
                        });
                        RunCommand(buildTool, args, "obj/x64-mingw");
                        CopyDirContents("obj/x64-mingw/binaries/", "./bin/natives/x64");
                        MingwDeps.CopyMingwDependencies("x86_64-w64-mingw32","./bin/natives/x64/");
                    }
                    //Build linux
                    CMake.Run(".", new CMakeSettings()
                    {
                        OutputPath = "obj",
                        Generator = genTool,
                        Options = new[] { "-DCMAKE_INSTALL_PREFIX=" + prefix },
                        BuildType = config
                    });
                    RunCommand(buildTool, args, "obj");
                    CopyDirContents("obj/binaries/", "./bin/natives/");
                }
            });

            Target("Clean", () =>
            {
                Clean();
            });

            Target("HeadlessServer", DependsOn("GenerateVersion"), async () =>
            {
                var rid = serverRid ?? (IsWindows ? "win-x64" : GetLinuxRid());
                await HeadlessBuild(rid);
            });


            Target("BuildEngine", DependsOn("GenerateVersion", "GenerateInterface", "BuildNatives", "ShaderDependencies"), async () =>
            {
                if(withWin32)
                    await FullBuild("win-x86", false);
                if(IsWindows || withWin64)
                    await FullBuild("win-x64", false);
                if(!IsWindows)
                    await FullBuild(GetLinuxRid(), false);
            });
            Target("BuildDocumentation", DependsOn("GenerateVersion", "ShaderDependencies"), () =>
            {
                string[] apiDlls = [
                    "./obj/artifacts/bin/LibreLancer.ContentEdit/release/LibreLancer.ContentEdit.dll"
                ];
                Dotnet.BuildRelease("./src/Editor/LibreLancer.ContentEdit/LibreLancer.ContentEdit.csproj", "./obj/artifacts");

                DocumentationBuilder.BuildDocs("./docs/", "./bin/docs/", VersionString, apiDlls);
            });
            Target("BuildSdk", DependsOn("GenerateVersion", "BuildDocumentation", "BuildNatives", "ShaderDependencies"), async () =>
            {
                if(withWin32)
                    await FullBuild("win-x86", true);
                if(IsWindows || withWin64)
                    await FullBuild("win-x64", true);
                if(!IsWindows)
                    await FullBuild(GetLinuxRid(), true);
            });
            Target("Test", DependsOn("GenerateVersion", "ShaderDependencies"), () =>
            {
                Dotnet.Test("./src/LibreLancer.Tests/LibreLancer.Tests.csproj", "./obj/artifacts");
                Console.WriteLine("Testing compile of editor scripts");
                var files = Directory.GetFiles("./src/Editor/LancerEdit/editorscripts", "*.cs-script").Select(Quote);
                var args = $"--test-compile {string.Join(' ', files)}";
                Dotnet.Run("./src/Editor/lleditscript/lleditscript.csproj", "./obj/artifacts", args);
            });

            static void TarZstdDirectory(string file, string dir)
            {
                using var output = File.Create(file);
                using var compressed = new ZstdSharp.CompressionStream(output, 6);
                using var tar = new TarWriter(compressed, TarEntryFormat.Pax, leaveOpen: true);

                void AddEntry(string sourcePath, string archivePath)
                {
                    var attributes = File.GetAttributes(sourcePath);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException($"Releasepaket enthält einen Link: {sourcePath}");
                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        var directoryEntry = new PaxTarEntry(TarEntryType.Directory, archivePath)
                        {
                            Mode = GetArchiveMode(sourcePath, directory: true)
                        };
                        tar.WriteEntry(directoryEntry);
                        foreach (var child in Directory.EnumerateFileSystemEntries(sourcePath)
                                     .OrderBy(Path.GetFileName, StringComparer.Ordinal))
                            AddEntry(child, archivePath + "/" + Path.GetFileName(child));
                        return;
                    }

                    var fileEntry = new PaxTarEntry(TarEntryType.RegularFile, archivePath)
                    {
                        Mode = GetArchiveMode(sourcePath, directory: false),
                        DataStream = File.OpenRead(sourcePath)
                    };
                    using (fileEntry.DataStream)
                        tar.WriteEntry(fileEntry);
                }

                static UnixFileMode GetArchiveMode(string path, bool directory)
                {
                    if (!OperatingSystem.IsWindows())
                        return File.GetUnixFileMode(path);
                    return directory
                        ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                        : UnixFileMode.UserRead | UnixFileMode.UserWrite;
                }

                var topLevel = Directory.EnumerateFileSystemEntries(dir).ToArray();
                if (topLevel.Length != 1 || (File.GetAttributes(topLevel[0]) & FileAttributes.Directory) == 0)
                    throw new InvalidDataException("Clientrelease muss genau einen Stammordner enthalten.");
                AddEntry(topLevel[0], Path.GetFileName(topLevel[0]));
            }

            Target("BuildAndTest", DependsOn("BuildAll", "Test"));

            Target("LinuxDaily", DependsOn("BuildEngine", "BuildSdk", "Test"), async () =>
            {
                RmDir("packaging/packages/a");
                RmDir("packaging/packages/b");
                Directory.CreateDirectory("packaging/packages/a");
                Directory.CreateDirectory("packaging/packages/b");
                var lastCommit = Git.ShaTip(".");
                Console.WriteLine("Packaging Linux");
                string engineNamePrefix = "librelancer-" + (versionSetting == "git"
                    ? lastCommit.Substring(0, 7)
                    : versionSetting);
                string sdkNamePrefix = "librelancer-" + (versionSetting == "git"
                    ? lastCommit.Substring(0, 7)
                    : versionSetting);
                //Engine
                var name = $"{engineNamePrefix}-ubuntu-amd64";
                var linuxEngine = Task.Run(() =>
                {
                    CopyDirContents("bin/librelancer-" + GetLinuxRid(), "packaging/packages/a/" + name, true);
                    TarZstdDirectory("packaging/packages/librelancer-daily-ubuntu-amd64.tar.zst", "packaging/packages/a");
                    RmDir("packaging/packages/a");
                });
                //Sdk
                name = $"{sdkNamePrefix}-ubuntu-amd64";
                var linuxSdk = Task.Run(() =>
                {
                    CopyDirContents("bin/librelancer-sdk-" + GetLinuxRid(), "packaging/packages/b/" + name, true);
                    TarZstdDirectory("packaging/packages/librelancer-sdk-daily-ubuntu-amd64.tar.zst",
                        "packaging/packages/b");
                    RmDir("packaging/packages/b");
                });
                await linuxEngine;
                await linuxSdk;
                if (withWin64)
                {
                    Console.WriteLine("Packaging win64");
                    RmDir("packaging/packages/c");
                    RmDir("packaging/packages/d");
                    Directory.CreateDirectory("packaging/packages/c");
                    Directory.CreateDirectory("packaging/packages/d");
                    //Engine
                    name = $"{engineNamePrefix}-win-x64";
                    var winEngine = Task.Run(() =>
                    {
                        CopyDirContents("bin/librelancer-win-x64", "packaging/packages/c/" + name, true);
                        TarZstdDirectory("packaging/packages/librelancer-daily-win64.tar.zst", "packaging/packages/c");
                        RmDir("packaging/packages/c");
                    });
                    //Sdk
                    name = $"{sdkNamePrefix}-win-x64";
                    var winSdk = Task.Run(() =>
                    {
                        CopyDirContents("bin/librelancer-sdk-win-x64", "packaging/packages/d/" + name, true);
                        TarZstdDirectory("packaging/packages/librelancer-sdk-daily-win64.tar.zst", "packaging/packages/d");
                        RmDir("packaging/packages/d");
                    });
                    await winEngine;
                    await winSdk;
                }
                //Timestamp
                var unixTime = (long)((Invoked - new DateTime(1970, 1, 1, 0, 0, 0)).TotalSeconds);
                var manifest = new JsonUpdates();
                manifest.Builds["linux-x64"] =
                    new("https://librelancer.net/builds/librelancer-sdk-daily-ubuntu-amd64.tar.gz", unixTime);
                manifest.Builds["win-x64"] =
                    new("https://librelancer.net/builds/librelancer-sdk-daily-win64.zip", unixTime);
                File.WriteAllBytes("packaging/packages/daily.json", JsonSerializer.SerializeToUtf8Bytes(manifest));
                File.WriteAllText("packaging/packages/windows-timestamp.txt", unixTime.ToString());
            });
        }
    }
    class JsonUpdates
    {
        public record Build(string URL, long Timestamp);
        public Dictionary<string, Build> Builds { get; set; } = new Dictionary<string, Build>();
    }
}
