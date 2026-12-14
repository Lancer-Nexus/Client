// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using LibreLancer.Graphics.Vertices;

namespace LibreLancer.Graphics.Backends.OpenGL;

internal class GLVertexBuffer : IVertexBuffer
{
    private bool isDisposed = false;
    public int VertexCount { get; private set; }
    private uint VBO;
    private uint VAO;
    private bool streaming;
    private readonly Type type;

    private VertexDeclaration? decl;
    private readonly IVertexType vertextype;

    private GLElementBuffer? glElements;

    public IVertexType VertexType => vertextype;
    private GLRenderContext ctx;

    public GLVertexBuffer(GLRenderContext ctx, Type type, int length, bool isStream = false)
    {
        this.ctx = ctx;
        this.type = type;
        try
        {
            vertextype = (IVertexType)Activator.CreateInstance(type)!;
        }
        catch (Exception)
        {
            throw new Exception($"{type.FullName} is not a valid IVertexType");
        }
        Create(length, isStream);
    }

    public GLVertexBuffer(GLRenderContext ctx, IVertexType type, int length, bool isStream = false)
    {
        this.ctx = ctx;
        this.type = type.GetType();
        vertextype = type;
        Create(length, isStream);
    }

    private void Create(int length, bool isStream)
    {
        decl = vertextype.GetVertexDeclaration();
        VBO = GL.GenBuffer();
        var usageHint = isStream ? GL.GL_STREAM_DRAW : GL.GL_STATIC_DRAW;
        streaming = isStream;
        GL.GenVertexArrays (1, out VAO);
        GLBind.VertexArray(VAO);
        GL.BindBuffer(GL.GL_ARRAY_BUFFER, VBO);
        GL.BufferData (GL.GL_ARRAY_BUFFER, (IntPtr)(length * decl.Stride), IntPtr.Zero, usageHint);
        if(isStream)
            buffer = UnsafeHelpers.Allocate(length * decl.Stride);
        SetPointers (0);
        VertexCount = length;
    }

    public unsafe void SetData<T>(ReadOnlySpan<T> data, int offset = 0) where T : unmanaged
    {
        if (typeof(T) != type && typeof(T) != typeof(byte))
            throw new Exception("Data must be of type " + type.FullName);
        GLBind.VertexArray(VAO);
        GL.BindBuffer(GL.GL_ARRAY_BUFFER, VBO);
        int sz = Unsafe.SizeOf<T>() * data.Length;
        fixed (T* ptr = &data.GetPinnableReference())
        {
            GL.BufferSubData (GL.GL_ARRAY_BUFFER, (IntPtr)(offset * decl!.Stride), (IntPtr)(sz), (IntPtr)ptr);
        }
    }

    public void Expand(int newSize)
    {
        if (newSize < VertexCount)
            throw new InvalidOperationException();
        var newHandle = GL.GenBuffer();
        GL.BindBuffer(GL.GL_COPY_READ_BUFFER, VBO);
        GL.BindBuffer(GL.GL_COPY_WRITE_BUFFER, newHandle);
        GL.BufferData(GL.GL_COPY_WRITE_BUFFER, new IntPtr(newSize * decl!.Stride), IntPtr.Zero, streaming ? GL.GL_STREAM_DRAW : GL.GL_STATIC_DRAW);
        GL.CopyBufferSubData(GL.GL_COPY_READ_BUFFER, GL.GL_COPY_WRITE_BUFFER, IntPtr.Zero, IntPtr.Zero, (IntPtr)(VertexCount * decl.Stride));
        GL.DeleteBuffer(VBO);
        VBO = newHandle;
        GLBind.VertexArray(VAO);
        GL.BindBuffer(GL.GL_ARRAY_BUFFER, VBO);
        SetPointers(0);
        VertexCount = newSize;
    }

