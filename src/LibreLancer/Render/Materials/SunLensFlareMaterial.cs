using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Resources;
using LibreLancer.Shaders;
using LibreLancer.Utf.Mat;

namespace LibreLancer.Render.Materials;

internal sealed class SunLensFlareMaterial : RenderMaterial
{
    private readonly string texture;

    public SunLensFlareMaterial(ResourceManager resources, string texture) : base(resources)
    {
        this.texture = texture;
    }

    public override void Use(RenderContext rstate, IVertexType vertextype, ref Lighting lights, int userData)
    {
        BindTexture(rstate, 0, texture, 0, SamplerFlags.Default);
        rstate.BlendMode = BlendMode.Additive;
        rstate.Shader = AllShaders.SunSpine.Get(0);
    }

    public override bool IsTransparent => true;
    public override bool DisableCull => true;
}
