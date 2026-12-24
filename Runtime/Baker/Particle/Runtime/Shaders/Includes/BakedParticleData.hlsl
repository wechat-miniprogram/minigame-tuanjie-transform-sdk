#ifndef WXPB_BAKED_PARTICLE_DATA_INCLUDED
#define WXPB_BAKED_PARTICLE_DATA_INCLUDED

#include "../../ShaderContracts/WXPBShaderConstants.cs.hlsl"
#include "WXPBShaderProperties.generated.hlsl"

// The package generator emits ParticlePayloadPaging.SlotBlockSize through the typed Shader constants.
#ifndef WXPB_BAKED_SLOT_BLOCK_SIZE
#error WXPB numeric include is stale; generate Shader Includes in Unity.
#endif
#if !defined(WXPB_BAKED_BLOCK_MAP_INDICES_PER_TEXEL) || \
    !defined(WXPB_BAKED_DIRECT_BLOCK_MAP_OFFSET)
#error WXPB paged payload numeric include is stale; generate Shader Includes in Unity.
#endif
#if !defined(WXPB_BAKED_VISIBLE_FLAG) || !defined(WXPB_BAKED_RENDER_MODE_SHIFT) || \
    !defined(WXPB_BAKED_RENDER_MODE_MASK) || !defined(WXPB_BAKED_RENDER_ALIGNMENT_SHIFT) || \
    !defined(WXPB_BAKED_RENDER_ALIGNMENT_MASK)
#error WXPB flags numeric include is stale; generate Shader Includes in Unity.
#endif

#define WXPB_BAKED_SLOT_BLOCK_MASK (WXPB_BAKED_SLOT_BLOCK_SIZE - 1)

#define WXPB_BATCH_INPUT_ROLE_MASK 1
#define WXPB_BATCH_WORLD_REFERENCE_FLAG 2
#define WXPB_BATCH_CURRENT_OBJECT_TO_WORLD_FLAG 4
#define WXPB_PROP_RUNTIME_OBJECT_TO_WORLD \
    (((int(round(WXPB_PROP_BATCH_PARAMS.w)) & WXPB_BATCH_WORLD_REFERENCE_FLAG) != 0) \
        ? WXPB_PROP_WORLD_REFERENCE_OBJECT_TO_WORLD : \
        (((int(round(WXPB_PROP_BATCH_PARAMS.w)) & WXPB_BATCH_CURRENT_OBJECT_TO_WORLD_FLAG) != 0) \
            ? WXPB_PROP_OBJECT_TO_WORLD : UNITY_MATRIX_M))

#if defined(WXPB_USE_PLAYBACK_CBUFFER) && WXPB_USE_PLAYBACK_CBUFFER
#include "BakedPlaybackDynamic.hlsl"
#else
WXPB_DECLARE_FRAME_BLOCK;
WXPB_DECLARE_FRAME_BLOCK2;
WXPB_DECLARE_PREVIOUS_FRAME_BLOCK;
WXPB_DECLARE_PREVIOUS_FRAME_BLOCK2;
#endif
#if !defined(WXPB_TRAIL_INPUT)
#if !defined(WXPB_USE_PLAYBACK_CBUFFER) || !WXPB_USE_PLAYBACK_CBUFFER
WXPB_DECLARE_BLOCK_MAP_PARAMS;
#endif
WXPB_DECLARE_PAYLOAD_FLOAT;

// Compile one codec and one sort-key implementation. Only texture access depends on the batch slot.
#if defined(WXPB_SORT_GENERATE_BATCH)
#define WXPB_PAYLOAD_SOURCE(name) int name
#define WXPB_PRIMARY_PAYLOAD_SOURCE 0
#include "ParticleOrderGeneratePayload.hlsl"
#else
#define WXPB_PAYLOAD_SOURCE(name) TEXTURE2D_ARRAY_FLOAT(name)
#define WXPB_PRIMARY_PAYLOAD_SOURCE WXPB_PROP_PAYLOAD
#define WXPBPayloadDimensions(payload, width, height, layers) payload.GetDimensions(width, height, layers)
#define WXPBPayloadTexel(payload, coord) LOAD_TEXTURE2D_ARRAY(payload, coord.xy, coord.z)
#endif

