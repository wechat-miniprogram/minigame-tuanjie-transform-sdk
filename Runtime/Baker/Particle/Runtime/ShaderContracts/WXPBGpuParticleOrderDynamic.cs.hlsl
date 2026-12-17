// Generated from ParticleBaker.WXPBGpuParticleOrderDynamic. Run Tools/Particle GPU Baker/Generate Shader Includes.

#ifndef WXPBGPUPARTICLEORDERDYNAMIC_CS_HLSL
#define WXPBGPUPARTICLEORDERDYNAMIC_CS_HLSL
CBUFFER_START(WXPBGpuParticleOrderDynamic)
    float4 _WXPBSortModeParams;
    float4 _WXPBSortRangeParams;
    float4 _WXPBSortCameraPlane;
    float4 _WXPBSortPassParams;
    float4 _WXPBSortSourceParams;
    float4x4 _WXPBSortViewMotion;
    float4 _WXPBSortAtlasRect;
    float4 _WXPBSortAtlasSize;
CBUFFER_END

#endif
