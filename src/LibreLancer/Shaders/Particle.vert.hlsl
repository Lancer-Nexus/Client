#include "includes/Camera.hlsl"

// UBO: So must be aligned to 16
// 64 byte struct, can draw up to 256 per draw call/binding.
struct Particle
{
    float3 position;
    uint color;
    // XYZ: Normal, W: Rotation
    float3 normal;
    float rotate;
    // X: Left, Y: Top, Z: Right, W: Bottom
    float4 texCoords;
    //
    float2 halfSize; // XY + padding
    int motionBlurEnabled;
    float _pad1;
};

cbuffer ParticleParameters : register(b3, UNIFORM_SPACE)
{
    // 0 = basic
    // 1 = rect
    // 2 = perp
    int Type;
};

// Technically an SSBO, but we use UBOs to emulate this for GL3.0
StructuredBuffer<Particle> Particles : register(t9, TEXTURE_SPACE);

struct Output
{
    float2 texCoord : TEXCOORD0;
    float4 color : TEXCOORD1;
    float viewDepth : TEXCOORD2;
    float4 position : SV_Position;
};

float4 DiffuseToFloat4(uint inCol)
{
    float a = ((inCol & 0xff000000) >> 24);
    float b = ((inCol & 0xff0000) >> 16);
    float g = ((inCol & 0xff00) >> 8);
    float r = ((inCol & 0xff));
    return float4(r,g,b,a)/255.0;
}


Output main(int vertexID: SV_VertexID)
{
    const int index = vertexID / 6;
    const Particle particle = Particles[index];
    const int indices[6] = {0, 1, 2, 1, 3, 2};
    int vertex = indices[vertexID % 6];


    float3 p = particle.position;
    float4 color = DiffuseToFloat4(particle.color);

    float3 right;
    float3 up;
    float stretchVel;
    float3 toCamera;

    if (Type == 0)
    {
        if (!particle.motionBlurEnabled)
        {
            // Basic
            right = float3(
                View[0][0],
                View[1][0],
                View[2][0]
            );
            up = float3(
                View[0][1],
                View[1][1],
                View[2][1]
            );
        }
        else
        {
            //For motion blur the particle is aligned to the velocity vector (here passed via particle.normal) and stretched accordingly, while still being parallel to the screen.

            toCamera = normalize(CameraPosition - p);
            float velocity = length(particle.normal);
            if (velocity > 0.0001)
            {
                float3 velocityDirection = particle.normal / velocity;
                right = cross(velocityDirection, toCamera);
                // The cross-product length is |sin(angle)| for unit vectors.
                // It avoids the atan2/sin pair and stays finite when velocity
                // points directly toward or away from the camera.
                float stretchFactor = length(right);
                stretchVel = velocity * 0.03 * stretchFactor;

                float rightLengthSquared = dot(right, right);
                if (rightLengthSquared <= 1e-8)
                {
                    float3 cameraRight = float3(View[0][0], View[1][0], View[2][0]);
                    right = cameraRight - toCamera * dot(cameraRight, toCamera);
                    rightLengthSquared = dot(right, right);
                    if (rightLengthSquared <= 1e-8)
                    {
                        float3 cameraUp = float3(View[0][1], View[1][1], View[2][1]);
                        right = cameraUp - toCamera * dot(cameraUp, toCamera);
                        rightLengthSquared = dot(right, right);
                    }
                }

                // Build a finite orthonormal basis even for zero/near-zero cross products.
                right *= rsqrt(max(rightLengthSquared, 1e-8));
                up = normalize(cross(toCamera, right));
                toCamera = normalize(cross(right, up));
            }
            else
            {
                // A zero-velocity particle has no motion direction to align to.
                right = float3(View[0][0], View[1][0], View[2][0]);
                up = float3(View[0][1], View[1][1], View[2][1]);
                stretchVel = 0.0;
            }
        }
    }
    else if (Type == 1)
    {
        // Rect - aligned to the normal
        right = normalize(particle.normal);
        float3 toCamera = normalize(CameraPosition - p);
        up = cross(toCamera, right);
        float upLength = length(up);
        if (upLength <= 0.0001)
        {
            float3 cameraRight = float3(View[0][0], View[1][0], View[2][0]);
            up = cameraRight - right * dot(cameraRight, right);
            upLength = length(up);
        }
        up /= max(upLength, 0.0001);
    }
    else if (Type == 2)
    {
        // Perp billboards face along the particle direction and stay upright.
        // A vertical or zero direction needs a fallback axis to keep the basis valid.
        float3 perpNormal = particle.normal;
        float normalLengthSquared = dot(perpNormal, perpNormal);
        if (normalLengthSquared <= 1e-8)
        {
            perpNormal = float3(0.0, 0.0, 1.0);
        }
        else
        {
            perpNormal *= rsqrt(normalLengthSquared);
        }
        float3 referenceAxis = abs(perpNormal.y) < 0.999
            ? float3(0.0, 1.0, 0.0)
            : float3(1.0, 0.0, 0.0);
        right = normalize(cross(perpNormal, referenceAxis));
        up = normalize(cross(right, perpNormal));
    }

    float3 position;
    float sideX = (vertex & 1) != 0 ? 1.0 : -1.0;
    float sideY = (vertex & 2) != 0 ? 1.0 : -1.0;

    if (particle.motionBlurEnabled && (Type == 0))
    {
        //Create rotation matrix for particle alignment to the velocity vector
        float3x3 rotmat=float3x3(right, up, toCamera);
        // Each invocation computes only its own corner instead of rebuilding
        // all four corners for each of the six triangle-list vertices.
        float localY = sideY * particle.halfSize.y;
        if (sideY < 0.0)
            localY -= stretchVel;
        float3 quadPosition = float3(sideX * particle.halfSize.x, localY, 0.0);
        position = p + mul(quadPosition, rotmat);
    }
    else
    {
        float s, c;
        sincos(particle.rotate, s, c);
        float3 vUp = (c * right - s * up) * particle.halfSize.x;
        float3 vRight = (s * right + c * up) * particle.halfSize.y;
        position = p + (sideX * vRight) + (sideY * vUp);
    }

    float2 uv = float2(
        (vertex & 1) != 0 ? particle.texCoords.z : particle.texCoords.x,
        (vertex & 2) != 0 ? particle.texCoords.y : particle.texCoords.w);

    Output output;
    output.position = mul(float4(position, 1.0), ViewProjection);
    output.viewDepth = abs(mul(float4(position, 1.0), View).z);
    output.texCoord = uv;
    output.color = color;
    return output;
}