    public void Draw(PrimitiveTypes primitiveType, int baseVertex, int startIndex, int primitiveCount)
    {
        if (primitiveCount == 0) throw new InvalidOperationException("primitiveCount can't be 0");
        if (glElements == null)
            throw new InvalidOperationException("Cannot use drawElementsBaseVertex without element buffer");
        EnsureBaseVertex(baseVertex);
        RenderContext.Instance.Apply ();
        int indexElementCount = primitiveType.GetArrayLength (primitiveCount);
        GLBind.VertexArray (VAO);
        try
        {
            if (GLExtensions.BaseVertex)
            {
                GL.DrawElementsBaseVertex (primitiveType.GLType (),
                    indexElementCount,
                    GL.GL_UNSIGNED_SHORT,
                    (IntPtr)(startIndex * 2),
                    baseVertex);
            }
            else
            {
                GL.DrawElements(primitiveType.GLType(),
                    indexElementCount,
                    GL.GL_UNSIGNED_SHORT,
                    (IntPtr)(startIndex * 2));
            }
        }
        catch (Exception e) when (e.Message == "GL Error: Invalid Operation")
        {
            // GL_INVALID_OPERATION at an indexed draw is otherwise difficult to
            // attribute to stale VAO state versus an out-of-range index span.
            GL.GetIntegerv(0x85B5, out var boundVao); // GL_VERTEX_ARRAY_BINDING
            GL.GetIntegerv(0x8895, out var boundElementBuffer); // GL_ELEMENT_ARRAY_BUFFER_BINDING
            GL.GetIntegerv(0x8B8D, out var currentProgram); // GL_CURRENT_PROGRAM
            var currentProgramLinked = -1;
            var currentProgramAttachedShaders = -1;
            var shaderAttributes = new StringBuilder();
            var shaderSamplers = new StringBuilder();
            var currentProgramValidated = -1;
            var currentProgramValidationLog = "unavailable";
            if (currentProgram > 0)
            {
                GL.GetProgramiv((uint)currentProgram, GL.GL_LINK_STATUS, out currentProgramLinked);
                GL.GetProgramiv((uint)currentProgram, 0x8B85, out currentProgramAttachedShaders); // GL_ATTACHED_SHADERS
                GL.GetProgramiv((uint)currentProgram, 0x8B89, out var activeAttributeCount); // GL_ACTIVE_ATTRIBUTES
                for (uint i = 0; i < activeAttributeCount && i < 32; i++)
                {
                    var attribute = GL.GetActiveAttrib((uint)currentProgram, i);
                    if (shaderAttributes.Length > 0) shaderAttributes.Append(';');
                    shaderAttributes.Append(attribute.Name).Append('@').Append(attribute.Location)
                        .Append(':').Append(attribute.Size).Append('x').Append(attribute.Type);
                }
                GL.GetProgramiv((uint)currentProgram, 0x8B86, out var activeUniformCount); // GL_ACTIVE_UNIFORMS
                for (uint i = 0; i < activeUniformCount && i < 128; i++)
                {
                    var uniform = GL.GetActiveUniform((uint)currentProgram, i);
                    var isSampler = uniform.Type is >= 0x8B5D and <= 0x8B64 or
                        >= 0x8DC0 and <= 0x8DC5 or >= 0x8DC9 and <= 0x8DD8 or
                        >= 0x900C and <= 0x900F or >= 0x9108 and <= 0x910D;
                    if (!isSampler) continue;
                    if (shaderSamplers.Length > 0) shaderSamplers.Append(';');
                    shaderSamplers.Append(uniform.Name).Append('@').Append(uniform.Location)
                        .Append(':').Append(uniform.Type.ToString("X4"))
                        .Append("->unit").Append(uniform.Value);
                }
                try
                {
                    GL.ValidateProgram((uint)currentProgram);
                    GL.GetProgramiv((uint)currentProgram, 0x8B83, out currentProgramValidated); // GL_VALIDATE_STATUS
                    currentProgramValidationLog = GL.GetProgramInfoLog((uint)currentProgram).Trim();
                }
                catch (Exception validationException)
                {
                    currentProgramValidationLog = validationException.Message;
                }
            }
            GL.GetIntegerv(0x8E24, out var transformFeedbackActive); // GL_TRANSFORM_FEEDBACK_ACTIVE
            GL.GetIntegerv(0x8E23, out var transformFeedbackPaused); // GL_TRANSFORM_FEEDBACK_PAUSED
            GL.GetBufferParameteriv(GL.GL_ELEMENT_ARRAY_BUFFER, 0x8764, out var boundElementBufferBytes); // GL_BUFFER_SIZE
            GL.GetBufferParameteriv(GL.GL_ELEMENT_ARRAY_BUFFER, 0x88BC, out var boundElementBufferMapped); // GL_BUFFER_MAPPED
            var vertexBufferBytes = -1;
            var vertexBufferMapped = -1;
            GL.GetIntegerv(0x8894, out var previousArrayBuffer); // GL_ARRAY_BUFFER_BINDING
            try
            {
                GL.BindBuffer(GL.GL_ARRAY_BUFFER, VBO);
                GL.GetBufferParameteriv(GL.GL_ARRAY_BUFFER, 0x8764, out vertexBufferBytes); // GL_BUFFER_SIZE
                GL.GetBufferParameteriv(GL.GL_ARRAY_BUFFER, 0x88BC, out vertexBufferMapped); // GL_BUFFER_MAPPED
            }
            catch (Exception stateException)
            {
                FLLog.Warning("GL", $"Could not read failed draw vertex-buffer state: {stateException.Message}");
            }
            finally
            {
                GL.BindBuffer(GL.GL_ARRAY_BUFFER, (uint)previousArrayBuffer);
            }
            var requestedElementBuffer = glElements?.Handle ?? 0;
            var endIndex = (long)startIndex + indexElementCount;
            var vertexAttributes = new StringBuilder();
            foreach (var element in decl!.Elements)
            {
                GL.GetVertexAttribiv((uint)element.Slot, 0x8622, out var enabled); // GL_VERTEX_ATTRIB_ARRAY_ENABLED
                GL.GetVertexAttribiv((uint)element.Slot, 0x889F, out var attributeBuffer); // GL_VERTEX_ATTRIB_ARRAY_BUFFER_BINDING
                GL.GetVertexAttribiv((uint)element.Slot, 0x8623, out var attributeSize); // GL_VERTEX_ATTRIB_ARRAY_SIZE
                GL.GetVertexAttribiv((uint)element.Slot, 0x8625, out var attributeType); // GL_VERTEX_ATTRIB_ARRAY_TYPE
                GL.GetVertexAttribiv((uint)element.Slot, 0x8624, out var attributeStride); // GL_VERTEX_ATTRIB_ARRAY_STRIDE
                GL.GetVertexAttribiv((uint)element.Slot, 0x886A, out var attributeNormalized); // GL_VERTEX_ATTRIB_ARRAY_NORMALIZED
                GL.GetVertexAttribiv((uint)element.Slot, 0x88FD, out var attributeInteger); // GL_VERTEX_ATTRIB_ARRAY_INTEGER
                if (vertexAttributes.Length > 0) vertexAttributes.Append(';');
                vertexAttributes.Append(element.Slot).Append(':').Append(enabled).Append('@').Append(attributeBuffer)
                    .Append('/').Append(attributeSize).Append('x').Append(attributeType)
                    .Append(" stride=").Append(attributeStride)
                    .Append(" normalized=").Append(attributeNormalized)
                    .Append(" integer=").Append(attributeInteger)
                    .Append(" expected=").Append(element.Elements).Append('x').Append(element.Type.ToGL())
                    .Append(" offset=").Append(element.Offset);
            }
            var maxIndex = -1;
            var invalidVertexIndices = -1;
            if (!GL.GLES && indexElementCount is > 0 and <= 4096 &&
                startIndex >= 0 && endIndex * sizeof(ushort) <= boundElementBufferBytes)
            {
                try
                {
                    var indexBytes = new byte[indexElementCount * sizeof(ushort)];
                    unsafe
                    {
                        fixed (byte* indexPtr = indexBytes)
                            GL.GetBufferSubData(GL.GL_ELEMENT_ARRAY_BUFFER, (IntPtr)(startIndex * sizeof(ushort)),
                                (IntPtr)indexBytes.Length, (IntPtr)indexPtr);
                    }
                    foreach (var index in MemoryMarshal.Cast<byte, ushort>(indexBytes))
                        maxIndex = Math.Max(maxIndex, index);
                    invalidVertexIndices = (long)baseVertex + maxIndex >= VertexCount ? 1 : 0;
                }
                catch (Exception readException)
                {
                    FLLog.Warning("GL", $"Could not read failed draw indices for diagnosis: {readException.Message}");
                }
            }
            FLLog.Error("GL", $"Indexed draw failed ({e.Message}); vao={VAO}, boundVao={boundVao}; " +
                $"elementBuffer={requestedElementBuffer}, boundElementBuffer={boundElementBuffer}; " +
                $"currentProgram={currentProgram}, linked={currentProgramLinked}, attachedShaders={currentProgramAttachedShaders}, " +
                $"validated={currentProgramValidated}, validationLog='{currentProgramValidationLog}', " +
                $"shaderAttributes=[{shaderAttributes}], shaderSamplers=[{shaderSamplers}]; " +
                $"transformFeedbackActive={transformFeedbackActive}, transformFeedbackPaused={transformFeedbackPaused}; " +
                $"attributes=[{vertexAttributes}]; " +
                $"startIndex={startIndex}, indexCount={indexElementCount}, allocatedIndices={glElements?.IndexCount ?? 0}, " +
                $"bufferBytes={boundElementBufferBytes}, mapped={boundElementBufferMapped != 0}, " +
                $"vertexBuffer={VBO}, vertexBufferBytes={vertexBufferBytes}, vertexBufferMapped={vertexBufferMapped}, " +
                $"requiredEndByte={endIndex * sizeof(ushort)}, primitive={primitiveType.GLType()}, indexType={GL.GL_UNSIGNED_SHORT}, " +
                $"baseVertex={baseVertex}, vertexCount={VertexCount}, maxIndex={maxIndex}, " +
                $"maxVertexIndex={(long)baseVertex + maxIndex}, invalidVertexIndices={invalidVertexIndices}, " +
                $"baseVertexSupported={GLExtensions.BaseVertex}, " +
                $"rangeFits={startIndex >= 0 && endIndex <= (glElements?.IndexCount ?? 0)}.");
            throw;
        }
        ctx.ShaderResourcesUsed();
    }

