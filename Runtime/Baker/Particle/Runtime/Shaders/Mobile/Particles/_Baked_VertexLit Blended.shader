// Mobile/Particles/VertexLit Blended: ColorMaterial AmbientAndDiffuse + emission.
// URP light selection/attenuation is approximate; reported by the source adapter.
Shader "Mobile/Particles/_Baked_VertexLit Blended"
{
    Properties
    {
        _EmisColor("Emissive Color", Color) = (.2,.2,.2,0)
        [HideInInspector] _MainTex("Particle Atlas", 2D) = "white" {}
        [HideInInspector] _payload("Particle Payload", 2DArray) = "black" {} // WXPB-GENERATED:Payload:0
        [HideInInspector] _WXPBScaleBias("Baked Decode", Vector) = (0,1,0,0) // WXPB-GENERATED:ScaleBias:1
        [HideInInspector] _WXPBAtlasPixels("Source Atlas Pixels", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasPixels:0
        [HideInInspector] _WXPBAtlasSize("Logical Atlas Size", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasSize:0
        [HideInInspector] _WXPBAtlasSampling("Source Atlas Sampling", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasSampling:0
        [HideInInspector] _WXPBAtlasLod("Source Atlas LOD", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasLod:0
        [HideInInspector] _WXPBScreenSize("Source Screen Size Limits", Vector) = (-1,-1,0,0) // WXPB-GENERATED:ScreenSize:0
        [HideInInspector] _WXPBVertexColorEnabled("Source Color Stream", Float) = 1 // WXPB-GENERATED:VertexColorEnabled:0
        [HideInInspector] _MaterialProfile("Material Profile", Float) = 16
        [HideInInspector] _SrcBlend("Src Blend", Float) = 5
        [HideInInspector] _DstBlend("Dst Blend", Float) = 10
        [HideInInspector] _SrcBlendAlpha("Src Blend Alpha", Float) = 5
        [HideInInspector] _DstBlendAlpha("Dst Blend Alpha", Float) = 10
        [HideInInspector] _BlendOp("Blend Op", Float) = 0
        [HideInInspector] _ZWrite("Z Write", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 0
        [HideInInspector] _ColorMask("Color Mask", Float) = 15
        _NoiseTex("Noise Texture", 2D) = "white" {} // WXPB-GENERATED:NoiseTex:0
        _NoiseStrength("Noise Strength", Range(0,1)) = 0 // WXPB-GENERATED:NoiseStrength:1
    }
    SubShader
    {
        HLSLINCLUDE
        #define WXPB_USE_PLAYBACK_CBUFFER 1
        ENDHLSL

        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" "DisableBatching"="True" }
        BlendOp [_BlendOp]
        Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]
        ZWrite [_ZWrite]
        Cull [_Cull]
        ColorMask [_ColorMask]
        Pass
        {
            Name "BakedParticle"
            Tags { "LightMode"="Vertex" }
            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #pragma target 3.5
            #pragma vertex WXPBMobileVert
            #pragma shader_feature_local _ WXPB_PACKED_ATLAS
            #pragma fragment WXPBMobileFrag
            #pragma multi_compile_fog
            #pragma shader_feature_local _ NOISE_ON
            #define WXPB_MOBILE_VERTEX_LIT 1
            #define WXPB_MOBILE_BUILTIN 1
            #include "BakedMobileParticleCommon.hlsl"
            ENDHLSL
        }
    }
    FallBack Off
    CustomEditor "ParticleBaker.Editor.BakedParticleShaderGUI"
}
