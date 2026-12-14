// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LibreLancer;

namespace LibreLancer.Data.IO;

public class FileSystem
{
    public List<IFileProvider> FileProviders;

    public FileSystem()
    {
        FileProviders = [];
    }

    private static readonly char[] seps = ['/', '\\'];
    public string RemovePathComponent(string path)
    {
        var idx = path.LastIndexOfAny(seps);
        return idx == -1
            ? ""
            : path.Substring(0, idx + 1);
    }

    public FileSystem(params IFileProvider[] providers)
    {
        FileProviders = [..providers];
    }

    public static FileSystem FromPath(string folder, bool fastInit = false)
    {
        if (SDLIOStream.DirectoryExists(folder))
        {
            return fastInit
                ? new FileSystem(new SysFolderQuickInit(folder))
                : new FileSystem(new SysFolder(folder));
        }

        if (!SDLIOStream.FileExists(folder))
        {
            throw new DirectoryNotFoundException(folder);
        }

        using var stream = SDLIOStream.OpenRead(folder);

        if (ZipFileSystem.IsZip(stream))
        {
            return new FileSystem(new ZipFileSystem(folder));
        }

        if (LrpkFileSystem.IsLrpk(stream))
        {
            return new FileSystem(new LrpkFileSystem(folder));
        }

        throw new DirectoryNotFoundException(folder);
    }

    public Stream Open(string filename)
    {
        for (int i = FileProviders.Count - 1; i >= 0; i--)
        {
            if (FileProviders[i] is IOverlayFileProvider overlay &&
                overlay.TryResolveOverlayFile(filename, out var overlayExists))
            {
                if (!overlayExists)
                    throw new FileNotFoundException(filename);
                return FileProviders[i].Open(filename) ?? throw new FileNotFoundException(filename);
            }
            Stream? stream = FileProviders[i].Open(filename);
            if (stream != null)
            {
                return stream;
            }
        }

        throw new FileNotFoundException(filename);
    }

    public void Refresh()
    {
        foreach (var f in FileProviders)
        {
            f.Refresh();
        }
    }

    public string ReadAllText(string filename)
    {
        using var stream = Open(filename);
        return new StreamReader(stream).ReadToEnd();
    }

    public byte[] ReadAllBytes(string filename)
    {
        using var stream = Open(filename);
        var mem = new MemoryStream();
        stream.CopyTo(mem);
        return mem.ToArray();
    }

    public string[] GetFiles(string path)
    {
        HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);
        for (int i = FileProviders.Count - 1; i >= 0; i--)
        {
            foreach (var f in FileProviders[i].GetFiles(path))
            {
                files.Add(f);
            }
        }

