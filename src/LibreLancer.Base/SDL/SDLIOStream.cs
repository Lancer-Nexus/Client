// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace LibreLancer;

// Focused declarations for SDL_iostream.h, which is outside the active generated bindings.
internal static unsafe partial class SDL3
{
    internal enum SDL_IOWhence { SDL_IO_SEEK_SET, SDL_IO_SEEK_CUR, SDL_IO_SEEK_END }

    [LibraryImport(nativeLibName, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial IntPtr SDL_IOFromFile(string file, string mode);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int SDL_CloseIO(IntPtr context);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial long SDL_GetIOSize(IntPtr context);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial long SDL_SeekIO(IntPtr context, long offset, SDL_IOWhence whence);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial long SDL_TellIO(IntPtr context);

    [LibraryImport(nativeLibName)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial UIntPtr SDL_ReadIO(IntPtr context, IntPtr ptr, UIntPtr size);

    [LibraryImport(nativeLibName, EntryPoint = "SDL_WriteIO")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial UIntPtr SDL_WriteIOStream(IntPtr context, IntPtr ptr, UIntPtr size);

    [LibraryImport(nativeLibName, EntryPoint = "SDL_FlushIO")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial SDLBool SDL_FlushIOStream(IntPtr context);
}

/// <summary>Read-only managed stream backed by an SDL3 IOStream.</summary>
public sealed unsafe class SDLIOStream : Stream
{
    private sealed class DirectoryEnumeration
    {
        public List<string> Entries { get; } = [];
        public Exception? CallbackError { get; set; }
    }

    private static readonly SDL3.SDL_EnumerateDirectoryCallback directoryCallback = CollectDirectoryEntry;

    private static SDL3.SDL_EnumerationResult CollectDirectoryEntry(IntPtr userdata, byte* dirname, byte* fname)
    {
        var enumeration = (DirectoryEnumeration?)GCHandle.FromIntPtr(userdata).Target;
        if (enumeration == null)
            return SDL3.SDL_EnumerationResult.SDL_ENUM_FAILURE;
        try
        {
            var name = Marshal.PtrToStringUTF8((IntPtr)fname);
            if (!string.IsNullOrEmpty(name) && name is not ("." or ".."))
                enumeration.Entries.Add(name);
            return SDL3.SDL_EnumerationResult.SDL_ENUM_CONTINUE;
        }
        catch (Exception exception)
        {
            enumeration.CallbackError = exception;
            return SDL3.SDL_EnumerationResult.SDL_ENUM_FAILURE;
        }
    }

    private IntPtr handle;
    private readonly FileAccess access;

    private SDLIOStream(IntPtr handle, FileAccess access)
    {
        this.handle = handle;
        this.access = access;
    }

    /// <summary>
    /// Opens a file through SDL3 when available, preserving the normal file stream
    /// fallback for tools and deployments that do not load SDL3.
    /// </summary>
    public static Stream OpenRead(string path)
    {
        if (SDL3.Supported)
        {
            var io = SDL3.SDL_IOFromFile(path, "rb");
            if (io != IntPtr.Zero)
                return new SDLIOStream(io, FileAccess.Read);
        }

        return File.OpenRead(path);
    }

    /// <summary>
    /// Creates or truncates a file through SDL3 when available, preserving the
    /// normal file stream fallback for tools and deployments without SDL3.
    /// </summary>
    public static Stream OpenWrite(string path)
    {
        if (SDL3.Supported)
        {
            var io = SDL3.SDL_IOFromFile(path, "wb");
            if (io != IntPtr.Zero)
                return new SDLIOStream(io, FileAccess.Write);
        }

        return File.Create(path);
    }

    public static byte[] ReadAllBytes(string path)
    {
        using var stream = OpenRead(path);
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }

    public static string ReadAllText(string path)
        => ReadAllText(path, Encoding.UTF8);

    public static string ReadAllText(string path, Encoding encoding)
    {
        using var stream = OpenRead(path);
        using var reader = new StreamReader(stream, encoding, true);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Checks for a file through SDL3 when available, preserving the normal
    /// filesystem fallback for tools and deployments without SDL3.
    /// </summary>
    public static bool FileExists(string path)
    {
        if (SDL3.Supported)
        {
            try
            {
                if (SDL3.SDL_GetPathInfo(path, out var info))
                    return info.type == SDL3.SDL_PathType.SDL_PATHTYPE_FILE;
            }
            catch (EntryPointNotFoundException)
            {
                // Fall back for older SDL3 runtimes without filesystem metadata APIs.
            }
        }
        return File.Exists(path);
    }

    public static bool DirectoryExists(string path)
    {
        if (SDL3.Supported)
        {
            try
            {
                if (SDL3.SDL_GetPathInfo(path, out var info))
                    return info.type == SDL3.SDL_PathType.SDL_PATHTYPE_DIRECTORY;
            }
            catch (EntryPointNotFoundException)
            {
                // Fall back for older SDL3 runtimes without filesystem metadata APIs.
            }
        }
        return Directory.Exists(path);
    }

    public static void CreateDirectory(string path)
    {
        if (SDL3.Supported)
        {
            try
            {
                if (SDL3.SDL_CreateDirectory(path))
                    return;
            }
            catch (EntryPointNotFoundException)
            {
                // Fall back for older SDL3 runtimes without filesystem mutation APIs.
            }
        }
        Directory.CreateDirectory(path);
    }

    public static void RemovePath(string path)
    {
        if (SDL3.Supported)
        {
            try
            {
                if (SDL3.SDL_RemovePath(path))
                    return;
            }
            catch (EntryPointNotFoundException)
            {
                // Fall back for older SDL3 runtimes without filesystem mutation APIs.
            }
        }
        File.Delete(path);
    }

    /// <summary>Enumerates one directory through SDL3, with a .NET fallback.</summary>
    public static string[] GetDirectoryEntries(string path)
    {
        if (SDL3.Supported)
        {
            var enumeration = new DirectoryEnumeration();
            var handle = GCHandle.Alloc(enumeration);
            try
            {
                var callback = Marshal.GetFunctionPointerForDelegate(directoryCallback);
                var succeeded = SDL3.SDL_EnumerateDirectory(path, callback, GCHandle.ToIntPtr(handle));
                if (enumeration.CallbackError != null)
                    throw new IOException($"SDL3 directory enumeration failed for '{path}'.",
                        enumeration.CallbackError);
                if (succeeded)
                    return enumeration.Entries.ToArray();
            }
            catch (EntryPointNotFoundException)
            {
                // Fall back for older SDL3 runtimes without directory enumeration.
            }
            finally
            {
                handle.Free();
            }
        }

        return Directory.EnumerateFileSystemEntries(path).Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name)).Select(name => name!).ToArray();
    }

    public static string[] GetFiles(string directory)
    {
        return GetDirectoryEntries(directory)
            .Where(name => FileExists(Path.Combine(directory, name))).ToArray();
    }

    public static string[] GetDirectories(string directory)
    {
        return GetDirectoryEntries(directory)
            .Where(name => DirectoryExists(Path.Combine(directory, name))).ToArray();
    }

    public static void WriteAllBytes(string path, ReadOnlySpan<byte> contents)
    {
        using var stream = OpenWrite(path);
        stream.Write(contents);
    }

    public static void WriteAllText(string path, string contents)
    {
        using var stream = OpenWrite(path);
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(contents);
    }

    private IntPtr Handle => handle != IntPtr.Zero
        ? handle
        : throw new ObjectDisposedException(nameof(SDLIOStream));

    public override bool CanRead => handle != IntPtr.Zero && (access & FileAccess.Read) != 0;
    public override bool CanSeek => handle != IntPtr.Zero;
    public override bool CanWrite => handle != IntPtr.Zero && (access & FileAccess.Write) != 0;

    public override long Length
    {
        get
        {
            var length = SDL3.SDL_GetIOSize(Handle);
            if (length < 0) throw new IOException("SDL3 could not determine the IOStream length.");
            return length;
        }
    }

    public override long Position
    {
        get
        {
            var position = SDL3.SDL_TellIO(Handle);
            if (position < 0) throw new IOException("SDL3 could not determine the IOStream position.");
            return position;
        }
        set => Seek(value, SeekOrigin.Begin);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (offset > buffer.Length - count) throw new ArgumentException("Invalid buffer range.");
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        if (!CanRead) throw new NotSupportedException("This SDL IOStream is not readable.");
        fixed (byte* ptr = buffer)
        {
            var read = SDL3.SDL_ReadIO(Handle, (IntPtr)ptr, (UIntPtr)buffer.Length).ToUInt64();
            if (read > (ulong)buffer.Length) throw new IOException("SDL3 returned an invalid read length.");
            return (int)read;
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        var whence = origin switch
        {
            SeekOrigin.Begin => SDL3.SDL_IOWhence.SDL_IO_SEEK_SET,
            SeekOrigin.Current => SDL3.SDL_IOWhence.SDL_IO_SEEK_CUR,
            SeekOrigin.End => SDL3.SDL_IOWhence.SDL_IO_SEEK_END,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };
        var position = SDL3.SDL_SeekIO(Handle, offset, whence);
        if (position < 0) throw new IOException("SDL3 could not seek the IOStream.");
        return position;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (offset > buffer.Length - count) throw new ArgumentException("Invalid buffer range.");
        Write(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (!CanWrite) throw new NotSupportedException("This SDL IOStream is not writable.");
        fixed (byte* ptr = buffer)
        {
            var written = 0;
            while (written < buffer.Length)
            {
                var remaining = (UIntPtr)(uint)(buffer.Length - written);
                var count = SDL3.SDL_WriteIOStream(Handle, (IntPtr)(ptr + written), remaining).ToUInt64();
                if (count == 0 || count > (ulong)(buffer.Length - written))
                    throw new IOException("SDL3 could not write the complete IOStream buffer.");
                written += (int)count;
            }
        }
    }

    public override void Flush()
    {
        if (CanWrite && !SDL3.SDL_FlushIOStream(Handle))
            throw new IOException("SDL3 could not flush the IOStream.");
    }
    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        var io = handle;
        handle = IntPtr.Zero;
        if (io != IntPtr.Zero)
            SDL3.SDL_CloseIO(io);
        base.Dispose(disposing);
    }
}
