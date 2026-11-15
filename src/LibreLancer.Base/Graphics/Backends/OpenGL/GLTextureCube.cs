// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Runtime.InteropServices;

namespace LibreLancer.Graphics.Backends.OpenGL;

internal sealed class GLTextureCube : GLTexture, ITextureCube
{
    public int Size { get; private set; }

    private int glInternalFormat;
    private int glFormat;
    private int glType;

    private WrapMode modeS = (WrapMode)(-1);
    private WrapMode modeT = (WrapMode)(-1);

    public GLTextureCube (GLRenderContext ctx, int size, bool mipMap, SurfaceFormat format) : base(ctx)
    {
        ID = GL.GenTexture();
        Size = size;
        Format = format;
        Format.GetGLFormat(out glInternalFormat, out glFormat, out glType);
        LevelCount = mipMap ? CalculateMipLevels(size, size) : 1;
        EstimatedTextureMemory = EstimateTextureMemory(size, LevelCount, format,
            glFormat == GL.GL_NUM_COMPRESSED_TEXTURE_FORMATS && GLExtensions.S3TC);

        //Bind the new TextureCube
        BindForModify(0);
        //enable filtering
        GL.TexParameteri(GL.GL_TEXTURE_CUBE_MAP, GL.GL_TEXTURE_MIN_FILTER, GL.GL_LINEAR);
        GL.TexParameteri(GL.GL_TEXTURE_CUBE_MAP, GL.GL_TEXTURE_MAG_FILTER, GL.GL_LINEAR);
        //initialise
        if (glFormat == GL.GL_NUM_COMPRESSED_TEXTURE_FORMATS)
        {
            int imageSize = 0;
            if (GLExtensions.S3TC)
            {
                switch (Format)
                {
                    case SurfaceFormat.Dxt1:
                    case SurfaceFormat.Dxt3:
                    case SurfaceFormat.Dxt5:
                        imageSize = ((size + 3) / 4) * ((size + 3) / 4) * format.GetSize();
                        break;
                    default:
                        throw new NotSupportedException();
                }
            }

            for (int i = 0; i < 6; i++)
            {
                var target = ((CubeMapFace)i).ToGL();
                if (GLExtensions.S3TC)
                {
                    GL.CompressedTexImage2D(target, 0, glInternalFormat,
                        size, size, 0,
                        imageSize, IntPtr.Zero);
                }
                else
                {
                    GL.TexImage2D(target, 0,
                        GL.GL_RGBA,
                        size, size, 0,
                        GL.GL_BGRA, GL.GL_UNSIGNED_BYTE, IntPtr.Zero);
                }

            }
        }
        else
        {
            for (int i = 0; i < 6; i++)
            {
                var target = ((CubeMapFace)i).ToGL();
                GL.TexImage2D(target, 0, glInternalFormat,
                    size, size, 0, glFormat, glType, IntPtr.Zero);
            }
        }
    }

    private static int EstimateTextureMemory(int size, int levels, SurfaceFormat format, bool nativeCompression)
    {
        long bytesPerFace = 0;
        for (var level = 0; level < levels; level++)
        {
            var dimension = Math.Max(size >> level, 1);
            if (nativeCompression)
            {
                var blockBytes = format == SurfaceFormat.Dxt1 ? 8 : 16;
                bytesPerFace += (long)((dimension + 3) / 4) * ((dimension + 3) / 4) * blockBytes;
            }
            else
            {
                var bytesPerPixel = glFormatBytes(format);
                bytesPerFace += (long)dimension * dimension * bytesPerPixel;
            }
        }

        return (int)Math.Min(bytesPerFace * 6, int.MaxValue);

        static int glFormatBytes(SurfaceFormat value) => value switch
        {
            SurfaceFormat.Vector4 => 16,
            SurfaceFormat.HdrBlendable or SurfaceFormat.HalfVector4 or SurfaceFormat.Vector2 or SurfaceFormat.Rgba64 => 8,
            SurfaceFormat.HalfVector2 or SurfaceFormat.Single or SurfaceFormat.Rg32 or SurfaceFormat.NormalizedByte4 or
                SurfaceFormat.Rgba1010102 or SurfaceFormat.Bgra8 or SurfaceFormat.Depth => 4,
            SurfaceFormat.HalfSingle or SurfaceFormat.NormalizedByte2 or SurfaceFormat.Bgr565 or SurfaceFormat.Bgra4444 or
                SurfaceFormat.Bgra5551 => 2,
            SurfaceFormat.R8 => 1,
            SurfaceFormat.Dxt1 or SurfaceFormat.Dxt3 or SurfaceFormat.Dxt5 => 4,
            _ => throw new NotSupportedException($"Cannot estimate cubemap memory for {value}")
        };
    }

