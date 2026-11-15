struct Input
{
    [[vk::location(0)]] float4 Position : POSITION;
    [[vk::location(3)]] float2 TexCoord : TEXCOORD0;
};

struct Output
{
    float4 Position : SV_Position;
    float2 TexCoord : TEXCOORD0;
};

Output main(Input input)
{
    Output output;
    output.Position = input.Position;
    output.TexCoord = input.TexCoord;
    return output;
}
