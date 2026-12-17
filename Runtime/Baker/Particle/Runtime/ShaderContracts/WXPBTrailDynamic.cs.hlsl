// Generated from ParticleBaker.WXPBTrailDynamic. Run Tools/Particle GPU Baker/Generate Shader Includes.

#ifndef WXPBTRAILDYNAMIC_CS_HLSL
#define WXPBTRAILDYNAMIC_CS_HLSL
CBUFFER_START(WXPBTrailDynamic)
    float4 _TrailParams;
    float4 _TrailState;
    float4x4 _TrailSimulationToWorld;
    float4x4 _TrailSimulationToView;
CBUFFER_END

#endif
