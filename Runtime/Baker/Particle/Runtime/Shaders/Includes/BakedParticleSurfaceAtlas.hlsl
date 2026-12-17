#ifndef WXPB_PARTICLE_SURFACE_ATLAS_INCLUDED
#define WXPB_PARTICLE_SURFACE_ATLAS_INCLUDED
// URP pass headers use these shared particle Varyings even when Atlas sampling
// is disabled. Keep the common input independent from the optional Atlas path.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesInput.hlsl"
#ifdef WXPB_PARTICLE_ATLAS
#include "BakedAtlasTile.hlsl"
#include "WXPBShaderProperties.generated.hlsl"

#define WXPB_MAIN_ATLAS_PLACEMENT_DECLARED
WXPB_DECLARE_ATLAS_PIXELS;
WXPB_DECLARE_ATLAS_SAMPLING;
WXPB_DECLARE_ATLAS_LOD;
WXPB_DECLARE_ATLAS_SIZE;
WXPB_DECLARE_EMISSION_ATLAS_PIXELS;
WXPB_DECLARE_EMISSION_ATLAS_SAMPLING;
WXPB_DECLARE_EMISSION_ATLAS_LOD;
WXPB_DECLARE_EMISSION_ATLAS_SIZE;
WXPB_DECLARE_NORMAL_ATLAS_PAGE;
WXPB_DECLARE_NORMAL_ATLAS_PIXELS;
WXPB_DECLARE_NORMAL_ATLAS_SAMPLING;
WXPB_DECLARE_NORMAL_ATLAS_LOD;
WXPB_DECLARE_NORMAL_ATLAS_SIZE;
WXPB_DECLARE_METALLIC_ATLAS_PIXELS;
WXPB_DECLARE_METALLIC_ATLAS_SAMPLING;
WXPB_DECLARE_METALLIC_ATLAS_LOD;
WXPB_DECLARE_METALLIC_ATLAS_SIZE;

SAMPLER(sampler_WXPBNormalAtlasPage);

#if defined(WXPB_BASE_ATLAS_ARRAY) && defined(WXPB_PACKED_ATLAS)
WXPB_DECLARE_BASE_ATLAS_ARRAY;
WXPB_DECLARE_BASE_ATLAS_ARRAY_SAMPLER;

half4 WXPBSampleBaseAtlasLayer(WXPBAtlasTile tile, float2 uv)
{
    float2 pageSize = WXPB_PROP_ATLAS_SIZE.xy;
    float2 scale = tile.pixels.zw / pageSize;
    float2 pageUV = WXPBAtlasTileUV(tile, pageSize, uv);
    // The array ends at the Bake-approved mip. Hardware clamps LOD to that chain.
    return SAMPLE_TEXTURE2D_ARRAY_GRAD(WXPB_PROP_BASE_ATLAS_ARRAY, WXPB_SAMPLER_BASE_ATLAS_ARRAY,
        pageUV, WXPB_PROP_ATLAS_LOD.z, ddx(uv) * scale, ddy(uv) * scale);
}
#endif

half4 WXPBParticlePageBlend(TEXTURE2D_PARAM(page, pageSampler), WXPBAtlasTile tile, float2 pageSize, float nativePage, float2 uv, float3 blendUv)
{
#ifdef WXPB_PACKED_ATLAS
    // Packed 2D pages have one mip. Packed mip chains use the Base Map array path.
    if (nativePage == 0)
    {
        half4 first = WXPBSampleTile(TEXTURE2D_ARGS(page, pageSampler), tile, pageSize, uv);
        #ifdef _FLIPBOOKBLENDING_ON
            half4 second = WXPBSampleTile(TEXTURE2D_ARGS(page, pageSampler), tile, pageSize, blendUv.xy);
            return lerp(first, second, half(blendUv.z));
        #else
            return first;
        #endif
    }
#endif
    half4 first = SAMPLE_TEXTURE2D(page, pageSampler, uv);
    #ifdef _FLIPBOOKBLENDING_ON
        half4 second = SAMPLE_TEXTURE2D(page, pageSampler, blendUv.xy);
        return lerp(first, second, half(blendUv.z));
    #else
        return first;
    #endif
}

half4 WXPBBlendBase(TEXTURE2D_PARAM(page, pageSampler), float2 uv, float3 blendUv)
{
    WXPBAtlasTile tile = { WXPB_PROP_ATLAS_PIXELS, WXPB_PROP_ATLAS_SAMPLING };
#if defined(WXPB_BASE_ATLAS_ARRAY) && defined(WXPB_PACKED_ATLAS)
    half4 first = WXPBSampleBaseAtlasLayer(tile, uv);
    #ifdef _FLIPBOOKBLENDING_ON
        half4 second = WXPBSampleBaseAtlasLayer(tile, blendUv.xy);
        return lerp(first, second, half(blendUv.z));
    #else
        return first;
    #endif
#else
    return WXPBParticlePageBlend(TEXTURE2D_ARGS(page, pageSampler), tile, WXPB_PROP_ATLAS_SIZE.xy, WXPB_PROP_ATLAS_LOD.w, uv, blendUv);
#endif
}