#if defined(WXPB_MESH_SLOT_RANGE)
int WXPBResolveMeshSlotRange(int submissionInstance, float4 batch)
{
#if defined(UNITY_INSTANCING_ENABLED) && !defined(UNITY_PROCEDURAL_INSTANCING_ENABLED) && !defined(UNITY_DOTS_INSTANCING_ENABLED)
    // UNITY_SETUP_INSTANCE_ID supplies the engine base for the native subdraw.
    // Batch.x already includes the project submission offset.
    int count = (int)batch.y;
    if (submissionInstance < 0 || submissionInstance >= count)
        return -1;
    return (int)batch.x + submissionInstance;
#else
    return -1;
#endif
}
#endif

int WXPBGetPayloadSlotOffsetInBlock(int slot)
{
    return slot & WXPB_BAKED_SLOT_BLOCK_MASK;
}

int WXPBGetPayloadSlotBlockIndex(int slot)
{
    // slot is validated non-negative by the caller; unsigned keeps the divide
    // free of signed sign-correction code on GLES3.
    return (int)((uint)slot / (uint)WXPB_BAKED_SLOT_BLOCK_SIZE);
}

// V13 partitions share one array. Each canonical block holds one slot block per
// layout plane, with packed redirect texels at the end of its partition.

// Shader-side enum declarations shared by all particle readers and geometry.
// Match native enum values and the Core/Contracts/BurstParticle.cs flags contract.
// ParticleSystemRenderMode values stored in D0.w flags bits 1-4.

// ParticleSystemRenderSpace values stored in D0.w flags bits 5-7.
// Mesh _BatchParams.z uses the same alignment values.

// ROW names remain logical field indices, not physical texture rows.
struct WXPBPayloadAddress
{
    int layoutId;
    int frame;
    int slot;
    int baseTexel;
    // HLSLcc can carry these bounded address components in float registers
    // across branches in both the vertex reader and the GPU sort pass.
    // Store exact numeric values: small integer bit patterns are subnormal floats.
    float pageLayer;
    float planeShift;
    float pageHeight;
    int pageCount;
    float valid;
};

// A block contains 16 adjacent slots of each field. Layers are capacity pages.
// Resolve direct/LUT once; all requested fields reuse the same canonical slot.
int3 WXPBDecodeArrayTexel(int texel, int planeShift, int pageHeight, int pageCount)
{
    if (texel < 0 || planeShift < 0 || planeShift >= 32 || pageHeight <= 0)
        return int3(-1, -1, -1);
    uint uTexel = (uint)texel;
    uint uShift = (uint)planeShift;
    uint uHeight = (uint)pageHeight;
    uint row = uTexel >> uShift;
    uint layer = 0u;
    // The one-layer texture path only needs its row. Derive the remainder
    // from the same quotient on multi-layer textures.
    UNITY_BRANCH if (pageCount > 1)
        layer = row / uHeight;
    return int3((int)(uTexel & ((1u << uShift) - 1u)),
        (int)(row - layer * uHeight), (int)layer);
}
bool WXPBIsValidArrayTexel(int3 coord, int pageHeight, int pageCount)
{
    return coord.x >= 0 && coord.y >= 0 && coord.y < pageHeight && coord.z >= 0 && coord.z < pageCount;
}
int3 WXPBDecodePayloadField(WXPBPayloadAddress address, int field)
{
    uint texel = (uint)address.baseTexel + (uint)field * WXPB_BAKED_SLOT_BLOCK_SIZE;
    uint shift = (uint)address.planeShift;
    uint height = (uint)address.pageHeight;
    uint layer = (uint)address.pageLayer;
    uint row = (texel >> shift) - layer * height;
    // Same-page and next-page fields share the carry. Divide only when a
    // field spans two or more capacity pages.
    uint extraLayers = (uint)(row >= height);
    UNITY_BRANCH if (row >= (height << 1u))
        extraLayers = row / height;
    row -= extraLayers * height;
    layer += extraLayers;
    // The transport uses signed texel indices. Reuse the layer guard when a
    // field offset reaches beyond the representable range.
    return int3((int)(texel & ((1u << shift) - 1u)), (int)row,
        texel <= 0x7fffffffu ? (int)layer : address.pageCount);
}

// Previously published draw shaders can supply an inline projection override.
int4 WXPBPublishedDrawChannels(int field, int4 copy)
{
#ifdef WXPB_OUTPUT_FIELD_READS
    WXPB_OUTPUT_FIELD_READS(field)
#endif
    return copy;
}

