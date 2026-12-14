cbuffer ClearParameters : register(b3, UNIFORM_SPACE)
{
    float4 ClearColor;
    float ClearDepth;
}

struct ClearOutput
{
    float4 Color : SV_Target0;
    float Depth : SV_Depth;
};

ClearOutput main()
{
    ClearOutput output;
    output.Color = ClearColor;
    output.Depth = ClearDepth;
    return output;
}