half4 WXPBBlendEmission(TEXTURE2D_PARAM(page, pageSampler), float2 uv, float3 blendUv)
{
    WXPBAtlasTile tile = { WXPB_PROP_EMISSION_ATLAS_PIXELS, WXPB_PROP_EMISSION_ATLAS_SAMPLING };
    if (tile.pixels.z <= 0) return 1; // native white default for an unassigned slot
    return WXPBParticlePageBlend(TEXTURE2D_ARGS(page, pageSampler), tile, WXPB_PROP_EMISSION_ATLAS_SIZE.xy, WXPB_PROP_EMISSION_ATLAS_LOD.w, uv, blendUv);
}

half4 WXPBBlendNormal(TEXTURE2D_PARAM(page, pageSampler), float2 uv, float3 blendUv)
{
    WXPBAtlasTile tile = { WXPB_PROP_NORMAL_ATLAS_PIXELS, WXPB_PROP_NORMAL_ATLAS_SAMPLING };
    // Repackage canonical linear RGB for URP's native SampleNormalTS decoder.
    half4 value = tile.pixels.z > 0 ? WXPBParticlePageBlend(TEXTURE2D_ARGS(WXPB_PROP_NORMAL_ATLAS_PAGE, sampler_WXPBNormalAtlasPage), tile, WXPB_PROP_NORMAL_ATLAS_SIZE.xy, WXPB_PROP_NORMAL_ATLAS_LOD.w, uv, blendUv) : half4(0.5, 0.5, 1, 1);
    if (WXPB_PROP_NORMAL_ATLAS_SIZE.z > 0) return value; // This page retains the source normal encoding.
    #if defined(UNITY_ASTC_NORMALMAP_ENCODING)
        return half4(1, value.g, value.b, value.r);
    #else
        return half4(value.rgb, 1);
    #endif
}

half4 WXPBBlendMetallic(TEXTURE2D_PARAM(page, pageSampler), float2 uv, float3 blendUv)
{
    WXPBAtlasTile tile = { WXPB_PROP_METALLIC_ATLAS_PIXELS, WXPB_PROP_METALLIC_ATLAS_SAMPLING };
    if (tile.pixels.z <= 0) return 1; // native white default for an unassigned slot
    return WXPBParticlePageBlend(TEXTURE2D_ARGS(page, pageSampler), tile, WXPB_PROP_METALLIC_ATLAS_SIZE.xy, WXPB_PROP_METALLIC_ATLAS_LOD.w, uv, blendUv);
}

// The native declaration of BlendTexture accepts a texture/sampler parameter pair.
// Import it before adapting the call sites. Unity and desktop C preprocessors
// expand TEXTURE2D_PARAM differently when a token-paste is applied to it.
half4 WXPBParticleBaseColor();
#define _BaseColor WXPBParticleBaseColor()
#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Particles.hlsl"
#undef _BaseColor

half3 WXPBParticleNormalTS(float2 uv, float3 blendUv, TEXTURE2D_PARAM(page, pageSampler), half scale = 1)
{
    #ifdef _NORMALMAP
        half4 packed = WXPBBlendNormal(TEXTURE2D_ARGS(page, pageSampler), uv, blendUv);
        #if BUMP_SCALE_NOT_SUPPORTED
            return UnpackNormal(packed);
        #else
            return UnpackNormalScale(packed, scale);
        #endif
    #else
        return half3(0, 0, 1);
    #endif
}

#define SampleNormalTS WXPBParticleNormalTS
#define WXPB_BLEND_SLOT_albedoMap WXPBBlendBase
#define WXPB_BLEND_SLOT__BaseMap WXPBBlendBase
#define WXPB_BLEND_SLOT__EmissionMap WXPBBlendEmission
#define WXPB_BLEND_SLOT__MetallicGlossMap WXPBBlendMetallic
// The remaining URP calls all pass TEXTURE2D_ARGS; expand it before selecting
// the sample function by the unqualified texture name.
#define WXPB_BLEND_EXPANDED(page, pageSampler, uv, blendUv) WXPB_BLEND_SLOT_##page(page, pageSampler, uv, blendUv)
#define BlendTexture(binding, uv, blendUv) WXPB_BLEND_EXPANDED(binding, uv, blendUv)
#endif

#ifdef WXPB_PARTICLES_LIT_INPUT
    #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesLitInput.hlsl"
#else
    #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesUnlitInput.hlsl"
    #if defined(_DISTORTION_ON)
    half3 WXPBUnlitDistortion(float4 albedo, float3 normal, half strength, half blend, float4 projection)
    {
        // URP weights albedo by saturate(alpha - blend). On mobile its HDR RGB
        // can already be infinite, so discard it before the zero-weight lerp.
        if (albedo.a <= blend)
            albedo.rgb = 0;
        return Distortion(albedo, normal, strength, blend, projection);
    }
    #define Distortion WXPBUnlitDistortion
    #endif
#endif

#ifdef WXPB_PARTICLE_ATLAS
// Read the original UnityPerMaterial member after the native input declares it.
half4 WXPBParticleBaseColor() { return _BaseColor; }
#endif
#endif
