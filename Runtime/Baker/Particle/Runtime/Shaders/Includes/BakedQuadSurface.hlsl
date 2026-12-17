#ifndef WXPB_BAKED_QUAD_SURFACE_INCLUDED
#define WXPB_BAKED_QUAD_SURFACE_INCLUDED

// Typed quad interpretation of Schema V6 main fields. No separate texture, layout or version.
struct WXPBQuadFlipbookSample
{
    float2 secondaryUvOffset;
    float2 secondaryUvScale; // Signed: native flip U/V must be preserved.
    float animationBlend;
    float valid;
};

WXPBQuadFlipbookSample WXPBDecodeQuadFlipbookSample(float4 secondaryUvRect, float4 state)
{
    WXPBQuadFlipbookSample flipbook;
    flipbook.secondaryUvOffset = secondaryUvRect.xy;
    flipbook.secondaryUvScale = secondaryUvRect.zw;
    flipbook.animationBlend = state.x;
    flipbook.valid = state.y;
    // state.zw are raw ordinal / native age seconds, consumed by CPU readers.
    return flipbook;
}

float2 WXPBQuadCornerToUnitUv(float2 centeredCorner)
{
    // Baked Billboard topology is [-0.5, 0.5]; native Mesh UVs bypass this model.
    return centeredCorner + float2(0.5, 0.5);
}

#endif