float4 WXPBLoadPayloadChannels(WXPB_PAYLOAD_SOURCE(payload), WXPBPayloadAddress address, int4 copy)
{
    if (copy.x < 0) return 0;
    int3 coord = WXPBDecodePayloadField(address, copy.x);
    if (coord.z >= address.pageCount) return 0;
    float4 first = WXPBPayloadTexel(payload, coord);
    if (copy.z == 15) return first;
    float4 second = 0;
    if (copy.y >= 0)
    {
        int3 other = WXPBDecodePayloadField(address, copy.y);
        if (other.z >= address.pageCount) return 0;
        second = WXPBPayloadTexel(payload, other);
    }
    return float4(
        (copy.z & 1) != 0 ? first.x : ((copy.w & 1) != 0 ? second.x : 0.0),
        (copy.z & 2) != 0 ? first.y : ((copy.w & 2) != 0 ? second.y : 0.0),
        (copy.z & 4) != 0 ? first.z : ((copy.w & 4) != 0 ? second.z : 0.0),
        (copy.z & 8) != 0 ? first.w : ((copy.w & 8) != 0 ? second.w : 0.0));
}

#include "WXPBPayloadLayouts.generated.hlsl"

bool WXPBResolvePayloadAddress(
    WXPB_PAYLOAD_SOURCE(payload),
    int frame,
    int slot,
    float4 currentBlock,
    float4 currentBlock2,
    float4 previousBlock,
    float4 previousBlock2,
    float4 blockMap,
    out WXPBPayloadAddress address)
{
    address = (WXPBPayloadAddress)0;
    address.frame = -1;
    address.slot = -1;
    address.baseTexel = -1;
    address.valid = 0.0;
    // Keep validity separate from numeric block selection. A bool return joined
    // with out float4 values was lowered to a NaN float mask by the WebGL
    // compiler; GPU NaN canonicalization then made a valid frame fail the guard.
    bool currentFrame = currentBlock2.z > 0.5 &&
        (int)round(currentBlock2.y) == frame;
    if (!currentFrame && !(previousBlock2.z > 0.5 &&
        (int)round(previousBlock2.y) == frame))
        return false;

    float4 block = currentFrame ? currentBlock : previousBlock;
    float4 block2 = currentFrame ? currentBlock2 : previousBlock2;
    int sourceSlot = slot;
    slot += (int)round(block2.w);
    int layoutId = (int)round(blockMap.x);
#if defined(WXPB_PAYLOAD_LAYOUT)
    if (layoutId != WXPB_PAYLOAD_LAYOUT) return false;
    layoutId = WXPB_PAYLOAD_LAYOUT;
#endif
#if defined(WXPB_MESH_SLOT_RANGE) && !UNITY_ANY_INSTANCING_ENABLED && !defined(WXPB_PAYLOAD_LAYOUT) && defined(WXPB_IS_PLANE_COUNT_LAYOUT)
    // A second lookup for a continuous particle can lower 5/8/13 to
    // subnormal float bit patterns on GLES. Validate against the generated
    // registry, then keep the numeric stride from the bound block map.
    if (!WXPB_IS_PLANE_COUNT_LAYOUT(layoutId))
        return false;
    int stride = layoutId;
#else
    int stride = WXPBLayoutStride(layoutId);
    if (stride == 0)
        return false;
#endif
    int partitionBase = (int)round(blockMap.w) * WXPB_BAKED_SLOT_BLOCK_SIZE;
    if (slot < 0 || slot >= (int)round(block.y))
        return false;

    uint width, height, layers;
    WXPBPayloadDimensions(payload, width, height, layers);
    int planeShift = (int)round(block.z);
    if (planeShift < 4 || planeShift >= 31 || height == 0 || layers == 0 ||
        width != (1u << planeShift))
        return false;
    // Test the numeric sign before converting the LUT offset to an integer.
    // The GLES compiler lowered the integer equality with the direct sentinel
    // to a float mask, whose true bit pattern is a NaN.
    float mapOffset = round(block2.x);
    float canonicalBlock;
    if (mapOffset < 0.0)
    {
        if (mapOffset < (float)WXPB_BAKED_DIRECT_BLOCK_MAP_OFFSET)
            return false;
        int pixel = (int)block.x + slot;
        if (pixel < 0)
            return false;
        canonicalBlock = (float)WXPBGetPayloadSlotBlockIndex(pixel);
    }
    else
    {
        int entry = (int)mapOffset + WXPBGetPayloadSlotBlockIndex(slot);
        if (entry < 0 || entry >= (int)blockMap.z ||
            blockMap.y < 0)
            return false;
        int packedTexel = (int)((uint)entry / (uint)WXPB_BAKED_BLOCK_MAP_INDICES_PER_TEXEL);
        uint channel = (uint)entry % (uint)WXPB_BAKED_BLOCK_MAP_INDICES_PER_TEXEL;
        int lutTexel = partitionBase + (int)blockMap.y * stride + packedTexel;
        int3 lutCoord = WXPBDecodeArrayTexel(lutTexel, planeShift, (int)height, (int)layers);
        if (!WXPBIsValidArrayTexel(lutCoord, (int)height, (int)layers))
            return false;
        float4 packed = WXPBPayloadTexel(payload, lutCoord);
        float canonicalValue = packed[channel];
        // The original linear slot is signed. Reject blocks beyond that domain
        // before the block-to-texel conversion.
        uint canonicalCount = min((uint)blockMap.y / (uint)WXPB_BAKED_SLOT_BLOCK_SIZE,
            0x80000000u / (uint)WXPB_BAKED_SLOT_BLOCK_SIZE);
        if (!(canonicalValue >= 0 && canonicalValue < (float)canonicalCount) ||
            canonicalValue != floor(canonicalValue))
            return false;
        canonicalBlock = canonicalValue;
    }

    // The validated slot range fits exactly in float32, and firstSlot is block-aligned.
    uint firstCanonicalSlot = (uint)(canonicalBlock * (float)WXPB_BAKED_SLOT_BLOCK_SIZE);
    uint localSlot = (uint)WXPBGetPayloadSlotOffsetInBlock(slot);
    int baseTexel = partitionBase + (int)(firstCanonicalSlot * (uint)stride + localSlot);
    int3 baseCoord = WXPBDecodeArrayTexel(baseTexel, planeShift, (int)height, (int)layers);
    if (!WXPBIsValidArrayTexel(baseCoord, (int)height, (int)layers))
        return false;
    address.frame = frame;
    address.slot = sourceSlot;
    address.layoutId = layoutId;
    address.baseTexel = baseTexel;
    address.pageLayer = (float)baseCoord.z;
    address.planeShift = (float)planeShift;
    address.pageHeight = (float)height;
    address.pageCount = (int)layers;
    address.valid = 1.0;
    return true;
}

