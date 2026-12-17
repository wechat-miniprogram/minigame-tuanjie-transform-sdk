// Generated from ParticleBaker.WXPBPlaybackDynamic. Run Tools/Particle GPU Baker/Generate Shader Includes.

#ifndef WXPBPLAYBACKDYNAMIC_CS_HLSL
#define WXPBPLAYBACKDYNAMIC_CS_HLSL
CBUFFER_START(WXPBPlaybackDynamic)
    float4 _TimeParam;
    float4 _PBFrameBlock;
    float4 _PBFrameBlock2;
    float4 _PBPreviousFrameBlock;
    float4 _PBPreviousFrameBlock2;
    float4 _CameraRight;
    float4 _CameraUp;
    float4 _CameraForward;
    float4 _CameraPos;
    float4 _WXPBCameraProjection;
    float4x4 _ObjectToWorld;
    float4x4 _WorldReferenceObjectToWorld;
    float4 _WXPBParticleOrderParams;
    float4 _PBBlockMapParams;
    float4 _Meta;
    float4 _BatchParams;
    float4 _WXPBSourceSpaces;
CBUFFER_END

#endif
