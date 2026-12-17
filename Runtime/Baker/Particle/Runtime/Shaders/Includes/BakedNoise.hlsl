#ifndef WXPB_NOISE_INCLUDED
#define WXPB_NOISE_INCLUDED

#include "WXPBShaderProperties.generated.hlsl"

// Optional color overlay, not a reconstruction of ParticleSystem.NoiseModule.
// The caller keeps _NoiseStrength in its UnityPerMaterial buffer.
WXPB_DECLARE_NOISE_TEX;
WXPB_DECLARE_NOISE_TEX_SAMPLER;

half3 WXPBApplyNoiseOverlay(half3 color, float2 uv, float noiseTime, float strength)
{
#if defined(NOISE_ON)
    float2 noiseUV = uv * 3.0 + noiseTime;
    half noiseValue = SAMPLE_TEXTURE2D(WXPB_PROP_NOISE_TEX, WXPB_SAMPLER_NOISE_TEX, noiseUV).r * 2.0 - 1.0;
    color += noiseValue * strength * 0.1;
#endif
    return color;
}

#endif
