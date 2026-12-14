using System;
using System.Collections.Generic;
using System.Numerics;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Shaders;

namespace LibreLancer.Render.Materials;

public enum ParticleDrawKind
{
    Basic,
    Rect,
    Perp
}

public class ParticleMaterial(StorageBuffer buffer) : RenderMaterial(null)
{
    public List<(Texture texture, ushort blendMode, ParticleDrawKind drawKind, int drawStart, int drawCount)> Parameters = [];

    public StorageBuffer Buffer = buffer;


    public int AddParameters(Texture texture, ushort blendMode, ParticleDrawKind drawKind, int drawStart, int drawCount)
    {
        Parameters.Add((texture, blendMode, drawKind, drawStart, drawCount));
        return Parameters.Count - 1;
    }

    public override void Use(RenderContext rstate, IVertexType vertextype, ref Lighting lights, int userData)
    {
        var shader = AllShaders.Particle.Get(0);
        rstate.Textures[0] = Parameters[userData].texture;
        rstate.Samplers[0] = new SamplerState(rstate.PreferredFilterLevel, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
        rstate.Textures[1] = RenderMaterial.ParticleSceneDepthTexture ?? Parameters[userData].texture;
        rstate.Samplers[1] = new SamplerState(TextureFiltering.Nearest, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
        var softness = RenderMaterial.ParticleSceneDepthTexture == null ? 0f : RenderMaterial.ParticleSoftness;
        var softParameters = new Vector4(softness,
            1f / Math.Max(1, RenderMaterial.ParticleSceneDepthTexture?.Width ?? 1),
            1f / Math.Max(1, RenderMaterial.ParticleSceneDepthTexture?.Height ?? 1), 0f);
        shader.SetUniformBlock(4, ref softParameters);
        var depthViewport = new Vector4(RenderMaterial.ParticleSceneDepthViewportOrigin, 0f, 0f);
        shader.SetUniformBlock(5, ref depthViewport);
        var dk = Parameters[userData].drawKind;
        shader.SetUniformBlock(3, ref dk);
        rstate.BlendMode = Parameters[userData].blendMode;
        rstate.Shader = shader;
        Buffer.BindTo(9, Parameters[userData].drawStart,  Parameters[userData].drawCount);
    }

    public override bool IsTransparent => true;

    public override bool DisableCull => true;
}
