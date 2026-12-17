#ifndef WXPB_BAKED_BUILTIN_COMMON_INCLUDED
#define WXPB_BAKED_BUILTIN_COMMON_INCLUDED

// Keep the playback blocks explicit on GLES3 and Metal as well as D3D.
#ifndef UNITY_ENABLE_CBUFFER
#define UNITY_ENABLE_CBUFFER
#endif
#include "UnityCG.cginc"

#ifndef UNITY_MATRIX_M
#define UNITY_MATRIX_M unity_ObjectToWorld
#endif
#ifndef UNITY_ANY_INSTANCING_ENABLED
#if defined(UNITY_INSTANCING_ENABLED) || defined(UNITY_PROCEDURAL_INSTANCING_ENABLED) || defined(UNITY_STEREO_INSTANCING_ENABLED)
#define UNITY_ANY_INSTANCING_ENABLED 1
#else
#define UNITY_ANY_INSTANCING_ENABLED 0
#endif
#endif

#define TEXTURE2D(name) Texture2D name
#define TEXTURE2D_FLOAT(name) Texture2D<float4> name
#define TEXTURE2D_ARRAY(name) Texture2DArray name
#if defined(SHADER_API_GLES3) || defined(SHADER_API_METAL) || defined(SHADER_API_VULKAN) || defined(SHADER_API_SWITCH)
#define TEXTURE2D_ARRAY_FLOAT(name) Texture2DArray_float name
#else
#define TEXTURE2D_ARRAY_FLOAT(name) Texture2DArray name
#endif
#define SAMPLER(name) SamplerState name
#define TEXTURE2D_PARAM(textureName, samplerName) Texture2D textureName, SamplerState samplerName
#define TEXTURE2D_ARGS(textureName, samplerName) textureName, samplerName
#define SAMPLE_TEXTURE2D(textureName, samplerName, uv) textureName.Sample(samplerName, uv)
#define SAMPLE_TEXTURE2D_LOD(textureName, samplerName, uv, lod) textureName.SampleLevel(samplerName, uv, lod)
#define LOAD_TEXTURE2D(textureName, coord) textureName.Load(int3(coord, 0))
#define LOAD_TEXTURE2D_ARRAY(textureName, coord, slice) textureName.Load(int4(coord, slice, 0))

float3 TransformObjectToWorld(float3 position) { return mul(unity_ObjectToWorld, float4(position, 1)).xyz; }
float3 TransformWorldToObject(float3 position) { return mul(unity_WorldToObject, float4(position, 1)).xyz; }
float4 TransformObjectToHClip(float3 position) { return UnityObjectToClipPos(position); }
float4 TransformWorldToHClip(float3 position) { return UnityWorldToClipPos(position); }
float3 TransformWorldToView(float3 position) { return mul(UNITY_MATRIX_V, float4(position, 1)).xyz; }
float3 TransformWorldToObjectDir(float3 direction) { return normalize(mul((float3x3)unity_WorldToObject, direction)); }
float3 TransformWorldToObjectNormal(float3 normal) { return normalize(mul(normal, (float3x3)unity_ObjectToWorld)); }
float3 GetCameraPositionWS() { return _WorldSpaceCameraPos; }
float3 GetViewForwardDir() { return -UNITY_MATRIX_V[2].xyz; }
float4x4 GetWorldToViewMatrix() { return UNITY_MATRIX_V; }
float GetOddNegativeScale() { return unity_WorldTransformParams.w; }
float3 SRGBToLinear(float3 color)
{
    return float3(GammaToLinearSpaceExact(color.r), GammaToLinearSpaceExact(color.g), GammaToLinearSpaceExact(color.b));
}

float ComputeFogFactor(float clipSpaceZ)
{
    #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
        UNITY_CALC_FOG_FACTOR(clipSpaceZ);
        return saturate(unityFogFactor);
    #else
        return 1.0;
    #endif
}

half3 MixFogColor(half3 color, half3 fogColor, float fogFactor)
{
    return lerp(fogColor, color, fogFactor);
}

half3 MixFog(half3 color, float fogFactor)
{
    return MixFogColor(color, unity_FogColor.rgb, fogFactor);
}

#if defined(SOFTPARTICLES_ON)
UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
float SampleSceneDepth(float2 uv) { return SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv); }
#endif

#endif