    private int maxLevel = 0;
    private int currentLevels = 0;
    public void SetData<T>(CubeMapFace face, int level, Rectangle? rect, T[] data, int start, int count) where T : unmanaged
    {
        int target = face.ToGL();
        maxLevel = Math.Max(level, maxLevel);
        BindForModify(0);
        if (glFormat == GL.GL_NUM_COMPRESSED_TEXTURE_FORMATS)
        {
            int w, h;
            GetMipSize (level, Size, Size, out w, out h);
            var handle = GCHandle.Alloc (data, GCHandleType.Pinned);
            S3TC.CompressedTexImage2D (target, level, glInternalFormat,
                w, h, 0,
                count, handle.AddrOfPinnedObject());
            handle.Free ();
        }
        else {
            int w = Size;
            int h = Size;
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
                GL.TexSubImage2D (target, level, x, y, w, h, glFormat, glType, handle.AddrOfPinnedObject());
                handle.Free ();
            }
            else {
                w = Math.Max(Size >> level, 1);
                h = Math.Max(Size >> level, 1);
                var conv = ConvertData(data, w, h);
                GCHandle handle;
                if(conv != null) handle = GCHandle.Alloc (conv, GCHandleType.Pinned);
                else handle = GCHandle.Alloc (data, GCHandleType.Pinned);
                GL.TexImage2D (target, level, glInternalFormat, w, h, 0, glFormat, glType, handle.AddrOfPinnedObject());
                handle.Free ();
            }
        }
    }

    public void SetData<T>(CubeMapFace face, T[] data) where T : unmanaged
    {
        SetData<T>(face, 0, null, data, 0, data.Length);
    }

    protected override void BindForModify(int unit)
        => GLBind.BindTextureForModify(unit, GL.GL_TEXTURE_CUBE_MAP, ID);

    public override void SetSamplerState(int unit, SamplerState samplerState)
    {
        if (samplerState.WrapS != modeS)
        {
            BindForModify(unit);
            GL.TexParameteri (GL.GL_TEXTURE_CUBE_MAP, GL.GL_TEXTURE_WRAP_S, samplerState.WrapS.ToGL());
            modeS = samplerState.WrapS;
        }
        if (samplerState.WrapT != modeT)
        {
            BindForModify(unit);
            GL.TexParameteri (GL.GL_TEXTURE_CUBE_MAP, GL.GL_TEXTURE_WRAP_T, samplerState.WrapT.ToGL());
            modeT = samplerState.WrapT;
        }
        SetTargetFiltering(unit, GL.GL_TEXTURE_CUBE_MAP, samplerState.Filtering);
    }

    public override void BindTo(int unit)
    {
        if(IsDisposed) throw new ObjectDisposedException("TextureCube");
        GLBind.BindTexture(unit, GL.GL_TEXTURE_CUBE_MAP, ID);
        if(LevelCount > 1 && maxLevel != currentLevels) {
            BindForModify(unit);
            currentLevels = maxLevel;
            GL.TexParameteri(GL.GL_TEXTURE_CUBE_MAP, GL.GL_TEXTURE_MAX_LEVEL, maxLevel);
        }
    }
}
