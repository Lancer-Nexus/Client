// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace LibreLancer.Graphics.Backends.OpenGL;

internal sealed class GLTexture2D : GLTexture, ITexture2D
{
    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool WithAlpha { get; set; } = true;
    public bool Dxt1 { get; set; } = false;

    private int glInternalFormat;
    private int glFormat;
    private int glType;

    private WrapMode modeS = (WrapMode)(-1);
    private WrapMode modeT = (WrapMode)(-1);

    public GLTexture2D(GLRenderContext rc, int width, int height, bool hasMipMaps, SurfaceFormat format) : base(rc)
    {
        Width = width;
        Height = height;
        Format = format;
        Format.GetGLFormat(out glInternalFormat, out glFormat, out glType);
        LevelCount = hasMipMaps ? CalculateMipLevels(width, height) : 1;
        currentLevels = hasMipMaps ? (LevelCount - 1) : 0;
        //Bind the new Texture2D
        GLBind.Trash();
        ID = GL.GenTexture();
        BindForModify(0);
        //initialise the texture data
        var imageSize = 0;
        Dxt1 = format == SurfaceFormat.Dxt1;
        if (glFormat == GL.GL_NUM_COMPRESSED_TEXTURE_FORMATS)
        {
            var nativeCompression = format is SurfaceFormat.Rgtc1 or SurfaceFormat.Rgtc2
                ? GLExtensions.RGTC
                : GLExtensions.S3TC;
            if (nativeCompression)
            {
                switch (Format)
                {
                    case SurfaceFormat.Dxt1:
                    case SurfaceFormat.Dxt3:
                    case SurfaceFormat.Dxt5:
                    case SurfaceFormat.Rgtc1:
                    case SurfaceFormat.Rgtc2:
                        imageSize = ((Width + 3) / 4) * ((Height + 3) / 4) * format.GetSize();
                        break;
                    default:
                        throw new NotSupportedException();
                }
                GL.CompressedTexImage2D(GL.GL_TEXTURE_2D, 0, glInternalFormat,
                    Width, Height, 0,
                    imageSize, IntPtr.Zero);
            }
            else
            {
                imageSize = Width * Height * 4;
                GL.TexImage2D(GL.GL_TEXTURE_2D, 0,
                    GL.GL_RGBA,
                    Width, Height, 0,
                    GL.GL_BGRA, GL.GL_UNSIGNED_BYTE, IntPtr.Zero);
            }
        }
        else {
            GL.TexImage2D(GL.GL_TEXTURE_2D, 0,
                glInternalFormat,
                Width, Height, 0,
                glFormat, glType, IntPtr.Zero);
        }
        EstimatedTextureMemory = imageSize == 0 ? Width * Height * format.GetSizeEstimate() : imageSize;
        if (hasMipMaps) {
            EstimatedTextureMemory = (int) (EstimatedTextureMemory * 1.33f);
        }
        //enable filtering
        GL.TexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_MIN_FILTER, GL.GL_LINEAR);
        GL.TexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_MAG_FILTER, GL.GL_LINEAR);
    }

    public override void SetSamplerState(int unit, SamplerState samplerState)
    {
        if (samplerState.WrapS != modeS)
        {
            BindForModify(unit);
            GL.TexParameteri (GL.GL_TEXTURE_2D, GL.GL_TEXTURE_WRAP_S, samplerState.WrapS.ToGL());
            modeS = samplerState.WrapS;
        }
        if (samplerState.WrapT != modeT)
        {
            BindForModify(unit);
            GL.TexParameteri (GL.GL_TEXTURE_2D, GL.GL_TEXTURE_WRAP_T, samplerState.WrapT.ToGL());
            modeT = samplerState.WrapT;
        }
        SetTargetFiltering(unit, GL.GL_TEXTURE_2D, samplerState.Filtering);
    }


    protected override void BindForModify(int unit)
        => GLBind.BindTextureForModify(unit, GL.GL_TEXTURE_2D, ID);

    public override void BindTo(int unit)
    {
        if(IsDisposed) throw new ObjectDisposedException("Texture2D");
        GLBind.BindTexture(unit, GL.GL_TEXTURE_2D, ID);
        if(LevelCount > 1 && maxLevel != currentLevels) {
            currentLevels = maxLevel;
            GL.TexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_MAX_LEVEL, maxLevel);
        }
    }

    public Task<byte[]> GetDataAsync()
    {
        var sz = checked(Width * Height * Format.GetSizeEstimate());
        if (!GLExtensions.Sync)
        {
            //Fallback when GL_ARB_sync is not supported
            var regBytes = new byte[sz];
            GetData(regBytes);
            return Task.FromResult(regBytes);
        }
        var pbo = GL.GenBuffer();
        uint fbo = 0;
        IntPtr sync = IntPtr.Zero;
        bool fenceRegistered = false;
        var ts = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (pbo == 0)
                throw new InvalidOperationException("Texture readback buffer creation failed");
            fbo = GL.GenFramebuffer();
            if (fbo == 0)
                throw new InvalidOperationException("Texture readback framebuffer creation failed");
            GL.BindFramebuffer(GL.GL_FRAMEBUFFER, fbo);
            AttachForReadback();
            GL.BindBuffer(GL.GL_PIXEL_PACK_BUFFER, pbo);
            GL.BufferData(GL.GL_PIXEL_PACK_BUFFER, (IntPtr)sz, IntPtr.Zero, GL.GL_STREAM_READ);
            GL.ReadPixels(0, 0, Width, Height, glFormat, glType, IntPtr.Zero);
            GL.Flush();
            sync = GL.FenceSync(GL.GL_SYNC_GPU_COMMANDS_COMPLETE, 0);
            if (sync == IntPtr.Zero)
                throw new InvalidOperationException("Texture readback fence creation failed");

            rc.AddFence(sync, () => CompleteReadback(pbo, sz, ts));
            fenceRegistered = true;
            return ts.Task;
        }
        catch
        {
            if (sync != IntPtr.Zero && !fenceRegistered)
                GL.DeleteSync(sync);
            GL.DeleteBuffer(pbo);
            throw;
        }
        finally
        {
            try
            {
                if (fbo != 0)
                    RestoreFramebuffer();
            }
            finally
            {
                try
                {
                    GL.BindBuffer(GL.GL_PIXEL_PACK_BUFFER, 0);
                }
                finally
                {
                    if (fbo != 0)
                        GL.DeleteFramebuffer(fbo);
                }
            }
        }

        static void CompleteReadback(uint buffer, int size, TaskCompletionSource<byte[]> completion)
        {
            byte[]? bytes = null;
            Exception? error = null;
            bool mapped = false;
            try
            {
                GL.BindBuffer(GL.GL_PIXEL_PACK_BUFFER, buffer);
                var ptr = GL.MapBufferRange(GL.GL_PIXEL_PACK_BUFFER, IntPtr.Zero, (IntPtr)size, GL.GL_MAP_READ_BIT);
                if (ptr == IntPtr.Zero)
                    throw new InvalidOperationException("Texture readback buffer mapping failed");
                mapped = true;
                bytes = new byte[size];
                Marshal.Copy(ptr, bytes, 0, size);
                var unmapSucceeded = GL.UnmapBuffer(GL.GL_PIXEL_PACK_BUFFER);
                mapped = false;
                if (!unmapSucceeded)
                    throw new InvalidOperationException("Texture readback buffer became invalid while mapped");
            }
            catch (Exception ex)
            {
                error = ex;
            }
            try
            {
                if (mapped && !GL.UnmapBuffer(GL.GL_PIXEL_PACK_BUFFER))
                    error ??= new InvalidOperationException("Texture readback buffer became invalid while mapped");
            }
            catch (Exception ex)
            {
                error ??= ex;
            }
            try
            {
                GL.BindBuffer(GL.GL_PIXEL_PACK_BUFFER, 0);
            }
            catch (Exception ex)
            {
                error ??= ex;
            }
            try
            {
                GL.DeleteBuffer(buffer);
            }
            catch (Exception ex)
            {
                error ??= ex;
            }

            if (error != null)
                completion.TrySetException(error);
            else
                completion.TrySetResult(bytes!);
        }
    }

    private int maxLevel = 0;
    private int currentLevels = 0;

    public void GetData<T>(int level, Rectangle? rect, T[] data, int start, int count) where T : struct
    {
        ArgumentNullException.ThrowIfNull(data);
        if (level < 0 || level >= LevelCount) throw new ArgumentOutOfRangeException(nameof(level));
        if (start < 0 || count < 0 || start > data.Length - count)
            throw new ArgumentOutOfRangeException(nameof(start));
        if (glFormat == GL.GL_NUM_COMPRESSED_TEXTURE_FORMATS)
            throw new NotSupportedException("Synchronous pixel readback does not decompress compressed textures.");

        GetMipSize(level, Width, Height, out var mipWidth, out var mipHeight);
        var region = rect ?? new Rectangle(0, 0, mipWidth, mipHeight);
        if (region.X < 0 || region.Y < 0 || region.Width <= 0 || region.Height <= 0 ||
            region.X > mipWidth - region.Width || region.Y > mipHeight - region.Height)
            throw new ArgumentOutOfRangeException(nameof(rect), "Readback rectangle is outside the selected mip level.");

        var requiredElements = checked(region.Width * region.Height);
        if (count < requiredElements)
            throw new ArgumentException("The destination element count is smaller than the requested texture region.", nameof(count));
        var elementSize = Marshal.SizeOf<T>();
        var bytesPerPixel = Format.GetSizeEstimate();
        if (elementSize != bytesPerPixel)
            throw new ArgumentException($"Element size {elementSize} does not match the {bytesPerPixel}-byte {Format} texture format.", nameof(data));

        if (!GL.GLES)
        {
            GL.GetIntegerv(GL.GL_PIXEL_PACK_BUFFER_BINDING, out var desktopPackBuffer);
            GL.GetIntegerv(GL.GL_PACK_ALIGNMENT, out var desktopPackAlignment);
            var mipData = new T[checked(mipWidth * mipHeight)];
            GCHandle mipHandle = default;
            try
            {
                GL.BindBuffer(GL.GL_PIXEL_PACK_BUFFER, 0);
                GL.PixelStorei(GL.GL_PACK_ALIGNMENT, 1);
                BindForModify(0);
                mipHandle = GCHandle.Alloc(mipData, GCHandleType.Pinned);
                GL.GetTexImage(GL.GL_TEXTURE_2D, level, glFormat, glType, mipHandle.AddrOfPinnedObject());
                for (var row = 0; row < region.Height; row++)
                    Array.Copy(mipData, (region.Y + row) * mipWidth + region.X,
                        data, start + row * region.Width, region.Width);
            }
            finally
            {
                if (mipHandle.IsAllocated) mipHandle.Free();
                try
                {
                    GL.PixelStorei(GL.GL_PACK_ALIGNMENT, desktopPackAlignment);
                }
                finally
                {
                    GL.BindBuffer(GL.GL_PIXEL_PACK_BUFFER, (uint)desktopPackBuffer);
                }
            }
            return;
        }

        GL.GetIntegerv(GL.GL_READ_FRAMEBUFFER_BINDING, out var previousFramebuffer);
        GL.GetIntegerv(GL.GL_DRAW_FRAMEBUFFER_BINDING, out var previousDrawFramebuffer);
        GL.GetIntegerv(GL.GL_PIXEL_PACK_BUFFER_BINDING, out var previousPackBuffer);
        GL.GetIntegerv(GL.GL_PACK_ALIGNMENT, out var previousPackAlignment);
        var framebuffer = GL.GenFramebuffer();
        if (framebuffer == 0) throw new InvalidOperationException("Texture readback framebuffer creation failed");
        GCHandle handle = default;
        try
        {
            GL.BindBuffer(GL.GL_PIXEL_PACK_BUFFER, 0);
            GL.PixelStorei(GL.GL_PACK_ALIGNMENT, 1);
            GL.BindFramebuffer(GL.GL_FRAMEBUFFER, framebuffer);
            AttachForReadback(GL.GL_FRAMEBUFFER, level);
            if (Format != SurfaceFormat.Depth)
                GL.ReadBuffer(GL.GL_COLOR_ATTACHMENT0);
            var framebufferStatus = GL.CheckFramebufferStatus(GL.GL_FRAMEBUFFER);
            if (framebufferStatus != GL.GL_FRAMEBUFFER_COMPLETE)
                throw new InvalidOperationException($"Texture readback framebuffer is incomplete for mip {level} (0x{framebufferStatus:X}).");

            handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            var destination = IntPtr.Add(handle.AddrOfPinnedObject(), checked(start * elementSize));
            // BGRA readback is not part of core GLES. Read RGBA there and convert
            // to the engine's BGRA8 memory layout after the transfer.
            var readFormat = GL.GLES && Format == SurfaceFormat.Bgra8 ? GL.GL_RGBA : glFormat;
            GL.ReadPixels(region.X, region.Y, region.Width, region.Height, readFormat, glType, destination);
            if (readFormat != glFormat)
            {
                for (var pixel = 0; pixel < requiredElements; pixel++)
                {
                    var offset = checked(pixel * 4);
                    var red = Marshal.ReadByte(destination, offset);
                    Marshal.WriteByte(destination, offset, Marshal.ReadByte(destination, offset + 2));
                    Marshal.WriteByte(destination, offset + 2, red);
                }
            }
        }
        finally
        {
            if (handle.IsAllocated) handle.Free();
            try
            {
                try
                {
                    GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, (uint)previousFramebuffer);
                }
                finally
                {
                    try
                    {
                        GL.BindFramebuffer(GL.GL_DRAW_FRAMEBUFFER, (uint)previousDrawFramebuffer);
                    }
                    finally
                    {
                        try
                        {
                            GL.PixelStorei(GL.GL_PACK_ALIGNMENT, previousPackAlignment);
                        }
                        finally
                        {
                            GL.BindBuffer(GL.GL_PIXEL_PACK_BUFFER, (uint)previousPackBuffer);
                        }
                    }
                }
            }
            finally
            {
                GL.DeleteFramebuffer(framebuffer);
            }
        }
    }

    public void GetData<T>(T[] data) where T : struct
    {
        ArgumentNullException.ThrowIfNull(data);
        GetData(0, null, data, 0, data.Length);
    }

    private void AttachForReadback(int target = GL.GL_FRAMEBUFFER, int level = 0)
    {
        if (Format == SurfaceFormat.Depth)
        {
            GL.FramebufferTexture2D(target, GL.GL_DEPTH_ATTACHMENT, GL.GL_TEXTURE_2D, ID, level);
            if (target != GL.GL_READ_FRAMEBUFFER) GL.DrawBuffer(GL.GL_NONE);
            GL.ReadBuffer(GL.GL_NONE);
        }
        else
        {
            GL.FramebufferTexture2D(target, GL.GL_COLOR_ATTACHMENT0, GL.GL_TEXTURE_2D, ID, level);
        }
    }

    private void RestoreFramebuffer()
    {
        if (rc.CurrentTarget != null)
            ((GLRenderTarget)rc.CurrentTarget).BindFramebuffer();
        else
            GL.BindFramebuffer(GL.GL_FRAMEBUFFER, 0);
    }

    public unsafe void SetData<T>(int level, Rectangle? rect, T[] data, int start, int count) where T: unmanaged
    {
        maxLevel = Math.Max(level, maxLevel);
        BindForModify(0);
        if (glFormat == GL.GL_NUM_COMPRESSED_TEXTURE_FORMATS)
        {
            int w, h;
            GetMipSize (level, Width, Height, out w, out h);
            var handle = GCHandle.Alloc (data, GCHandleType.Pinned);
            S3TC.CompressedTexImage2D (GL.GL_TEXTURE_2D, level, glInternalFormat,
                w, h, 0,
                count, handle.AddrOfPinnedObject());
            handle.Free ();
        }
        else
        {
            int w = Width;
            int h = Height;
            int x = 0;
            int y = 0;
            if (rect.HasValue)
            {
                w = rect.Value.Width;
                h = rect.Value.Height;
                x = rect.Value.X;
                y = rect.Value.Y;
                var conv = ConvertData(data, w, h);
                GCHandle handle;
                if(conv != null) handle = GCHandle.Alloc (conv, GCHandleType.Pinned);
                else handle = GCHandle.Alloc (data, GCHandleType.Pinned);
                GL.TexSubImage2D (GL.GL_TEXTURE_2D, level, x, y, w, h, glFormat, glType, handle.AddrOfPinnedObject());
                handle.Free ();
            }
            else {
                w = Math.Max(Width >> level, 1);
                h = Math.Max(Height >> level, 1);
                var conv = ConvertData(data, w, h);
                GCHandle handle;
                if(conv != null) handle = GCHandle.Alloc (conv, GCHandleType.Pinned);
                else handle = GCHandle.Alloc (data, GCHandleType.Pinned);
                GL.TexImage2D (GL.GL_TEXTURE_2D, level, glInternalFormat, w, h, 0, glFormat, glType, handle.AddrOfPinnedObject());
                handle.Free ();
            }
        }
    }




    public void SetData(int level, Rectangle rect, IntPtr data)
    {
        BindForModify(0);
        if(Format == SurfaceFormat.R8)
            GL.PixelStorei(GL.GL_UNPACK_ALIGNMENT, 1);
        GL.TexSubImage2D (GL.GL_TEXTURE_2D, 0, rect.X, rect.Y, rect.Width, rect.Height, glFormat, glType, data);
        if(Format == SurfaceFormat.R8)
            GL.PixelStorei(GL.GL_UNPACK_ALIGNMENT, 4);
    }

    public void SetData<T>(T[] data) where T : unmanaged
    {
        SetData<T>(0, null, data, 0, data.Length);
    }
}
