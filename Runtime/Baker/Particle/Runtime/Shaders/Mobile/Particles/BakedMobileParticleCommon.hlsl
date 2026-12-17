#ifndef WXPB_BAKED_MOBILE_PARTICLE_COMMON_INCLUDED
#define WXPB_BAKED_MOBILE_PARTICLE_COMMON_INCLUDED

#include "../../Includes/WXPBShaderProperties.generated.hlsl"

// Mobile source formulas are independent of the Legacy Tint/2x paths.
// Reuse only geometry, frame/slot decoding and the isolated Atlas sampler.
#if defined(WXPB_MOBILE_BUILTIN)
    #include "../../Includes/BakedBuiltinCommon.hlsl"
#else
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #if defined(WXPB_MOBILE_VERTEX_LIT)
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #endif
#endif
#include "../../Includes/BakedUrpSurfaceVertex.hlsl"

TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
CBUFFER_START(UnityPerMaterial)
    WXPB_DECLARE_ATLAS_SAMPLING;
    WXPB_DECLARE_ATLAS_LOD;
    float4 _MainTex_TexelSize;
    half4 _EmisColor;
    WXPB_DECLARE_NOISE_STRENGTH;
CBUFFER_END

#include "../../Includes/BakedAtlasSampling.hlsl"
#include "../../Includes/BakedNoise.hlsl"

struct WXPBMobileVaryings
{
    float4 positionCS : SV_POSITION;
    float2 atlasUV : TEXCOORD0;
#if defined(WXPB_MOBILE_VERTEX_LIT)
    half4 primary : COLOR;
#else
    nointerpolation half4 primary : COLOR;
#endif
    float fogFactor : TEXCOORD1;
};

#if defined(WXPB_MOBILE_VERTEX_LIT) && !defined(WXPB_MOBILE_BUILTIN)
half3 WXPBMobileDiffuse(Light light, half3 normalWS, uint renderingLayers)
{
    #if defined(_LIGHT_LAYERS)
        if (!IsMatchingLightLayer(light.layerMask, renderingLayers)) return 0;
    #endif
    // The source has no specular or shadow pass. Do not add PBR or shadow fading.
    return light.color * light.distanceAttenuation * saturate(dot(normalWS, light.direction));
}

half3 WXPBMobileVertexLighting(float3 positionWS, half3 normalWS, float4 positionCS)
{
    // Same ambient input as Built-in ShadeVertexLightsFull. URP light selection
    // and distance attenuation remain an explicitly reported approximation.
    uint renderingLayers = GetMeshRenderingLayer();
    half3 lighting = UNITY_LIGHTMODEL_AMBIENT.rgb;
    lighting += WXPBMobileDiffuse(GetMainLight(), normalWS, renderingLayers);
    #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
        // Deliberately evaluate additional lights at vertices even when the
        // URP asset requests per-pixel lighting: this source is VertexLit.
        InputData inputData = (InputData)0;
        inputData.positionWS = positionWS;
        // Here positionCS is clip-space, not the fragment SV_POSITION pixel value.
        float4 screenPosition = ComputeScreenPos(positionCS);
        inputData.normalizedScreenSpaceUV = screenPosition.xy / screenPosition.w;
        #if USE_FORWARD_PLUS
            for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
            {
                FORWARD_PLUS_SUBTRACTIVE_LIGHT_CHECK
                lighting += WXPBMobileDiffuse(GetAdditionalLight(lightIndex, positionWS), normalWS, renderingLayers);
            }
        #endif
        uint lightCount = GetAdditionalLightsCount();
        LIGHT_LOOP_BEGIN(lightCount)
            lighting += WXPBMobileDiffuse(GetAdditionalLight(lightIndex, positionWS), normalWS, renderingLayers);
        LIGHT_LOOP_END
    #endif
    return lighting;
}
#endif

WXPBMobileVaryings WXPBMobileVert(WXPBSurfaceAttributes input)
{
    UNITY_SETUP_INSTANCE_ID(input);
    WXPBMobileVaryings output = (WXPBMobileVaryings)0;
    float3 positionOS, normalOS;
    float4 tangentOS;
    float2 sourceUV;
    half4 particleColor;
    if (!WXPBReconstructUrpSurfaceVertex(input.topology, positionOS, normalOS, tangentOS, sourceUV, particleColor))
    {
        output.positionCS = float4(0, 0, -1, 0);
        return output;
    }
    float3 positionWS = TransformObjectToWorld(positionOS);
    output.positionCS = TransformWorldToHClip(positionWS);
    // Row3 already contains source ST and Atlas placement. The vertex bridge
    // returned its inverse for native URP surfaces; restore placement, not ST.
    output.atlasUV = (WXPB_PROP_ATLAS_PIXELS.xy + sourceUV * WXPB_PROP_ATLAS_PIXELS.zw) / WXPB_PROP_ATLAS_SIZE.xy;
    output.primary = particleColor;
    #if defined(WXPB_MOBILE_VERTEX_LIT)
        // ColorMaterial AmbientAndDiffuse: emission is added after particle RGB
        // modulates lighting; emission alpha does not replace diffuse alpha.
        #if !defined(WXPB_MOBILE_BUILTIN)
            half3 normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(normalOS));
            half3 vertexLight = WXPBMobileVertexLighting(positionWS, normalWS, output.positionCS);
        #else
            half3 vertexLight = ShadeVertexLightsFull(float4(positionOS, 1), normalOS, 4, true);
        #endif
        output.primary.rgb = saturate(particleColor.rgb * vertexLight + _EmisColor.rgb);
    #endif
    output.fogFactor = ComputeFogFactor(output.positionCS.z);
    return output;
}

half4 WXPBMobileFrag(WXPBMobileVaryings input) : SV_Target
{
    // Native SetTexture combine texture * primary. No legacy tint or 2x gain.
    half4 color = WXPBSampleAtlas(input.atlasUV) * input.primary;
    color.rgb = WXPBApplyNoiseOverlay(color.rgb, input.atlasUV, WXPB_PROP_TIME_PARAM.z, WXPB_PROP_NOISE_STRENGTH);
    // All three sources explicitly use black fog, including Alpha Blended.
    color.rgb = MixFogColor(color.rgb, half3(0, 0, 0), input.fogFactor);
    return color;
}

#endif
