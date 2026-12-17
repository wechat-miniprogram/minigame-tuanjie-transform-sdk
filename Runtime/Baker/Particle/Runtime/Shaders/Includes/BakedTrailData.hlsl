#ifndef WXPB_TRAIL_DATA_INCLUDED
#define WXPB_TRAIL_DATA_INCLUDED
#include "WXPBShaderProperties.generated.hlsl"
#include "../../ShaderContracts/WXPBShaderConstants.cs.hlsl"
#if defined(WXPB_USE_PLAYBACK_CBUFFER) && WXPB_USE_PLAYBACK_CBUFFER
#include "BakedTrailDynamic.hlsl"
#else
WXPB_DECLARE_TRAIL_PARAMS;
WXPB_DECLARE_TRAIL_STATE;
#endif
WXPB_DECLARE_TRAIL_PAYLOAD;

#define WXPBTrailFrameValue ((int)round(WXPB_PROP_TRAIL_PARAMS.x))
#define WXPBTrailCountValue ((int)round(WXPB_PROP_TRAIL_PARAMS.y))
#define WXPBTrailPayloadWidth ((int)round(WXPB_PROP_TRAIL_PARAMS.z))
#define WXPBTrailCapacity ((int)round(WXPB_PROP_TRAIL_PARAMS.w))

#define WXPB_TRAIL_FIELD_NODE_CENTER 0
#define WXPB_TRAIL_FIELD_NODE_DIRECTION 1
#define WXPB_TRAIL_FIELD_ADDRESS 2
#define WXPB_TRAIL_FIELD_METRICS 3
#define WXPB_TRAIL_FIELD_COLOR 4
#define WXPB_TRAIL_FIELD_NODE_COMPENSATION 5
#define WXPB_TRAIL_FIELD_SIMULATION_CENTER 6
#define WXPB_TRAIL_FIELD_WIDTH_POLYNOMIAL 7

// Current Trail schema corner. The center is in the space selected by _TrailState.x.
struct WXPBBakedTrailData
{
    int frame;
    float3 center, centerCompensation;
    float role, joinLimit, segmentToWidthRatio;
    int firstCorner, pointIndex, pointCount;
    float2 uv;
    float4 color, widthPolynomial;
};

bool WXPBTrailUsesLocalCenters()
{
#if defined(WXPB_TRAIL_STATIC_CENTER_SPACE)
    return WXPB_TRAIL_STATIC_CENTER_SPACE == 1;
#else
    return (int)round(WXPB_PROP_TRAIL_STATE.x) == 1;
#endif
}

int2 WXPBResolveTrailCorner(int frame, int corner)
{
    int pixel = (frame * WXPBTrailCapacity + corner) * WXPB_STRAIGHT_TRAIL_ROWS;
    int width = WXPBTrailPayloadWidth;
    int row = pixel / width;
    // Current schema width is a multiple of eight, so a corner never crosses a row.
    return int2(pixel - row * width, row);
}

float4 WXPBLoadTrailField(int2 address, int field)
{
    return LOAD_TEXTURE2D(WXPB_PROP_TRAIL_PAYLOAD, address + int2(field, 0));
}

WXPBBakedTrailData WXPBLoadBakedTrailData(int frame, int corner)
{
    int2 address = WXPBResolveTrailCorner(frame, corner);
    float4 center = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_NODE_CENTER);
    float4 strip = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_ADDRESS);
    float4 metrics = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_METRICS);
    WXPBBakedTrailData data;
    data.frame = frame;
    data.role = center.w;
    data.firstCorner = (int)strip.x;
    data.pointIndex = (int)strip.y;
    data.pointCount = (int)strip.z;
    data.joinLimit = metrics.y;
    data.segmentToWidthRatio = metrics.x;
    data.uv = float2(strip.w, metrics.w);
    data.color = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_COLOR);
    data.widthPolynomial = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_WIDTH_POLYNOMIAL);
    UNITY_BRANCH if (WXPBTrailUsesLocalCenters())
    {
        data.center = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_SIMULATION_CENTER).xyz;
        data.centerCompensation = 0;
    }
    else
    {
        data.center = center.xyz;
        data.centerCompensation = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_NODE_COMPENSATION).xyz;
    }
    return data;
}
#endif