    public unsafe void DrawImmediateElements(PrimitiveTypes primitiveTypes, int baseVertex, ReadOnlySpan<ushort> elements)
    {
        if (elements.Length == 0) throw new InvalidOperationException("elements length can't be 0");
        EnsureBaseVertex(baseVertex);
        RenderContext.Instance.Apply();
        GLBind.VertexArray(VAO);
        var eb = GL.GenBuffer();
        GL.BindBuffer(GL.GL_ELEMENT_ARRAY_BUFFER, eb);
        fixed (ushort* ptr = &elements.GetPinnableReference())
            GL.BufferData(GL.GL_ELEMENT_ARRAY_BUFFER, (IntPtr)(elements.Length * 2), (IntPtr)ptr, GL.GL_STREAM_DRAW);
        if (GLExtensions.BaseVertex)
        {
            GL.DrawElementsBaseVertex(primitiveTypes.GLType(),elements.Length, GL.GL_UNSIGNED_SHORT, IntPtr.Zero, baseVertex);
        }
        else
        {
            GL.DrawElements(primitiveTypes.GLType(),
                elements.Length,
                GL.GL_UNSIGNED_SHORT,
                0);
        }
        GL.DeleteBuffer(eb);
        GL.BindBuffer(GL.GL_ELEMENT_ARRAY_BUFFER, glElements?.Handle ?? 0);
        ctx.ShaderResourcesUsed();
    }

