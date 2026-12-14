// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;

#pragma warning disable 0649
namespace LibreLancer.Graphics.Backends.OpenGL;

internal static unsafe partial class GL
{
    private static delegate* unmanaged<int,int,int*,void> _glGetBufferParameteriv;
    private static delegate* unmanaged<int,IntPtr,IntPtr,IntPtr,void> _glGetBufferSubData;
    private static delegate* unmanaged<uint,int,int*,void> _glGetVertexAttribiv;
    private static delegate* unmanaged<uint,uint,int,int*,int*,int*,byte*,void> _glGetActiveAttrib;
    private static delegate* unmanaged<uint,byte*,int> _glGetAttribLocation;
    private static delegate* unmanaged<uint,void> _glValidateProgram;
    private static delegate* unmanaged<uint,uint,int,int*,int*,int*,byte*,void> _glGetActiveUniform;
    private static delegate* unmanaged<uint,int,int*,void> _glGetUniformiv;
    private static delegate* unmanaged<uint,uint,int,byte*,void> _glPushDebugGroup;
    private static delegate* unmanaged<void> _glPopDebugGroup;
    public static bool RenderDocMaterialMarkersEnabled { get; private set; }

    public static void PushRenderDocMaterialMarker(string label)
    {
        if (!RenderDocMaterialMarkersEnabled) return;
        var bytes = Encoding.UTF8.GetBytes(label);
        fixed (byte* message = bytes)
            _glPushDebugGroup(GL_DEBUG_SOURCE_APPLICATION, 0, bytes.Length, message);
    }

    public static void PopRenderDocMaterialMarker()
    {
        if (RenderDocMaterialMarkersEnabled) _glPopDebugGroup();
    }

    public static unsafe void ShaderSource(uint shader, string s)
    {
        var bytes = new byte[s.Length + 1];
        Encoding.ASCII.GetBytes (s, 0, s.Length, bytes, 0);
        bytes [s.Length] = 0;
        int len = s.Length;
        fixed(byte* ptr = bytes) {
            var intptr = (IntPtr)ptr;
            _glShaderSource (shader, 1,  &intptr, IntPtr.Zero);
        }
    }

    public static uint GenBuffer()
    {
        uint buf;
        GenBuffers (1, out buf);
        return buf;
    }

    public static void DeleteBuffer(uint buffer)
    {
        DeleteBuffers (1, ref buffer);
    }
    public static void DeleteVertexArray(uint buffer)
    {
        DeleteVertexArrays (1, ref buffer);
    }

    public static unsafe void DrawBuffer(int buffer)
    {
        if (GLES)
            _glDrawBuffers(1, &buffer);
        else
            _glDrawBuffer(buffer);
    }
    public static uint GenFramebuffer()
    {
        uint fbo;
        GenFramebuffers (1, out fbo);
        return fbo;
    }
    public static uint GenRenderbuffer()
    {
        uint rbo;
        GenRenderbuffers (1, out rbo);
        return rbo;
    }
    public static void DeleteFramebuffer(uint framebuffer)
    {
        DeleteFramebuffers (1, ref framebuffer);
    }

    public static void DeleteRenderbuffer(uint renderbuffer)
    {
        DeleteRenderbuffers (1, ref renderbuffer);
    }

    public static uint GenTexture()
    {
        uint tex;
        GenTextures(1, out tex);
        return tex;
    }

    public static void DeleteTexture(uint tex)
    {
        DeleteTextures(1, ref tex);
    }


    [SuppressUnmanagedCodeSecurity]
    public delegate void GlDebugProcKHR(int source, int type, uint id, int severity, int length, IntPtr message,
        IntPtr userparam);

    public static bool GLES = false;
    public static bool DesktopGL4 = false;
    public static bool DesktopGL33 = false;
    public static bool GL430 = false;

    private static Dictionary<int, string> errors = null!;
    public static bool ErrorChecking = false;

