using System;
using System.Collections.Generic;
using System.Numerics;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Shaders;

namespace LibreLancer.Render.Materials;


public class ParticleBeamMaterial(StorageBuffer buffer) : RenderMaterial(null)
{
    public List<(Texture texture, ushort blendMode, bool rotate, int drawStart, int drawCount)> Parameters = [];

    public StorageBuffer Buffer = buffer;


    public int AddParameters(Texture texture, ushort blendMode, bool rotate, int drawStart, int drawCount)
    {
        Parameters.Add((texture, blendMode, rotate, drawStart, drawCount));
        return Parameters.Count - 1;
    }

    public override void Use(RenderContext rstate, IVertexType vertextype, ref Lighting lights, int userData)
    {
        var shader = AllShaders.ParticleBeam.Get(0);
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
        int dk = Parameters[userData].rotate ? 1 : 0;
        shader.SetUniformBlock(3, ref dk);
        rstate.BlendMode = Parameters[userData].blendMode;
        rstate.Shader = shader;
        Buffer.BindTo(9, Parameters[userData].drawStart,  Parameters[userData].drawCount);
    }

    public override bool IsTransparent => true;

    public override bool DisableCull => true;
}
