// Fragment texture inputs for the indexed Generate Pass. Slot zero is the primary payload.
#ifndef WXPB_PARTICLE_ORDER_GENERATE_PAYLOAD_INCLUDED
#define WXPB_PARTICLE_ORDER_GENERATE_PAYLOAD_INCLUDED

#if WXPB_GENERATE_SLOTS != 1 && WXPB_GENERATE_SLOTS != 4 && WXPB_GENERATE_SLOTS != 8 && WXPB_GENERATE_SLOTS != 16
#error Indexed Generate requires an explicit supported pass width.
#endif

#define WXPB_GENERATE_SLOT(index, declaration, texture) declaration;
#include "ParticleOrderGenerateSlots.hlsl"
#undef WXPB_GENERATE_SLOT

void WXPBPayloadDimensions(int slot, out uint width, out uint height, out uint layers)
{
    switch (slot)
    {
        #define WXPB_GENERATE_SLOT(index, declaration, texture) case index: texture.GetDimensions(width, height, layers); break;
        #include "ParticleOrderGenerateSlots.hlsl"
        #undef WXPB_GENERATE_SLOT
        default: WXPB_PROP_PAYLOAD.GetDimensions(width, height, layers); break;
    }
}

float4 WXPBPayloadTexel(int slot, int3 coord)
{
    switch (slot)
    {
        #define WXPB_GENERATE_SLOT(index, declaration, texture) case index: return LOAD_TEXTURE2D_ARRAY(texture, coord.xy, coord.z);
        #include "ParticleOrderGenerateSlots.hlsl"
        #undef WXPB_GENERATE_SLOT
        default: return LOAD_TEXTURE2D_ARRAY(WXPB_PROP_PAYLOAD, coord.xy, coord.z);
    }
}

#endif
