using System;
using System.Collections.Generic;
using System.Linq;
using LancerEdit;
using LibreLancer.Data.Ini;
using LibreLancer.Data.IO;
using LibreLancer.Data.Schema.Missions;

namespace LancerEdit.GameContent.Lookups;

public class RtcLookup : ObjectLookup<string>
{
    public string[] Scripts => Options;

    private static IEnumerable<string> GetFilesRecursive(FileSystem vfs, string directory)
    {
        foreach (var file in vfs.GetFiles(directory))
            yield return directory + file;

        foreach (var subdirectory in vfs.GetDirectories(directory))
        {
            foreach (var file in GetFilesRecursive(vfs, directory + subdirectory + "\\"))
                yield return file;
        }
    }

    private static bool IsRtc(string path, FileSystem vfs)
    {
        try
        {
            var sections = IniFile.ParseFile(path, vfs);
            return sections.Any(x => x.Name.Equals("StoryEncounter", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string[] GetRtcs(GameDataContext gd)
    {
        var dataPath = gd.GameData.Items.Ini.Freelancer.DataPath;
        var missionsPath = dataPath + "MISSIONS\\";
        var vfs = gd.GameData.VFS;

        return GetFilesRecursive(vfs, missionsPath)
            .Where(x => x.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
            .Where(x => IsRtc(x, vfs))
            .Select(x => x[dataPath.Length..])
            .Order()
            .ToArray();
    }

    public RtcLookup(GameDataContext gd) : base(GetRtcs(gd))
    {
    }
}
