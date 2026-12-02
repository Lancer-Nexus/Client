using System;
using System.IO;
using System.Linq;
using LibreLancer;
using LibreLancer.Data.IO;

namespace lancer;

internal static class SDL3DirectoryEnumerationSmoke
{
    public static int Run(bool expectSdl3)
    {
        var root = Path.Combine(Path.GetTempPath(), "lancer-sdl-directory-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "DirA"));
            Directory.CreateDirectory(Path.Combine(root, "Empty"));
            File.WriteAllText(Path.Combine(root, "Root.TXT"), "root");
            File.WriteAllText(Path.Combine(root, "DirA", "Inner.INI"), "nested");

            AssertSequence(["DirA", "Empty", "Root.TXT"], SDLIOStream.GetDirectoryEntries(root), "root entries");
            AssertSequence(["Root.TXT"], SDLIOStream.GetFiles(root), "root files");
            AssertSequence(["DirA", "Empty"], SDLIOStream.GetDirectories(root), "root directories");
            var empty = Path.Combine(root, "Empty");
            AssertSequence([], SDLIOStream.GetDirectoryEntries(empty), "empty entries");
            AssertSequence([], SDLIOStream.GetFiles(empty), "empty files");
            AssertSequence([], SDLIOStream.GetDirectories(empty), "empty directories");

            var vfs = FileSystem.FromPath(root, fastInit: true);
            if (!vfs.FileExists("dIrA/iNnEr.iNi"))
                throw new InvalidOperationException("Case-insensitive VFS lookup did not resolve the nested file.");
            AssertSequence(["Inner.INI"], vfs.GetFiles("dIrA"), "case-insensitive nested files");
            AssertSequence([], vfs.GetFiles("empty"), "case-insensitive empty-directory files");
            AssertSequence([], vfs.GetDirectories("EMPTY"), "case-insensitive empty-directory children");

            using var stream = SDLIOStream.OpenRead(Path.Combine(root, "Root.TXT"));
            var usesSdl3 = stream is SDLIOStream;
            if (usesSdl3 != expectSdl3)
            {
                var backend = usesSdl3 ? "SDL3" : ".NET";
                var expected = expectSdl3 ? "SDL3" : ".NET";
                throw new InvalidOperationException($"Expected the {expected} path but selected {backend}.");
            }

            Console.WriteLine($"Directory enumeration passed via {(usesSdl3 ? "SDL3" : ".NET fallback")}: " +
                              "mixed entries, empty directory, file/directory classification, and " +
                              "case-insensitive VFS lookup.");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Directory enumeration smoke failed: {exception}");
            return 1;
        }
        finally
        {
            try
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"Could not remove directory smoke fixture: {exception.Message}");
            }
        }
    }

    private static void AssertSequence(string[] expected, string[] actual, string description)
    {
        var sorted = actual.Order(StringComparer.Ordinal).ToArray();
        if (!expected.SequenceEqual(sorted, StringComparer.Ordinal))
        {
            throw new InvalidOperationException($"Unexpected {description}: " +
                $"expected [{string.Join(", ", expected)}], got [{string.Join(", ", sorted)}].");
        }
    }
}