    private const int STREAM_FLAGS = GL.GL_MAP_WRITE_BIT | GL.GL_MAP_INVALIDATE_BUFFER_BIT;
    private NativeBuffer? buffer;
    public IntPtr BeginStreaming()
    {
        if (isDisposed) throw new ObjectDisposedException(nameof(VertexBuffer));
        if (!streaming) throw new InvalidOperationException("not streaming buffer");
        return (IntPtr)(buffer ?? throw new InvalidOperationException("Buffer was not initialized"));
    }

    //Count is for if emulation is required
    public void EndStreaming(int count)
    {
        if (!streaming)
        {
            throw new InvalidOperationException("not streaming buffer");
        }

        if (count == 0)
        {
            return;
        }

        GL.BindBuffer(GL.GL_ARRAY_BUFFER, VBO);
        GL.BufferData(GL.GL_ARRAY_BUFFER, (IntPtr)(VertexCount * decl!.Stride), IntPtr.Zero, GL.GL_STREAM_DRAW);
        GL.BufferSubData(GL.GL_ARRAY_BUFFER, IntPtr.Zero, (IntPtr) (count * decl.Stride), (IntPtr)(buffer ?? throw new InvalidOperationException("Buffer was not initalized")));
    }

    public void Draw(PrimitiveTypes primitiveType, int primitiveCount)
    {
        if (isDisposed) throw new ObjectDisposedException(nameof(VertexBuffer));
        RenderContext.Instance.Apply ();
        EnsureBaseVertex(0);
        GLBind.VertexArray (VAO);
        if (glElements != null) {
            GL.BindBuffer(GL.GL_ELEMENT_ARRAY_BUFFER, glElements.Handle);
            int indexElementCount = primitiveType.GetArrayLength (primitiveCount);
            GL.DrawElements (primitiveType.GLType (),
                indexElementCount,
                GL.GL_UNSIGNED_SHORT,
                IntPtr.Zero
            );
        } else {
            int indexElementCount = primitiveType.GetArrayLength(primitiveCount);
            GL.DrawArrays (primitiveType.GLType (),
                0,
                indexElementCount
            );
        }
        ctx.ShaderResourcesUsed();
    }


