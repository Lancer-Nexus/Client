using System;
using System.Numerics;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Resources;
using LibreLancer.Shaders;
using LibreLancer.Utf.Mat;

namespace LibreLancer.Render.Materials;

public class ProjectileMaterial : RenderMaterial
{
    public ProjectileMaterial(ResourceManager library) : base(library) { }

    public override void Use(RenderContext rstate, IVertexType vertextype, ref Lighting lights, int userData)
    {
        var shader = AllShaders.Projectile.Get(0);
        BindTexture(rstate, 0, "code_beam", 0, SamplerFlags.ClampToEdgeU | SamplerFlags.ClampToEdgeV);
        rstate.Textures[1] = RenderMaterial.ParticleSceneDepthTexture ?? rstate.Textures[0];
        rstate.Samplers[1] = new SamplerState(TextureFiltering.Nearest, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
        var softness = RenderMaterial.ParticleSceneDepthTexture == null ? 0f : RenderMaterial.ParticleSoftness;
        var softParameters = new Vector4(softness,
            1f / Math.Max(1, RenderMaterial.ParticleSceneDepthTexture?.Width ?? 1),
            1f / Math.Max(1, RenderMaterial.ParticleSceneDepthTexture?.Height ?? 1), 0f);
        shader.SetUniformBlock(4, ref softParameters);
        var depthViewport = new Vector4(RenderMaterial.ParticleSceneDepthViewportOrigin, 0f, 0f);
        shader.SetUniformBlock(5, ref depthViewport);
        rstate.BlendMode = BlendMode.Additive;
        rstate.Shader = shader;
    }

    public override bool IsTransparent => true;

    public override bool DisableCull => true;
}
