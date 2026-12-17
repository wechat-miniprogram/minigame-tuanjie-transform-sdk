// Indexed Generate. Each named pass supplies its fixed sampler count.
#define WXPB_SORT_GENERATE_BATCH
#include "ParticleOrderGpuSort.hlsl"

struct WXPBSortAtlasGenerateBatchInput
{
    float3 positionOS : POSITION;
    float4 blockMap : COLOR0;
    float4 rect : TEXCOORD0;
    float4 slotAndMode : TEXCOORD1;
    float4 planeOrViewRow0 : TEXCOORD2;
    float4 viewRow1 : TEXCOORD3;
    float4 viewRow2 : TEXCOORD4;
    float4 frameBlock : TEXCOORD5;
    float4 frameBlock2 : TEXCOORD6;
    float2 sourceScaleBias : TEXCOORD7;
};

struct WXPBSortAtlasGenerateBatchOutput
{
    float4 positionCS : SV_POSITION;
    nointerpolation float4 rect : TEXCOORD0;
    nointerpolation float4 slotAndMode : TEXCOORD1;
    nointerpolation float4 planeOrViewRow0 : TEXCOORD2;
    nointerpolation float4 viewRow1 : TEXCOORD3;
    nointerpolation float4 viewRow2 : TEXCOORD4;
    nointerpolation float4 frameBlock : TEXCOORD5;
    nointerpolation float4 frameBlock2 : TEXCOORD6;
    nointerpolation float3 sourceScaleBiasAndTexture : TEXCOORD7;
    nointerpolation float4 blockMap : TEXCOORD8;
};

WXPBSortAtlasGenerateBatchOutput WXPBSortAtlasGenerateBatchVertex(WXPBSortAtlasGenerateBatchInput input)
{
    WXPBSortAtlasGenerateBatchOutput output;
    output.positionCS = WXPBSortAtlasPosition(input.positionOS.xy, WXPB_PROP_SORT_ATLAS_SIZE.xy);
    output.rect = input.rect;
    output.blockMap = input.blockMap;
    output.slotAndMode = input.slotAndMode;
    output.planeOrViewRow0 = input.planeOrViewRow0;
    output.viewRow1 = input.viewRow1;
    output.viewRow2 = input.viewRow2;
    output.frameBlock = input.frameBlock;
    output.frameBlock2 = input.frameBlock2;
    output.sourceScaleBiasAndTexture = float3(input.sourceScaleBias, input.positionOS.z);
    return output;
}

uint4 WXPBSortAtlasGenerateBatch(WXPBSortAtlasGenerateBatchOutput input) : SV_Target0
{
    uint2 coord = uint2(floor(input.positionCS.xy) - input.rect.xy);
    float4 sortRange = float4(input.slotAndMode.xy, input.rect.z * input.rect.w, input.frameBlock2.y);
    float4 sortMode = float4(input.slotAndMode.z, 0, input.slotAndMode.w, 0);
    float4x4 viewMotion = float4x4(
        input.planeOrViewRow0, input.viewRow1, input.viewRow2, float4(0, 0, 0, 1));
    return WXPBSortGenerateRecord((int)input.sourceScaleBiasAndTexture.z, coord, sortRange, sortMode, input.planeOrViewRow0,
        viewMotion, float4(0, 0, input.rect.zw), input.frameBlock,
        input.frameBlock2, 0, 0,
        input.blockMap, input.sourceScaleBiasAndTexture.xy);
}
