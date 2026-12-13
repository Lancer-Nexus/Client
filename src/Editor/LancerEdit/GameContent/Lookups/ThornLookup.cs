using System.Collections.Generic;
using System.Linq;
using LancerEdit;
using LibreLancer.Data.IO;

namespace LancerEdit.GameContent.Lookups;

public class ThornLookup : ObjectLookup<string>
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

    private static string[] GetScripts(GameDataContext gd)
    {
        var dataPath = gd.GameData.Items.Ini.Freelancer.DataPath;

        return GetFilesRecursive(gd.GameData.VFS, dataPath)
            .Where(x => x.EndsWith(".thn", System.StringComparison.OrdinalIgnoreCase))
            .Select(x => x[dataPath.Length..])
            .Order()
            .ToArray();
    }

    public ThornLookup(GameDataContext gd) : base(GetScripts(gd))
    {
    }
}
