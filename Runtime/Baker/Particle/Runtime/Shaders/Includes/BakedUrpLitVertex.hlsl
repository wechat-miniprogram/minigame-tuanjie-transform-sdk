#ifndef WXPB_BAKED_URP_LIT_VERTEX_INCLUDED
#define WXPB_BAKED_URP_LIT_VERTEX_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
#include "BakedUrpSurfaceVertex.hlsl"
#define WXPBLitAttributes WXPBSurfaceAttributes

bool WXPBReconstructLitVertex(float3 topology, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 sourceUV)
{
    half4 unusedParticleColor; // Ordinary surfaces do not consume particle COLOR.
    return WXPBReconstructUrpSurfaceVertex(topology, positionOS, normalOS, tangentOS, sourceUV, unusedParticleColor);
}

#endif
