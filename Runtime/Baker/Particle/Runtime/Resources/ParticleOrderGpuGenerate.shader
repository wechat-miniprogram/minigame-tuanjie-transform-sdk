// Each pass has exactly one sampler layout, shared by every keyword combination.
Shader "Hidden/ParticleBaker/ParticleOrderGpuGenerate"
{
    SubShader
    {
        Tags { "WXPBLifetimeOrder"="RemainingRaw" }
        ZTest Always
        ZWrite Off
        Cull Off
        Blend Off

        Pass
        {
            Name "SortAtlasGenerateBatch4"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma require integers
            #pragma vertex WXPBSortAtlasGenerateBatchVertex
            #pragma fragment WXPBSortAtlasGenerateBatch
            #define WXPB_GENERATE_SLOTS 4
            #include "../Shaders/Includes/ParticleOrderAtlasGenerateBatch.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "SortAtlasGenerateBatch8"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma require integers
            #pragma vertex WXPBSortAtlasGenerateBatchVertex
            #pragma fragment WXPBSortAtlasGenerateBatch
            #define WXPB_GENERATE_SLOTS 8
            #include "../Shaders/Includes/ParticleOrderAtlasGenerateBatch.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "SortAtlasGenerateBatch16"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma require integers
            #pragma vertex WXPBSortAtlasGenerateBatchVertex
            #pragma fragment WXPBSortAtlasGenerateBatch
            #define WXPB_GENERATE_SLOTS 16
            #include "../Shaders/Includes/ParticleOrderAtlasGenerateBatch.hlsl"
            ENDHLSL
        }
    }
    Fallback Off
}