    private void EnsureBaseVertex(int baseVertex)
    {
        if (GLExtensions.BaseVertex)
            return;
        if (baseVertex != _activeBaseVertex)
        {
            SetPointers(baseVertex);
        }
    }

    public void Draw(PrimitiveTypes primitiveType,int start, int primitiveCount)
    {
        if (isDisposed) throw new ObjectDisposedException(nameof(VertexBuffer));
        RenderContext.Instance.Apply();
        EnsureBaseVertex(0);
        GLBind.VertexArray(VAO);
        if (glElements != null)
        {
            int indexElementCount = primitiveType.GetArrayLength(primitiveCount);
            GL.DrawElements(primitiveType.GLType(),
                indexElementCount,
                GL.GL_UNSIGNED_SHORT,
                (IntPtr)(2 * start)
            );
        }
        else
        {
            int indexElementCount = primitiveType.GetArrayLength(primitiveCount);
            GL.DrawArrays(primitiveType.GLType(),
                start,
                indexElementCount
            );
        }
        ctx.ShaderResourcesUsed();
    }

    private int _activeBaseVertex = 0;


    private void SetPointers(int baseVertex)
    {
        _activeBaseVertex = baseVertex;
        IntPtr o = _activeBaseVertex * decl!.Stride;
        GLBind.VertexArray(VAO);
        GL.BindBuffer(GL.GL_ARRAY_BUFFER, VBO);
        foreach (var e in decl.Elements) {
            GL.EnableVertexAttribArray (e.Slot);
            if(e.Integer)
                GL.VertexAttribIPointer ((uint)e.Slot, e.Elements, e.Type.ToGL(), decl.Stride, o + (IntPtr)(e.Offset));
            else
                GL.VertexAttribPointer ((uint)e.Slot, e.Elements, e.Type.ToGL(), e.Normalized, decl.Stride, o + (IntPtr)(e.Offset));
        }
    }

    public void SetElementBuffer(IElementBuffer elems)
    {
        glElements = (GLElementBuffer)elems;
        GLBind.VertexArray (VAO);
        GL.BindBuffer(GL.GL_ELEMENT_ARRAY_BUFFER, glElements.Handle);
        glElements.VertexBuffers.Add(this);
    }

    internal void RefreshElementBuffer()
    {
        if (glElements is null)
        {
            throw new InvalidOperationException("Elements buffer was not initialized");
        }

        GLBind.VertexArray (VAO);
        GL.BindBuffer(GL.GL_ELEMENT_ARRAY_BUFFER, glElements.Handle);
    }

    public void UnsetElementBuffer()
    {
        GLBind.VertexArray(VAO);
        GL.BindBuffer(GL.GL_ELEMENT_ARRAY_BUFFER, 0);
        glElements?.VertexBuffers.Remove(this);
        glElements = null;
    }

    ~GLVertexBuffer()
    {
        if (!isDisposed)
        {
            FLLog.Error("GL", "VERTEX BUFFER LEAK");
        }
    }

    public void Dispose()
    {
        if (isDisposed) return;
        isDisposed = true;
        buffer?.Dispose();
        glElements?.VertexBuffers.Remove(this);
        GL.DeleteBuffer(VBO);
        GL.DeleteVertexArray (VAO);
        GLBind.VertexArray(0);
    }
}