        return files.Where(file => FileExists(JoinVfsPath(path, file))).ToArray();
    }

    public string[] GetDirectories(string path)
    {
        var dirs = GetDirectoriesRaw(path);
        var visible = new List<string>();
        foreach (var directory in dirs)
        {
            var candidate = JoinVfsPath(path, directory);
            var affectedByTombstone = FileProviders.OfType<IOverlayFileProvider>()
                .Any(x => x.HasTombstonesUnder(candidate));
            if (!affectedByTombstone ||
                HasVisibleFiles(candidate, new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
                visible.Add(directory);
        }
        return visible.ToArray();
    }

    private HashSet<string> GetDirectoriesRaw(string path)
    {
        HashSet<string> dirs = new(StringComparer.OrdinalIgnoreCase);
        for (int i = FileProviders.Count - 1; i >= 0; i--)
        {
            foreach (var f in FileProviders[i].GetDirectories(path))
            {
                dirs.Add(f);
            }
        }

        return dirs;
    }

    private bool HasVisibleFiles(string path, HashSet<string> visited)
    {
        if (!visited.Add(path)) return false;
        if (GetFiles(path).Length != 0) return true;
        foreach (var directory in GetDirectoriesRaw(path))
            if (HasVisibleFiles(JoinVfsPath(path, directory), visited)) return true;
        return false;
    }

    private static string JoinVfsPath(string directory, string name) =>
        string.IsNullOrEmpty(directory) || directory is "/" or "\\"
            ? name
            : directory.TrimEnd('/', '\\') + "/" + name;

    public string? GetBackingFileName(string path)
    {
        for (int i = FileProviders.Count - 1; i >= 0; i--)
        {
            if (FileProviders[i] is IOverlayFileProvider overlay &&
                overlay.TryResolveOverlayFile(path, out _))
                return null;
            if (FileProviders[i].GetBackingFileName(path, out var fname))
            {
                return fname;
            }
        }

        return null;
    }

    public bool FileExists(string? filename)
    {
        if (string.IsNullOrEmpty(filename))
        {
            return false;
        }

        for (int i = FileProviders.Count - 1; i >= 0; i--)
        {
            if (FileProviders[i] is IOverlayFileProvider overlay &&
                overlay.TryResolveOverlayFile(filename, out var overlayExists))
                return overlayExists;
            if (FileProviders[i].FileExists(filename))
            {
                return true;
            }
        }
        return false;
    }
}

public interface IFileProvider
{
    Stream? Open(string filename);
    bool FileExists(string filename);
    bool GetBackingFileName(string path, out string? fileName);
    IEnumerable<string> GetFiles(string path);
    IEnumerable<string> GetDirectories(string path);
    void Refresh();
}

/// <summary>Reports files and tombstones that shadow lower-priority VFS providers.</summary>
public interface IOverlayFileProvider : IFileProvider
{
    bool HasTombstonesUnder(string directory);
    bool TryResolveOverlayFile(string filename, out bool exists);
}

/// <summary>
/// Case-insensitive implementation of IFileProvider that does not cache directories on case-sensitive systems
/// Use when you only want to open a couple of files
/// </summary>
public sealed class SysFolderQuickInit : IFileProvider
{
    private bool caseSensitive;
    private string baseFolder;

    public SysFolderQuickInit(string path)
    {
        caseSensitive = Platform.IsDirCaseSensitive(path);
        baseFolder = path;
    }

    public Stream? Open(string filename)
    {
        string? fname = Resolve(filename);
        return fname != null ? SDLIOStream.OpenRead(fname) : null;
    }

    public IEnumerable<string> GetDirectories(string path)
    {
        var directory = Resolve(path);
        if (directory == null)
        {
            return Array.Empty<string>();
        }

        return SDLIOStream.GetDirectories(directory);
    }

    public void Refresh()
    {
        //No-op
    }

    public bool FileExists(string filename) => Resolve(filename) != null;

    public bool GetBackingFileName(string path, out string? fileName)
    {
        fileName = Resolve(path);
        return fileName != null;
    }

    public IEnumerable<string> GetFiles(string path)
    {
        var directory = Resolve(path);
        return directory == null ? [] : SDLIOStream.GetFiles(directory);

    }

    private string? Resolve(string filename)
    {
        if (caseSensitive)
        {
            var ogPath = Path.Combine(baseFolder, filename.Replace('\\', Path.DirectorySeparatorChar));
            if (SDLIOStream.FileExists(ogPath))
            {
                return ogPath;
            }

            var split = filename.Split('\\', '/');
            var builder = new StringBuilder(baseFolder.Length + filename.Length);
            builder.Append(baseFolder);
            builder.Append(Path.DirectorySeparatorChar);
            //Directories
            for (int i = 0; i < split.Length - 1; i++)
            {
                var curr = builder.ToString();
                if (SDLIOStream.DirectoryExists(Path.Combine(curr, split[i])))
                {
                    builder.Append(split[i]).Append(Path.DirectorySeparatorChar);
                }
                else
                {
                    bool found = false;
                    var s = split[i].ToLowerInvariant();
                    foreach (var dir in SDLIOStream.GetDirectories(curr))
                    {
                        var nm = Path.GetFileNameWithoutExtension(dir);

                        if (!nm.Equals(s, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        found = true;
                        builder.Append(nm).Append(Path.DirectorySeparatorChar);
                        break;
                    }

                    if (!found)
                    {
                        return null;
                    }
                }
            }
            //Find if it is a directory
            var finaldir = builder.ToString();
            if (SDLIOStream.DirectoryExists(Path.Combine(finaldir, split[split.Length - 1])))
            {
                return builder.Append(split[split.Length - 1]).ToString();
            }

            foreach (var dir in SDLIOStream.GetDirectories(finaldir))
            {
                var nm = Path.GetFileNameWithoutExtension(dir);
                if (nm.Equals(split[split.Length - 1], StringComparison.OrdinalIgnoreCase))
                {
                    return Path.Combine(finaldir, nm);
                }
            }
            //Find file
            if (SDLIOStream.FileExists(Path.Combine(finaldir, split[split.Length - 1])))
            {
                return builder.Append(split[split.Length - 1]).ToString();
            }

            var toFind = split[split.Length - 1].ToLowerInvariant();
            foreach (var file in SDLIOStream.GetFiles(finaldir))
            {
                var fn = file.ToLowerInvariant();
                if (fn == toFind)
                {
                    return builder.Append(file).ToString();
                }
            }
            //File not found
            return null;
        }

        var path = Path.Combine(baseFolder, filename.Replace('\\', Path.DirectorySeparatorChar));
        if (SDLIOStream.FileExists(path))
        {
            return path;
        }

        return SDLIOStream.DirectoryExists(path) ? path : null;
    }
}

/// <summary>Maps Freelancer DATA-relative VFS paths to packaged override files.</summary>
public sealed class FreelancerDataOverlayFileProvider : IFileProvider
{
    private static readonly string[] prefixes = ["EXE/../data/", "../data/", "data/", "DATA/"];
    private readonly SysFolderQuickInit files;

    public FreelancerDataOverlayFileProvider(string dataDirectory)
    {
        files = new SysFolderQuickInit(dataDirectory);
    }

    private static string? Map(string path)
    {
        var normalized = path.Replace('\\', '/');
        foreach (var prefix in prefixes)
        {
            if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return normalized[prefix.Length..];
        }
        return null;
    }

    public Stream? Open(string filename)
    {
        var mapped = Map(filename);
        return mapped is null ? null : files.Open(mapped);
    }

    public bool FileExists(string filename)
    {
        var mapped = Map(filename);
        return mapped is not null && files.FileExists(mapped);
    }

    public bool GetBackingFileName(string path, out string? fileName)
    {
        var mapped = Map(path);
        if (mapped is not null)
            return files.GetBackingFileName(mapped, out fileName);
        fileName = null;
        return false;
    }

    public IEnumerable<string> GetFiles(string path)
    {
        var mapped = Map(path.TrimEnd('\\', '/') + "/");
        return mapped is null ? Array.Empty<string>() : files.GetFiles(mapped);
    }

    public IEnumerable<string> GetDirectories(string path)
    {
        var mapped = Map(path.TrimEnd('\\', '/') + "/");
        return mapped is null ? Array.Empty<string>() : files.GetDirectories(mapped);
    }

    public void Refresh() => files.Refresh();
}

/// <summary>
/// Case-insensitive implementation of IFileProvider
/// </summary>
public sealed class SysFolder : BaseFileSystemProvider
{
    private bool caseSensitive;
    private string baseFolder;
    private readonly SysFolderQuickInit fallback;

    public SysFolder(string path)
    {
        caseSensitive = Platform.IsDirCaseSensitive(path);
        baseFolder = path;
        fallback = new SysFolderQuickInit(path);
        Refresh();
    }

    public override void Refresh()
    {
        if(caseSensitive) {
            Root = WalkDir(baseFolder, null);
            Root.Name = "";
        }
    }

    private class SysFile : VfsFile
    {
        public string FullPath;
        public SysFile(string path, string name)
        {
            Name = name;
            FullPath = path;
        }
        public override Stream OpenRead() => SDLIOStream.OpenRead(FullPath);
        public override string GetBackingFilename() => FullPath;
    }

    public override IEnumerable<string> GetFiles(string path)
    {
        var fullPath = Path.Combine(baseFolder, path.Replace('\\', Path.DirectorySeparatorChar));
        if (caseSensitive && SDLIOStream.DirectoryExists(fullPath))
        {
            return SDLIOStream.GetFiles(fullPath)
                .Union(base.GetFiles(path), StringComparer.OrdinalIgnoreCase)!;
        }
        return (SDLIOStream.DirectoryExists(fullPath) ? SDLIOStream.GetFiles(fullPath) : base.GetFiles(path))!;
    }

    public override IEnumerable<string> GetDirectories(string path)
    {
        var fullPath = Path.Combine(baseFolder, path.Replace('\\', Path.DirectorySeparatorChar));
        if (caseSensitive && SDLIOStream.DirectoryExists(fullPath))
        {
            return SDLIOStream.GetDirectories(fullPath)
                .Union(base.GetDirectories(path), StringComparer.OrdinalIgnoreCase)!;
        }
        return (SDLIOStream.DirectoryExists(fullPath)
            ? SDLIOStream.GetDirectories(fullPath)
            : base.GetDirectories(path))!;
    }

    public override bool GetBackingFileName(string path, out string? fileName)
    {
        var fullPath = Path.Combine(baseFolder, path.Replace('\\', Path.DirectorySeparatorChar));
        if (SDLIOStream.FileExists(fullPath) || SDLIOStream.DirectoryExists(fullPath))
        {
            fileName = fullPath;
            return true;
        }

        if(caseSensitive)
        {
            return base.GetBackingFileName(path, out fileName);
        }

        fileName = null;
        return false;
    }

    protected override bool GetDirectoryBackingPath(VfsDirectory dir, out string fileName)
    {
        fileName = Path.Combine(baseFolder, GetDirectoryPath(dir));
        return true;
    }

    private VfsDirectory WalkDir(string dir, VfsDirectory? parent, bool recurse = true)
    {
        var d = new VfsDirectory() { Name = Path.GetFileName(dir), Parent = parent };
        WalkDirContents(dir, d, recurse);
        return d;
    }

    private void WalkDirContents(string dir, VfsDirectory d, bool recurse)
    {
        foreach (var f in SDLIOStream.GetFiles(dir))
            d.Items[f] = new SysFile(Path.Combine(dir, f), f);

        if (recurse)
        {
            foreach (var name in SDLIOStream.GetDirectories(dir))
            {
                var fullPath = Path.Combine(dir, name);
                var childRecurse = !File.GetAttributes(fullPath).HasFlag(FileAttributes.ReparsePoint);
                if (d.Items.TryGetValue(name, out var existing) && existing is VfsDirectory existingDirectory)
                {
                    WalkDirContents(fullPath, existingDirectory, childRecurse);
                }
                else
                {
                    d.Items[name] = WalkDir(fullPath, d, childRecurse);
                }
            }
        }
    }

    public override bool FileExists(string filename)
    {
        var path = Path.Combine(baseFolder, filename.Replace('\\', Path.DirectorySeparatorChar));
        if (SDLIOStream.FileExists(path))
        {
            return true;
        }

        return (caseSensitive && base.FileExists(filename)) || fallback.FileExists(filename);
    }


    public override Stream? Open(string filename)
    {
        var path = Path.Combine(baseFolder, filename.Replace('\\', Path.DirectorySeparatorChar));
        if (SDLIOStream.FileExists(path))
        {
            return SDLIOStream.OpenRead(path);
        }

        return (caseSensitive ? base.Open(filename) : null) ?? fallback.Open(filename);
    }
}
