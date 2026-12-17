#ifndef WXPB_ATLAS_TILE_INCLUDED
#define WXPB_ATLAS_TILE_INCLUDED

struct WXPBAtlasTile { float4 pixels, sampling; };

#ifdef WXPB_PACKED_ATLAS

// The Bake layout reserves a padded ring around every tile, filled with the texel the source
// wrap mode would produce just outside the content edge (see F-ATLAS-01 in the reconstruction
// math owner). That ring keeps a filtering sampler inside its own tile, so both the point and
// the bilinear path resolve through the hardware sampler: one texture read per frame instead
// of four manual fetches.
//
// Samples one packed tile through the hardware sampler.
//
float2 WXPBAtlasTileUV(WXPBAtlasTile tile, float2 pageSize, float2 sourceUV)
{
    // Reproduce the source wrap mode before addressing. A Repeat source wraps to its own
    // opposite edge; the padded ring already carries that texel.
    sourceUV.x = tile.sampling.x == 0 ? frac(sourceUV.x) : saturate(sourceUV.x);
    sourceUV.y = tile.sampling.y == 0 ? frac(sourceUV.y) : saturate(sourceUV.y);

    float2 localPixel = sourceUV * tile.pixels.zw;
    if (tile.pixels.z == 1.0) localPixel.x = 0.5;
    if (tile.pixels.w == 1.0) localPixel.y = 0.5;
    return (tile.pixels.xy + localPixel) / pageSize;
}

float4 WXPBSampleTile(TEXTURE2D_PARAM(page, pageSampler), WXPBAtlasTile tile, float2 pageSize, float2 sourceUV)
{
    return SAMPLE_TEXTURE2D_LOD(page, pageSampler, WXPBAtlasTileUV(tile, pageSize, sourceUV), 0);
}

#endif
#endif
