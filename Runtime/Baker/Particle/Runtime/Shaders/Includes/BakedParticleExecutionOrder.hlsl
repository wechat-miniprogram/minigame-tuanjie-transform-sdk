#ifndef WXPB_BAKED_PARTICLE_EXECUTION_ORDER_INCLUDED
#define WXPB_BAKED_PARTICLE_EXECUTION_ORDER_INCLUDED
#include "WXPBShaderProperties.generated.hlsl"

#if (defined(WXPB_PARTICLE_ORDER) || defined(WXPB_MESH_SLOT_RANGE)) && !defined(WXPB_TRAIL_INPUT)
#if defined(WXPB_GPU_PARTICLE_ORDER_TEXTURE)
WXPB_DECLARE_PARTICLE_ORDER_UINT;
#elif defined(WXPB_LEGACY_PARTICLE_ORDER_TEXTURE)
WXPB_DECLARE_PARTICLE_ORDER_FLOAT;
#else
// Unspecialized source shaders provide only the template. Runtime requires the
// Bake-authored layout identity, so this default cannot silently truncate a draw.
#ifndef WXPB_PARTICLE_ORDER_VECTOR_COUNT
#define WXPB_PARTICLE_ORDER_VECTOR_COUNT 1
#endif
WXPB_DECLARE_PARTICLE_ORDER_INDICES
#endif
#endif

#if (defined(WXPB_PARTICLE_ORDER) || defined(WXPB_MESH_SLOT_RANGE)) && !defined(WXPB_TRAIL_INPUT) && defined(WXPB_GPU_PARTICLE_ORDER_TEXTURE)
int WXPBResolveGpuOrderSlot(int ordinal, int frame, float4 batch, float4 orderParams,
    int entryOffset, int pageBase)
{
    int systemCount = (int)round(orderParams.y);
    int entry = entryOffset + ordinal;
    if (frame < 0 || ordinal < 0 || ordinal >= (int)round(batch.y) ||
        orderParams.z != frame ||
        orderParams.y != round(orderParams.y) || systemCount <= 0 ||
        entryOffset < 0 || entry >= systemCount || pageBase < 0 || batch.x < 0)
        return -1;
    entry += pageBase;
    uint width, height;
    WXPB_PROP_PARTICLE_ORDER.GetDimensions(width, height);
    uint recordIndex = (uint)entry;
    if (width == 0 || height == 0 || recordIndex >= width * height) return -1;
    // Derive the column from the row quotient so neither backend needs a
    // second division for the remainder. Works for any admitted texture width.
    uint row = recordIndex / width;
    uint column = recordIndex - row * width;
    uint4 record = LOAD_TEXTURE2D(
        WXPB_PROP_PARTICLE_ORDER,
        int2(column, row));
    if (record.x != 0u) return -1;
    uint firstSlot = (uint)round(batch.x);
    uint slot = record.w;
    return slot >= firstSlot && slot - firstSlot < (uint)systemCount ? (int)slot : -1;
}
#endif

int WXPBResolveOrderSlot(int ordinal, int frame, float4 batch, float4 orderParams)
{
    if (frame < 0 || ordinal < 0 || ordinal >= (int)round(batch.y)) return -1;
#if defined(WXPB_PARTICLE_ORDER) && !defined(WXPB_TRAIL_INPUT)
#if defined(WXPB_GPU_PARTICLE_ORDER_TEXTURE)
    if (orderParams.x == 2)
        return WXPBResolveGpuOrderSlot(ordinal, frame, batch, orderParams, 0, 0);
    if (orderParams.x == 3 && orderParams.w == round(orderParams.w))
        return WXPBResolveGpuOrderSlot(ordinal, frame, batch, orderParams, 0, (int)orderParams.w);
    return orderParams.x == 0 ? (int)round(batch.x) + ordinal : -1;
#elif defined(WXPB_LEGACY_PARTICLE_ORDER_TEXTURE)
    if (orderParams.x != 1 || orderParams.z != frame || orderParams.y != batch.y) return -1;
    uint width, height;
    WXPB_PROP_PARTICLE_ORDER.GetDimensions(width, height);
    if (width != (uint)batch.y || height != 1) return -1;
    float slot = LOAD_TEXTURE2D(WXPB_PROP_PARTICLE_ORDER, int2(ordinal, 0)).r;
    return slot == round(slot) && slot >= batch.x && slot < batch.x + batch.y ? (int)slot : -1;
#else
    if (orderParams.x != 1 || orderParams.z != frame || orderParams.y < batch.y ||
        orderParams.y != round(orderParams.y) || batch.y > WXPB_PARTICLE_ORDER_VECTOR_COUNT * 4 ||
        batch.x < 0 || batch.x != round(batch.x)) return -1;
    uint slot = WXPB_PROP_PARTICLE_ORDER_SLOTS[ordinal >> 2][ordinal & 3];
    uint firstSlot = (uint)batch.x;
    if (slot < firstSlot || slot - firstSlot >= (uint)orderParams.y) return -1;
    return (int)slot;
#endif
#else
    return orderParams.x == 0 ? (int)round(batch.x) + ordinal : -1;
#endif
}

// Mesh and Billboard use the same original-slot record. Mesh starts at draw-local zero.
#if defined(WXPB_LEGACY_PARTICLE_ORDER_TEXTURE)
int WXPBResolveMeshExecutionSlot(int instance, int frame, float4 batch, float4 orderParams)
{
    if (frame < 0 || instance < 0 || instance >= (int)round(batch.y)) return -1;
#if (defined(WXPB_PARTICLE_ORDER) || defined(WXPB_MESH_SLOT_RANGE)) && !defined(WXPB_TRAIL_INPUT) && defined(WXPB_GPU_PARTICLE_ORDER_TEXTURE)
    if (orderParams.x == 2)
        return WXPBResolveGpuOrderSlot(instance, frame, batch, orderParams,
            (int)round(orderParams.w), 0);
#endif
#if defined(WXPB_PARTICLE_ORDER) && !defined(WXPB_GPU_PARTICLE_ORDER_TEXTURE)
    if (orderParams.x != 1 || orderParams.z != frame || orderParams.y < batch.y ||
        orderParams.y != round(orderParams.y) || orderParams.w < 0 || orderParams.w != round(orderParams.w) ||
        orderParams.w + instance >= orderParams.y) return -1;
    uint width, height;
    WXPB_PROP_PARTICLE_ORDER.GetDimensions(width, height);
    int entry = (int)orderParams.w + instance;
    if (width == 0 || height == 0 || entry >= (int)(width * height)) return -1;
    int stride = (int)width;
    float slot = LOAD_TEXTURE2D(WXPB_PROP_PARTICLE_ORDER, int2(entry % stride, entry / stride)).r;
    if (!(slot == round(slot) && slot >= batch.x && slot < batch.x + orderParams.y)) return -1;
    return (int)slot;
#else
    return orderParams.x == 0 ? (int)round(batch.x) + instance : -1;
#endif
}

#else
int WXPBResolveMeshExecutionSlot(int instance, int frame, float4 batch, float4 orderParams)
{
#if (defined(WXPB_PARTICLE_ORDER) || defined(WXPB_MESH_SLOT_RANGE)) && !defined(WXPB_TRAIL_INPUT) && defined(WXPB_GPU_PARTICLE_ORDER_TEXTURE)
    if (orderParams.x == 2)
        return WXPBResolveGpuOrderSlot(instance, frame, batch, orderParams,
            (int)round(orderParams.w), 0);
#endif
    return orderParams.x == 0 ? (int)round(batch.x) + instance : -1;
}
#endif
#endif
