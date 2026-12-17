#ifndef WXPB_BAKED_ATLAS_SAMPLING_INCLUDED
#define WXPB_BAKED_ATLAS_SAMPLING_INCLUDED

#include "WXPBShaderProperties.generated.hlsl"
#ifdef WXPB_PACKED_ATLAS
#include "BakedAtlasTile.hlsl"
#endif

float4 WXPBSampleAtlas(float2 atlasUV)
{
#ifdef WXPB_PACKED_ATLAS
    WXPBAtlasTile tile = { WXPB_PROP_ATLAS_PIXELS, WXPB_PROP_ATLAS_SAMPLING };
    float2 sourceUV = (atlasUV * WXPB_PROP_ATLAS_SIZE.xy - tile.pixels.xy) / tile.pixels.zw;
    return WXPBSampleTile(TEXTURE2D_ARGS(_MainTex, sampler_MainTex), tile, WXPB_PROP_ATLAS_SIZE.xy, sourceUV);
#else
    return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, atlasUV);
#endif
}
#endif