    public static void LoadSDL(Func<string,IntPtr> getProcAddress)
    {
        tid = Environment.CurrentManagedThreadId;
        errors = new Dictionary<int, string>();
        errors.Add(0x0500, "Invalid Enum");
        errors.Add(0x0501, "Invalid Value");
        errors.Add(0x0502, "Invalid Operation");
        errors.Add(0x0503, "Stack Overflow");
        errors.Add(0x0504, "Stack Underflow");
        errors.Add(0x0505, "Out Of Memory");
        errors.Add(0x0506, "Invalid Framebuffer Operation");
        Load(getProcAddress, GLES);
        _glGetBufferParameteriv = (delegate* unmanaged<int,int,int*,void>)getProcAddress("glGetBufferParameteriv");
        _glGetBufferSubData = (delegate* unmanaged<int,IntPtr,IntPtr,IntPtr,void>)getProcAddress("glGetBufferSubData");
        _glGetVertexAttribiv = (delegate* unmanaged<uint,int,int*,void>)getProcAddress("glGetVertexAttribiv");
        _glGetActiveAttrib = (delegate* unmanaged<uint,uint,int,int*,int*,int*,byte*,void>)getProcAddress("glGetActiveAttrib");
        _glGetAttribLocation = (delegate* unmanaged<uint,byte*,int>)getProcAddress("glGetAttribLocation");
        _glValidateProgram = (delegate* unmanaged<uint,void>)getProcAddress("glValidateProgram");
        _glGetActiveUniform = (delegate* unmanaged<uint,uint,int,int*,int*,int*,byte*,void>)getProcAddress("glGetActiveUniform");
        _glGetUniformiv = (delegate* unmanaged<uint,int,int*,void>)getProcAddress("glGetUniformiv");
        var pushDebugGroup = getProcAddress("glPushDebugGroup");
        if (pushDebugGroup == IntPtr.Zero) pushDebugGroup = getProcAddress("glPushDebugGroupKHR");
        var popDebugGroup = getProcAddress("glPopDebugGroup");
        if (popDebugGroup == IntPtr.Zero) popDebugGroup = getProcAddress("glPopDebugGroupKHR");
        _glPushDebugGroup = (delegate* unmanaged<uint,uint,int,byte*,void>)pushDebugGroup;
        _glPopDebugGroup = (delegate* unmanaged<void>)popDebugGroup;
        RenderDocMaterialMarkersEnabled = !GLES &&
            Environment.GetEnvironmentVariable("LL_RENDERDOC_MATERIAL_MARKERS") == "1" &&
            pushDebugGroup != IntPtr.Zero && popDebugGroup != IntPtr.Zero;
        if (RenderDocMaterialMarkersEnabled)
            FLLog.Info("GL", "RenderDoc material debug groups enabled");
        if (GLExtensions.DebugInfo)
        {
            Enable(GL_DEBUG_OUTPUT_KHR);
            DebugMessageControl(GL_DEBUG_SOURCE_SHADER_COMPILER, GL_DONT_CARE, GL_DONT_CARE, 0, IntPtr.Zero, false);
            DebugMessageControl(GL_DEBUG_SOURCE_OTHER, GL_DONT_CARE, GL_DONT_CARE, 0, IntPtr.Zero, false);
            DebugMessageControl(GL_DONT_CARE, GL_DEBUG_TYPE_PERFORMANCE, GL_DONT_CARE, 0, IntPtr.Zero, false);
            DebugMessageControl(GL_DONT_CARE, GL_DONT_CARE, GL_DEBUG_SEVERITY_LOW, 0, IntPtr.Zero, false);
            _glDebugMessageCallback(Marshal.GetFunctionPointerForDelegate(DebugCallback), IntPtr.Zero);
        }
#if DEBUG
            ErrorChecking = true;
#endif
    }

    public static void GetBufferParameteriv(int target, int parameter, out int value)
    {
        fixed (int* valuePtr = &value)
            _glGetBufferParameteriv(target, parameter, valuePtr);
        ErrorCheck();
    }

    public static void GetBufferSubData(int target, IntPtr offset, IntPtr size, IntPtr data)
    {
        _glGetBufferSubData(target, offset, size, data);
        ErrorCheck();
    }