bool WXPBResolvePayloadAddress(int frame, int slot, float4 currentBlock, float4 currentBlock2,
    float4 previousBlock, float4 previousBlock2, float4 blockMap, out WXPBPayloadAddress address)
{
    return WXPBResolvePayloadAddress(WXPB_PRIMARY_PAYLOAD_SOURCE, frame, slot, currentBlock, currentBlock2,
        previousBlock, previousBlock2, blockMap, address);
}

bool WXPBResolvePayloadAddress(int frame, int slot, out WXPBPayloadAddress address)
{
    return WXPBResolvePayloadAddress(frame, slot, WXPB_PROP_FRAME_BLOCK, WXPB_PROP_FRAME_BLOCK2,
        WXPB_PROP_PREVIOUS_FRAME_BLOCK, WXPB_PROP_PREVIOUS_FRAME_BLOCK2, WXPB_PROP_BLOCK_MAP_PARAMS, address);
}

int3 WXPBGetPayloadCoord(int frame, int slot, int field)
{
    WXPBPayloadAddress address;
    if (field < 0 || field >= WXPB_BAKED_TEXELS_PER_PARTICLE ||
        !WXPBResolvePayloadAddress(frame, slot, address))
        return int3(-1, -1, -1);
    int4 copy = WXPBLayoutRead(address.layoutId, field);
    int plane = copy.x;
    if (copy.z != 15) return int3(-1, -1, -1);
    int3 coord = WXPBDecodePayloadField(address, plane);
    return coord.z < address.pageCount ? coord : int3(-1, -1, -1);
}

float4 WXPBLoadPayloadField(
    WXPB_PAYLOAD_SOURCE(payload),
    WXPBPayloadAddress address,
    int field)
{
    if (address.valid == 0 ||
        field < 0 || field >= WXPB_BAKED_TEXELS_PER_PARTICLE)
        return float4(0, 0, 0, 0);
    return WXPBDecodePayload(payload, address, field);
}

