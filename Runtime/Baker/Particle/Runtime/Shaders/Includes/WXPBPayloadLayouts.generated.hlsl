// Generated from the registered C# particle payload layouts. Do not edit by hand.
#ifndef WXPB_PAYLOAD_LAYOUTS_INCLUDED
#define WXPB_PAYLOAD_LAYOUTS_INCLUDED

#if !defined(WXPB_PAYLOAD_LAYOUT) || WXPB_PAYLOAD_LAYOUT == 5
int4 WXPBChannelsViewBillboard(int field, int features)
{
    if (field == 0) return int4(0, -1, 15, 0);
    if (field == 1) return int4(1, -1, 3, 0);
    if (field == 2) return int4(2, -1, 15, 0);
    if (field == 3) return int4(1, -1, 8, 0);
    if (field == 6) return int4(3, -1, 15, 0);
    if (field == 7) return int4(4, -1, 15, 0);
    return int4(-1, -1, 0, 0);
}
float4 WXPBDecodeViewBillboard(WXPB_PAYLOAD_SOURCE(payload), WXPBPayloadAddress address, int field)
{
#if defined(WXPB_PAYLOAD_FEATURES)
    const int features = WXPB_PAYLOAD_FEATURES;
#else
    const int features = 0;
#endif
    int4 copy = WXPBChannelsViewBillboard(field, features);
    return WXPBLoadPayloadChannels(payload, address, WXPBPublishedDrawChannels(field, copy));
}
#endif

#if !defined(WXPB_PAYLOAD_LAYOUT) || WXPB_PAYLOAD_LAYOUT == 8
int4 WXPBChannelsViewBillboardVelocitySurface(int field, int features)
{
    if (field == 0) return int4(0, -1, 15, 0);
    if (field == 1) return int4(1, -1, 3, 0);
    if (field == 2) return int4(2, -1, 15, 0);
    if (field == 3) return ((features & 1) != 0 ? int4(5, 1, 7, 8) : int4(1, -1, 8, 0));
    if (field == 6) return int4(3, -1, 15, 0);
    if (field == 7) return int4(4, -1, 15, 0);
    if (field == 8) return ((features & 2) != 0 ? int4(6, -1, 15, 0) : int4(-1, -1, 0, 0));
    if (field == 9) return ((features & 4) != 0 ? int4(7, -1, 15, 0) : int4(-1, -1, 0, 0));
    return int4(-1, -1, 0, 0);
}
float4 WXPBDecodeViewBillboardVelocitySurface(WXPB_PAYLOAD_SOURCE(payload), WXPBPayloadAddress address, int field)
{
#if defined(WXPB_PAYLOAD_FEATURES)
    const int features = WXPB_PAYLOAD_FEATURES;
#else
    const int features = 7;
#endif
    int4 copy = WXPBChannelsViewBillboardVelocitySurface(field, features);
    return WXPBLoadPayloadChannels(payload, address, WXPBPublishedDrawChannels(field, copy));
}
#endif

#if !defined(WXPB_PAYLOAD_LAYOUT) || WXPB_PAYLOAD_LAYOUT == 13
int4 WXPBChannelsCompleteParticleRecord(int field, int features)
{
    return int4(field, -1, 15, 0);
}
float4 WXPBDecodeCompleteParticleRecord(WXPB_PAYLOAD_SOURCE(payload), WXPBPayloadAddress address, int field)
{
#if defined(WXPB_PAYLOAD_FEATURES)
    const int features = WXPB_PAYLOAD_FEATURES;
#else
    const int features = 0;
#endif
    int4 copy = WXPBChannelsCompleteParticleRecord(field, features);
    return WXPBLoadPayloadChannels(payload, address, WXPBPublishedDrawChannels(field, copy));
}
#endif

#define WXPB_IS_PLANE_COUNT_LAYOUT(id) (((id) == 5) || ((id) == 8) || ((id) == 13))

int WXPBLayoutStride(int layoutId)
{
#if defined(WXPB_PAYLOAD_LAYOUT)
#if WXPB_PAYLOAD_LAYOUT == 5
    return 5;
#elif WXPB_PAYLOAD_LAYOUT == 8
    return 8;
#elif WXPB_PAYLOAD_LAYOUT == 13
    return 13;
#else
#error Unknown particle payload layout ID.
#endif
#else
    if (layoutId == 5) return 5;
    if (layoutId == 8) return 8;
    if (layoutId == 13) return 13;
    return 0;
#endif
}

int4 WXPBLayoutRead(int layoutId, int field)
{
#if defined(WXPB_PAYLOAD_LAYOUT)
#if WXPB_PAYLOAD_LAYOUT == 5
    return WXPBChannelsViewBillboard(field, -1);
#elif WXPB_PAYLOAD_LAYOUT == 8
    return WXPBChannelsViewBillboardVelocitySurface(field, -1);
#elif WXPB_PAYLOAD_LAYOUT == 13
    return WXPBChannelsCompleteParticleRecord(field, -1);
#else
#error Unknown particle payload layout ID.
#endif
#else
    if (layoutId == 5) return WXPBChannelsViewBillboard(field, -1);
    if (layoutId == 8) return WXPBChannelsViewBillboardVelocitySurface(field, -1);
    if (layoutId == 13) return WXPBChannelsCompleteParticleRecord(field, -1);
    return int4(-1, -1, 0, 0);
#endif
}

float4 WXPBDecodePayload(WXPB_PAYLOAD_SOURCE(payload), WXPBPayloadAddress address, int field)
{
#if defined(WXPB_PAYLOAD_LAYOUT)
#if WXPB_PAYLOAD_LAYOUT == 5
    return WXPBDecodeViewBillboard(payload, address, field);
#elif WXPB_PAYLOAD_LAYOUT == 8
    return WXPBDecodeViewBillboardVelocitySurface(payload, address, field);
#elif WXPB_PAYLOAD_LAYOUT == 13
    return WXPBDecodeCompleteParticleRecord(payload, address, field);
#else
#error Unknown particle payload layout ID.
#endif
#else
    if (address.layoutId == 5) return WXPBDecodeViewBillboard(payload, address, field);
    if (address.layoutId == 8) return WXPBDecodeViewBillboardVelocitySurface(payload, address, field);
    if (address.layoutId == 13) return WXPBDecodeCompleteParticleRecord(payload, address, field);
    return 0;
#endif
}

#endif