    public static void GetVertexAttribiv(uint index, int parameter, out int value)
    {
        fixed (int* valuePtr = &value)
            _glGetVertexAttribiv(index, parameter, valuePtr);
        ErrorCheck();
    }

    public static (string Name, int Size, int Type, int Location) GetActiveAttrib(uint program, uint index)
    {
        int length, size, type;
        byte* name = stackalloc byte[256];
        _glGetActiveAttrib(program, index, 256, &length, &size, &type, name);
        ErrorCheck();
        var attributeName = Encoding.UTF8.GetString(new ReadOnlySpan<byte>(name, length));
        Span<byte> nameBuffer = stackalloc byte[256];
        using var utf8 = new UTF8ZHelper(nameBuffer, attributeName);
        fixed (byte* namePtr = utf8.ToUTF8Z())
        {
            var location = _glGetAttribLocation(program, namePtr);
            ErrorCheck();
            return (attributeName, size, type, location);
        }
    }

    public static void ValidateProgram(uint program)
    {
        _glValidateProgram(program);
        ErrorCheck();
    }

    public static (string Name, int Size, int Type, int Location, int Value) GetActiveUniform(uint program, uint index)
    {
        int length, size, type;
        byte* name = stackalloc byte[256];
        _glGetActiveUniform(program, index, 256, &length, &size, &type, name);
        ErrorCheck();
        var uniformName = Encoding.UTF8.GetString(new ReadOnlySpan<byte>(name, length));
        Span<byte> nameBuffer = stackalloc byte[256];
        using var utf8 = new UTF8ZHelper(nameBuffer, uniformName);
        fixed (byte* namePtr = utf8.ToUTF8Z())
        {
            var location = _glGetUniformLocation(program, namePtr);
            ErrorCheck();
            var value = -1;
            if (location >= 0)
            {
                _glGetUniformiv(program, location, &value);
                ErrorCheck();
            }
            return (uniformName, size, type, location, value);
        }
    }

    private static GlDebugProcKHR DebugCallback = DebugCallbackHandler;

    private static void DebugCallbackHandler(int source, int type, uint id, int severity, int length, IntPtr message,
        IntPtr userparam)
    {
        // RenderDoc's material groups are API-visible by design; avoid flooding the game log with them.
        if (source == GL_DEBUG_SOURCE_APPLICATION && RenderDocMaterialMarkersEnabled)
            return;
        var sourceName = DebugSourceName(source);
        var typeName = DebugTypeName(type);
        var severityName = DebugSeverityName(severity);
        var text = Marshal.PtrToStringUTF8(message, Math.Max(0, length)) ?? "<empty>";
        var diagnostic = $"id={id} source={sourceName} type={typeName} severity={severityName}: {text}";

        if (type == GL_DEBUG_TYPE_ERROR)
            FLLog.Error("GL_KHR_debug", diagnostic);
        else if (severity == GL_DEBUG_SEVERITY_HIGH || severity == GL_DEBUG_SEVERITY_MEDIUM)
            FLLog.Warning("GL_KHR_debug", diagnostic);
        else
            FLLog.Debug("GL_KHR_debug", diagnostic);
    }

    private static string DebugSourceName(int source) => source switch
    {
        GL_DEBUG_SOURCE_API => "API",
        GL_DEBUG_SOURCE_WINDOW_SYSTEM => "WindowSystem",
        GL_DEBUG_SOURCE_SHADER_COMPILER => "ShaderCompiler",
        GL_DEBUG_SOURCE_THIRD_PARTY => "ThirdParty",
        GL_DEBUG_SOURCE_APPLICATION => "Application",
        GL_DEBUG_SOURCE_OTHER => "Other",
        _ => $"Unknown(0x{source:X})"
    };