float4 WXPBLoadPayloadField(
    WXPB_PAYLOAD_SOURCE(payload),
    int frame,
    int slot,
    int field)
{
    WXPBPayloadAddress address;
    if (!WXPBResolvePayloadAddress(frame, slot, address))
        return float4(0, 0, 0, 0);
    return WXPBLoadPayloadField(payload, address, field);
}

// Optional surface input. No extra texture/sampler and no independent clock.
// Caller supplies the SAME resolved snapshot frame and source slot as geometry
// (including the execution-address remap used by sorted/instanced paths).
// Resolved by the geometry bridge after sorting/batch offsets and visibility checks.
struct WXPBPayloadCustomData
{
    float4 custom1;
    float4 custom2;
};
WXPBPayloadCustomData WXPBLoadPayloadCustomData(WXPB_PAYLOAD_SOURCE(payload), int frame, int slot)
{
    WXPBPayloadCustomData data = (WXPBPayloadCustomData)0;
    if (frame < 0 || slot < 0) return data;
    WXPBPayloadAddress address;
    if (!WXPBResolvePayloadAddress(frame, slot, address))
        return data;
    data.custom1 = WXPBLoadPayloadField(
        payload, address, WXPB_BAKED_ROW_CUSTOM1);
    data.custom2 = WXPBLoadPayloadField(
        payload, address, WXPB_BAKED_ROW_CUSTOM2);
    return data; // exact RGBAFloat; no color conversion, normalization or fallback decode
}

WXPBPayloadCustomData WXPBLoadPayloadCustomData(WXPB_PAYLOAD_SOURCE(payload), WXPBPayloadAddress address)
{
    WXPBPayloadCustomData data = (WXPBPayloadCustomData)0;
    if (address.valid == 0)
        return data;
    data.custom1 = WXPBLoadPayloadField(
        payload, address, WXPB_BAKED_ROW_CUSTOM1);
    data.custom2 = WXPBLoadPayloadField(
        payload, address, WXPB_BAKED_ROW_CUSTOM2);
    return data;
}

#endif // Main payload addressing is absent from the Trail variant.

struct WXPBDecodedParticlePayload
{
    float3 sourceTotalVelocity;
    float3 nativeStretchAxis;
    bool hasNativeStretchAxis;
    float3 sourceEulerDegrees;
    float4 sourceToNodeRotation;
    float3 position;
    float2 size;
    float4 rotation;
    int flags;
    int renderMode;
    int renderAlignment;
    float pathValue;
    float4 uvRect;
    float4 color;
    float3 velocity;
    float lengthScale;
    float allowCameraRoll;
    float3 pivot;
};

int WXPBResolveBakedSnapshotFrameIndex(
    float resolvedSnapshotFrame,
    float totalFrameCount)
{
    // Runtime resolves float boundary tolerance once on the CPU and stores the
    // resulting integer in _TimeParam.w. Recomputing time * sampleRate in each
    // Shader would reintroduce cross-material off-by-one frame selection.
    if (resolvedSnapshotFrame < 0.0)
        return -1;
    int validFrameCount = max(1, (int)round(totalFrameCount));
    return clamp(
        (int)resolvedSnapshotFrame,
        0,
        validFrameCount - 1);
}

float3 WXPBRotateByQuaternion(float3 value, float4 rotation)
{
    return value + 2.0 * cross(
        rotation.xyz,
        cross(rotation.xyz, value) + rotation.w * value);
}

float4 WXPBDecodeParticleRotation(float4 rotation)
{
    float rotationSqrMagnitude = dot(rotation, rotation);
    return rotationSqrMagnitude > 1e-10
        ? rotation * rsqrt(rotationSqrMagnitude)
        : float4(0.0, 0.0, 0.0, 1.0);
}

// Admission uses the same rounded flags as the full decoder. Readers can reject
// an inactive slot after D0 without fetching its geometry and surface fields.
bool WXPBIsVisibleParticlePayload(float4 positionFlags)
{
    return ((int)round(positionFlags.w) & WXPB_BAKED_VISIBLE_FLAG) != 0;
}

