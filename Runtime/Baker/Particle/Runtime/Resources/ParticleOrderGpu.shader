Shader "Hidden/ParticleBaker/ParticleOrderGpu"
{
    SubShader
    {
        Tags { "WXPBLifetimeOrder"="RemainingRaw" }
        Pass
        {
            Name "SortGenerate"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma require integers
            #pragma vertex WXPBSortVertex
            #pragma fragment WXPBSortGenerate
            #include "../Shaders/Includes/ParticleOrderGpuSort.hlsl"

            WXPBSortRecordOutput WXPBSortGenerate(WXPBSortVertexOutput input)
            {
                WXPBSortRecordOutput output;
                output.record = WXPBSortGenerateRecord(
                    WXPBSortPixelCoord(input.positionCS, WXPB_PROP_SORT_PASS_PARAMS));
                return output;
            }
            ENDHLSL
        }

        Pass
        {
            Name "SortCompare"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma require integers
            #pragma vertex WXPBSortVertex
            #pragma fragment WXPBSortCompareFragment
            #include "../Shaders/Includes/ParticleOrderGpuSort.hlsl"

            WXPBSortRecordOutput WXPBSortCompareFragment(WXPBSortVertexOutput input)
            {
                WXPBSortRecordOutput output;
                output.record = WXPBSortCompareRecord(
                    WXPBSortPixelCoord(input.positionCS, WXPB_PROP_SORT_PASS_PARAMS), 0u, 4u);
                return output;
            }
            ENDHLSL
        }

        Pass
        {
            Name "SortAtlasGenerate"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma require integers
            #pragma vertex WXPBSortAtlasGenerateVertex
            #pragma fragment WXPBSortAtlasGenerate
            #include "../Shaders/Includes/ParticleOrderGpuSort.hlsl"

            WXPBSortVertexOutput WXPBSortAtlasGenerateVertex(uint vertexId : SV_VertexID)
            {
                WXPBSortVertexOutput output;
                output.positionCS = WXPBSortAtlasPosition(
                    WXPB_PROP_SORT_ATLAS_RECT.xy +
                        WXPBSortAtlasCorner(vertexId) * WXPB_PROP_SORT_ATLAS_RECT.zw,
                    WXPB_PROP_SORT_ATLAS_SIZE.xy);
                return output;
            }

            WXPBSortRecordOutput WXPBSortAtlasGenerate(WXPBSortVertexOutput input)
            {
                WXPBSortRecordOutput output;
                output.record = WXPBSortGenerateRecord(
                    uint2(floor(input.positionCS.xy) - WXPB_PROP_SORT_ATLAS_RECT.xy));
                return output;
            }
            ENDHLSL
        }

        Pass
        {
            Name "SortAtlasGenerateBatch1"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma require integers
            #pragma vertex WXPBSortAtlasGenerateBatchVertex
            #pragma fragment WXPBSortAtlasGenerateBatch
            #define WXPB_GENERATE_SLOTS 1
            #include "../Shaders/Includes/ParticleOrderAtlasGenerateBatch.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "SortAtlasCompare"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma require integers
            #pragma vertex WXPBSortAtlasVertex
            #pragma fragment WXPBSortAtlasCompare
            #include "../Shaders/Includes/ParticleOrderGpuSort.hlsl"

            struct WXPBSortAtlasVertexInput
            {
                float4 positionOS : POSITION;
                float2 region : TEXCOORD0;
            };

            struct WXPBSortAtlasVertexOutput
            {
                float4 positionCS : SV_POSITION;
                nointerpolation uint2 region : TEXCOORD0;
            };

            WXPBSortAtlasVertexOutput WXPBSortAtlasVertex(WXPBSortAtlasVertexInput input)
            {
                WXPBSortAtlasVertexOutput output;
                output.positionCS = WXPBSortAtlasPosition(input.positionOS.xy, WXPB_PROP_SORT_ATLAS_SIZE.xy);
                output.region = (uint2)input.region;
                return output;
            }

            WXPBSortRecordOutput WXPBSortAtlasCompare(WXPBSortAtlasVertexOutput input)
            {
                WXPBSortRecordOutput output;
                output.record = WXPBSortCompareRecord(uint2(input.positionCS.xy), input.region.x, input.region.y);
                return output;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