    private static string DebugTypeName(int type) => type switch
    {
        GL_DEBUG_TYPE_ERROR => "Error",
        GL_DEBUG_TYPE_DEPRECATED_BEHAVIOR => "DeprecatedBehavior",
        GL_DEBUG_TYPE_UNDEFINED_BEHAVIOR => "UndefinedBehavior",
        GL_DEBUG_TYPE_PORTABILITY => "Portability",
        GL_DEBUG_TYPE_PERFORMANCE => "Performance",
        GL_DEBUG_TYPE_MARKER => "Marker",
        GL_DEBUG_TYPE_PUSH_GROUP => "PushGroup",
        GL_DEBUG_TYPE_POP_GROUP => "PopGroup",
        _ => $"Unknown(0x{type:X})"
    };

    private static string DebugSeverityName(int severity) => severity switch
    {
        GL_DEBUG_SEVERITY_HIGH => "High",
        GL_DEBUG_SEVERITY_MEDIUM => "Medium",
        GL_DEBUG_SEVERITY_LOW => "Low",
        GL_DEBUG_SEVERITY_NOTIFICATION => "Notification",
        _ => $"Unknown(0x{severity:X})"
    };


    public static bool CheckStringSDL(bool checkGles = false)
    {
        if(SDL3.Supported)
            _glGetString = (delegate*unmanaged<int, byte*>) SDL3.SDL_GL_GetProcAddress("glGetString");
        else
            _glGetString = (delegate*unmanaged<int, byte*>) SDL2.SDL_GL_GetProcAddress("glGetString");
        var str = GetString(GL_VERSION);
        FLLog.Info("GL", "Version String: " + GetString(GL_VERSION));
        if (checkGles) return str.StartsWith("OpenGL ES 3");
        if (!TryParseVersionString(str, out var major, out var minor))
            throw new NotSupportedException($"Unable to parse OpenGL version string: {str}");
        DesktopGL4 = major >= 4;
        DesktopGL33 = major > 3 || major == 3 && minor >= 3;
        return major >= 3;
    }

    internal static bool TryParseVersionString(string version, out int major, out int minor)
    {
        major = 0;
        minor = 0;
        var tokenEnd = version.IndexOfAny([' ', '\t', '\r', '\n']);
        var token = tokenEnd >= 0 ? version[..tokenEnd] : version;
        var firstDot = token.IndexOf('.');
        if (firstDot <= 0) return false;
        var secondDot = token.IndexOf('.', firstDot + 1);
        var minorEnd = secondDot >= 0 ? secondDot : token.Length;
        return int.TryParse(token.AsSpan(0, firstDot), NumberStyles.None,
                   CultureInfo.InvariantCulture, out major) &&
               int.TryParse(token.AsSpan(firstDot + 1, minorEnd - firstDot - 1), NumberStyles.None,
                   CultureInfo.InvariantCulture, out minor);
    }

    public static string GetProgramInfoLog(uint program)
    {
        int len;
        using var ptr = UnsafeHelpers.Allocate (4096);
        _glGetProgramInfoLog (program, 4096,  &len, (IntPtr)ptr);
        var str = Marshal.PtrToStringAnsi ((IntPtr)ptr, len);
        return str;
    }

    public static string GetShaderInfoLog(uint shader)
    {
        int len;
        using var ptr = UnsafeHelpers.Allocate (4096);
        _glGetShaderInfoLog (shader, 4096,  &len, (IntPtr)ptr);
        var str = Marshal.PtrToStringAnsi ((IntPtr)ptr, len);
        return str;
    }

    private static int tid;
    public static void ErrorCheck()
    {
        if (!ErrorChecking)
        {
            return;
        }

        if (Environment.CurrentManagedThreadId != tid)
        {
            throw new InvalidOperationException("Called GL off the main thread");
        }

        var err = GetError();

        if (err == 0)
        {
            return;
        }

        var str = errors.GetValueOrDefault(err, "Unkntown Error");
        throw new Exception("GL Error: " + str);
    }

    public static bool FrameHadErrors()
    {
        bool hasErrors = false;
        var err = GetError ();
        while (err != 0) {
            hasErrors = true;
            err = GetError ();
        }
        return hasErrors;
    }

}
#pragma warning restore 0649
