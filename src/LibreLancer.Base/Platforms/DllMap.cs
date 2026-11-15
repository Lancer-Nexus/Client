// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace LibreLancer.Platforms;

//Emulate mono's DllImport behaviour on Linux
internal static class DllMap
{
    private static Dictionary<string, string> libs = new Dictionary<string, string>();

    public static void Register(Assembly assembly)
    {
        lock (libs)
        {
            var xmlPath = assembly.Location + ".config";

            if (File.Exists(xmlPath))
            {
                foreach (var el in XElement.Load(xmlPath).Elements("dllmap"))
                {
                    var targetOs = el.Attribute("os")?.Value;
                    if (!string.IsNullOrWhiteSpace(targetOs))
                    {
                        var currentOs = RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                            ? "osx"
                            : RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
                                ? "linux"
                                : RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                                    ? "windows"
                                    : string.Empty;
                        if (currentOs.Length == 0 ||
                            !targetOs.Contains(currentOs, StringComparison.OrdinalIgnoreCase))
                            continue;
                    }

                    var oldLib = el.Attribute("dll")?.Value;
                    var newLib = el.Attribute("target")?.Value;

                    if (string.IsNullOrWhiteSpace(oldLib) || string.IsNullOrWhiteSpace(newLib))
                        continue;

                    libs[oldLib] = newLib;
                }
            }
        }

        NativeLibrary.SetDllImportResolver(assembly, MapAndLoad);
    }

    private static IntPtr MapAndLoad(string libraryName, Assembly assembly,
        DllImportSearchPath? dllImportSearchPath)
    {
        string? mappedName = null;

        lock (libs)
        {
            mappedName = libs.TryGetValue(libraryName, out mappedName) ? mappedName : libraryName;
        }

        // Prefer the SDL3 runtime shipped with the client. Linux packages put
        // x64 beside the apphost; Windows packages put it beside the managed
        // assemblies under lib/x64. Keep the platform loader fallback for
        // development layouts that do not contain a bundled runtime.
        if (libraryName == "SDL3" && (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ||
                                      RuntimeInformation.IsOSPlatform(OSPlatform.Windows)))
        {
            var nativeName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? "SDL3.dll"
                : "libSDL3.so.0";
            var appNativePath = Path.Combine(AppContext.BaseDirectory, "x64", nativeName);
            if (File.Exists(appNativePath))
                return NativeLibrary.Load(appNativePath);

            var assemblyDirectory = Path.GetDirectoryName(assembly.Location);
            if (!string.IsNullOrEmpty(assemblyDirectory))
            {
                var assemblyNativePath = Path.Combine(assemblyDirectory, "x64", nativeName);
                if (File.Exists(assemblyNativePath))
                    return NativeLibrary.Load(assemblyNativePath);
            }
        }

        return NativeLibrary.Load(mappedName, assembly, dllImportSearchPath);
    }
}