bool WXPBUsesQuadFrameOrAxis(float4 positionFlags)
{
#if defined(WXPB_OMIT_QUAD_FRAME_OR_AXIS)
    return false;
#else
    int flags = (int)round(positionFlags.w);
    int mode = (flags >> WXPB_BAKED_RENDER_MODE_SHIFT) & WXPB_BAKED_RENDER_MODE_MASK;
    int alignment = (flags >> WXPB_BAKED_RENDER_ALIGNMENT_SHIFT) & WXPB_BAKED_RENDER_ALIGNMENT_MASK;
    // Match the D5 union in WXPBDecodeParticlePayload. Keep the Stretch
    // field available even when the current transform makes its speed small.
    return mode == WXPB_RENDER_MODE_STRETCH ||
        (mode == WXPB_RENDER_MODE_BILLBOARD && alignment == WXPB_RENDER_ALIGNMENT_VELOCITY);
#endif
}

WXPBDecodedParticlePayload WXPBDecodeParticlePayloadCore(
    float4 positionFlags, float4 sizeModeParameters, float4 rotation,
    float4 uvRect, float4 color, float4 motionRoll)
{
    WXPBDecodedParticlePayload data = (WXPBDecodedParticlePayload)0;
    data.position = positionFlags.xyz;
    data.size = sizeModeParameters.xy;
    data.rotation = WXPBDecodeParticleRotation(rotation);
    data.flags = (int)round(positionFlags.w);
    data.renderMode = (data.flags >> WXPB_BAKED_RENDER_MODE_SHIFT) & WXPB_BAKED_RENDER_MODE_MASK;
    data.renderAlignment = (data.flags >> WXPB_BAKED_RENDER_ALIGNMENT_SHIFT) & WXPB_BAKED_RENDER_ALIGNMENT_MASK;
    data.pathValue = data.renderMode == WXPB_RENDER_MODE_MESH || data.renderMode == WXPB_RENDER_MODE_STRETCH
        ? sizeModeParameters.z : 0.0;
    data.uvRect = uvRect;
    data.color = color;
    data.velocity = motionRoll.xyz;
    data.allowCameraRoll = motionRoll.w;
    return data;
}

WXPBDecodedParticlePayload WXPBDecodeParticlePayload(
    float4 positionFlags, float4 sizeModeParameters, float4 rotation,
    float4 uvRect, float4 color, float4 motionRoll, float4 pivot, float4 frameOrAxis)
{
    WXPBDecodedParticlePayload data = WXPBDecodeParticlePayloadCore(
        positionFlags, sizeModeParameters, rotation, uvRect, color, motionRoll);
    data.pivot = pivot.xyz;
#if defined(WXPB_FIXED_VIEW_BILLBOARD)
    data.renderMode = WXPB_RENDER_MODE_BILLBOARD;
    data.renderAlignment = WXPB_RENDER_ALIGNMENT_VIEW;
    data.pathValue = 0.0;
#else
    // The union is selected by native mode/alignment, never by current speed or matrix.
    if (data.renderMode == WXPB_RENDER_MODE_BILLBOARD && data.renderAlignment == WXPB_RENDER_ALIGNMENT_VELOCITY)
    {
        data.sourceTotalVelocity = motionRoll.xyz;
        data.sourceEulerDegrees = float3(sizeModeParameters.zw, 0.0);
        data.sourceToNodeRotation = frameOrAxis;
    }
    else if (data.renderMode == WXPB_RENDER_MODE_STRETCH)
    {
        data.lengthScale = sizeModeParameters.w;
        data.nativeStretchAxis = frameOrAxis.xyz;
        data.hasNativeStretchAxis = frameOrAxis.w == WXPB_BAKED_VALID_SAMPLE;
    }
#endif
    return data;
}

void WXPBDecodeParticlePayloadRoll(
    float4 rotation,
    out float sinAngle,
    out float cosAngle)
{
    // Camera-facing modes consume the z/w half-angle pair. Normalize this
    // pair separately because a full 3D quaternion can also contain x/y.
    float2 halfAngle = rotation.zw;
    float halfAngleSqrMagnitude = dot(halfAngle, halfAngle);
    halfAngle = halfAngleSqrMagnitude > 1e-10
        ? halfAngle * rsqrt(halfAngleSqrMagnitude)
        : float2(0.0, 1.0);
    sinAngle = 2.0 * halfAngle.x * halfAngle.y;
    cosAngle = halfAngle.y * halfAngle.y - halfAngle.x * halfAngle.x;
}

#endif
