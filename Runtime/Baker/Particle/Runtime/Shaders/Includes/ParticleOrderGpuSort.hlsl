#ifndef WXPB_PARTICLE_ORDER_GPU_SORT_INCLUDED
#define WXPB_PARTICLE_ORDER_GPU_SORT_INCLUDED

// The sort passes use integer records and no SRP matrices or lighting.
#ifndef UNITY_ENABLE_CBUFFER
#define UNITY_ENABLE_CBUFFER
#endif
#include "HLSLSupport.cginc"

#if defined(SHADER_API_GLES3) || defined(SHADER_API_METAL) || defined(SHADER_API_VULKAN) || defined(SHADER_API_SWITCH)
#define TEXTURE2D_ARRAY_FLOAT(name) Texture2DArray_float name
#else
#define TEXTURE2D_ARRAY_FLOAT(name) Texture2DArray name
#endif
#define LOAD_TEXTURE2D(textureName, coord) textureName.Load(int3(coord, 0))
#define LOAD_TEXTURE2D_ARRAY(textureName, coord, slice) textureName.Load(int4(coord, slice, 0))

#include "../../ShaderContracts/WXPBGpuParticleOrderDynamic.cs.hlsl"
#include "BakedParticleData.hlsl"

WXPB_DECLARE_SORT_INPUT_UINT;

#define WXPB_SORT_MODE_NONE 0
#define WXPB_SORT_MODE_DISTANCE 1
#define WXPB_SORT_MODE_OLDEST 2
#define WXPB_SORT_MODE_YOUNGEST 3
#define WXPB_SORT_MODE_DEPTH 4
#define WXPB_SORT_MODE_DISTANCE_REVERSE 5
#define WXPB_SORT_MODE_DEPTH_REVERSE 6
#define WXPB_SORT_FLAG_NATIVE_POSITION 1.0
#define WXPB_SORT_FLAG_FALLBACK 4.0
#define WXPB_SORT_FLAG_CAMERA_PLANE 8.0
#define WXPB_SORT_FLAG_AGE_INPUT 32.0
#define WXPB_SORT_FLAG_REMAINING_LIFETIME 64.0
#define WXPB_SORT_FLAG_MESH_RAW_ORDINAL 128.0

struct WXPBSortVertexOutput
{
    float4 positionCS : SV_POSITION;
};

struct WXPBSortRecordOutput
{
    uint4 record : SV_Target0;
};

WXPBSortVertexOutput WXPBSortVertex(uint vertexId : SV_VertexID)
{
    // Fullscreen triangle: (0,0), (2,0), (0,2) in normalized device space.
    float2 uv = float2((vertexId << 1) & 2, vertexId & 2);
    WXPBSortVertexOutput output;
    output.positionCS = float4(uv * 2.0 - 1.0, 0.0, 1.0);
    return output;
}

float4 WXPBSortAtlasPosition(float2 pixel, float2 size)
{
    float2 clip = pixel / size * 2.0 - 1.0;
#if UNITY_UV_STARTS_AT_TOP
    clip.y = -clip.y;
#endif
    return float4(clip, 0.0, 1.0);
}

float2 WXPBSortAtlasCorner(uint corner)
{
    return float2(corner == 1u || corner == 4u || corner == 5u,
        corner == 2u || corner == 3u || corner == 5u);
}

uint2 WXPBSortPixelCoord(float4 positionCS, float4 passParams)
{
    return uint2(floor(positionCS.xy));
}

uint WXPBSortOrdinal(uint2 coord, float4 passParams)
{
    uint width = max(1u, (uint)round(passParams.z));
    return coord.y * width + coord.x;
}

bool WXPBSortIsReverseMode(int mode)
{
    return mode == WXPB_SORT_MODE_DISTANCE_REVERSE ||
        mode == WXPB_SORT_MODE_DEPTH_REVERSE;
}

bool WXPBSortIsAgeMode(int mode)
{
    return mode == WXPB_SORT_MODE_OLDEST || mode == WXPB_SORT_MODE_YOUNGEST;
}

float WXPBSortNativeDot(float3 a, float3 b)
{
    // Keep the three products and two sums explicit. The target build must be
    // checked for FMA/reassociation; this is the CPU NativeDot counterpart.
    precise float x = a.x * b.x;
    precise float y = a.y * b.y;
    precise float z = a.z * b.z;
    precise float xy = x + y;
    return xy + z;
}

uint WXPBSortOrderedKey(float key)
{
    uint bits = key == 0.0f ? 0u : asuint(key);
    return (bits & 0x80000000u) ? ~bits : (bits ^ 0x80000000u);
}

uint WXPBSortTie(int localSlot, int slotCount, bool spatial, bool reverse)
{
    uint local = (uint)localSlot;
    uint spatialTie = reverse ? local : (uint)(slotCount - 1 - localSlot);
    return spatial ? spatialTie : local;
}

uint4 WXPBSortGenerateRecord(WXPB_PAYLOAD_SOURCE(payload), uint2 coord, float4 sortRange, float4 sortMode, float4 cameraPlane,
    float4x4 viewMotion, float4 passParams, float4 frameBlock, float4 frameBlock2,
    float4 previousBlock, float4 previousBlock2, float4 blockMap, float2 sourceScaleBias)
{
    int slotStart = (int)round(sortRange.x);
    int slotCount = (int)round(sortRange.y);
    int sortCapacity = (int)round(sortRange.z);
    int frame = (int)round(sortRange.w);
    int mode = (int)round(sortMode.x);
    int sortFlags = (int)round(sortMode.z);
    uint ordinal = WXPBSortOrdinal(coord, passParams);
    bool reverse = WXPBSortIsReverseMode(mode);
    bool spatial = reverse || mode == WXPB_SORT_MODE_DISTANCE || mode == WXPB_SORT_MODE_DEPTH;

    if (ordinal >= (uint)max(0, sortCapacity) ||
        slotCount <= 0 ||
        slotStart < 0)
        return uint4(3u, 0u, ordinal, 0xffffffffu);

    if (ordinal >= (uint)slotCount)
        return uint4(2u, 0u, ordinal, 0xffffffffu);

    int localSlot = (int)ordinal;
    int globalSlot = slotStart + localSlot;
    // D0 and the optional native-position/age field share one canonical slot.
    // Keep codec zero-field behavior on failure; fallback decoding below owns
    // the resulting flags and record category just as before.
    WXPBPayloadAddress address;
    WXPBResolvePayloadAddress(payload, frame, globalSlot, frameBlock, frameBlock2,
        previousBlock, previousBlock2, blockMap, address);
    float4 positionFlags = WXPBLoadPayloadField(
        payload, address, WXPB_BAKED_ROW_POSITION_FLAGS);
    bool fallback = (sortFlags & (int)WXPB_SORT_FLAG_FALLBACK) != 0;
    float packedFlags = positionFlags.w;
    if (fallback)
    {
        precise float scaledFlags = packedFlags * sourceScaleBias.x;
        packedFlags = scaledFlags + sourceScaleBias.y;
    }

    uint tie = WXPBSortTie(localSlot, slotCount, spatial, reverse);
    if (((int)round(packedFlags) & 1) == 0)
        return uint4(1u, 0u, tie, (uint)globalSlot);

    if (WXPBSortIsAgeMode(mode))
    {
        int requiredAgeFlags = ((int)WXPB_SORT_FLAG_AGE_INPUT) |
            ((int)WXPB_SORT_FLAG_REMAINING_LIFETIME);
        if ((sortFlags & requiredAgeFlags) != requiredAgeFlags)
            return uint4(3u, 0u, tie, (uint)globalSlot);
        float lifetime = WXPBLoadPayloadField(
            payload, address, WXPB_BAKED_ROW_RENDERER_STATE).a;
        bool validLifetime = isfinite(lifetime) && lifetime > 0.0;
        bool oldest = mode == WXPB_SORT_MODE_OLDEST;
        float ageKey = oldest ? -lifetime : lifetime;
        uint raw = (uint)localSlot;
        if ((sortFlags & (int)WXPB_SORT_FLAG_MESH_RAW_ORDINAL) != 0)
        {
            float ordinalInput = WXPBLoadPayloadField(
                payload, address, WXPB_BAKED_ROW_NATIVE_POSITION).x;
            if (!isfinite(ordinalInput) || ordinalInput < 0.0 ||
                ordinalInput >= (float)slotCount || ordinalInput != round(ordinalInput))
                return uint4(3u, 0u, tie, (uint)globalSlot);
            raw = (uint)ordinalInput;
        }
        tie = oldest ? (uint)(slotCount - 1) - raw : raw;
        return uint4(validLifetime ? 0u : 3u, validLifetime ? WXPBSortOrderedKey(ageKey) : 0u, tie, (uint)globalSlot);
    }
    if (!spatial)
        return uint4(mode == WXPB_SORT_MODE_NONE ? 0u : 3u,
            mode == WXPB_SORT_MODE_NONE ? WXPBSortOrderedKey(0.0) : 0u, tie, (uint)globalSlot);

    float3 position = positionFlags.xyz;
    if ((sortFlags & (int)WXPB_SORT_FLAG_NATIVE_POSITION) != 0)
        position = WXPBLoadPayloadField(
            payload, address, WXPB_BAKED_ROW_NATIVE_POSITION).xyz;
    else if (fallback)
    {
        precise float3 scaledPosition = position * sourceScaleBias.x;
        position = scaledPosition + sourceScaleBias.y;
    }

    float key;
    if ((sortFlags & (int)WXPB_SORT_FLAG_CAMERA_PLANE) != 0)
    {
        precise float q0 =
            WXPBSortNativeDot(position, cameraPlane.xyz) +
            cameraPlane.w;
        float q = min(q0, -1e-6);
        key = reverse ? -q : q;
    }
    else
    {
        precise float4 viewPosition = mul(
            viewMotion,
            float4(position, 1.0));
        float distanceSquared = WXPBSortNativeDot(viewPosition.xyz, viewPosition.xyz);
        key = reverse ? distanceSquared : -distanceSquared;
    }

    bool keyValid = isfinite(key);
    return uint4(keyValid ? 0u : 3u, keyValid ? WXPBSortOrderedKey(key) : 0u, tie, (uint)globalSlot);
}

uint4 WXPBSortGenerateRecord(uint2 coord)
{
    return WXPBSortGenerateRecord(WXPB_PRIMARY_PAYLOAD_SOURCE, coord, WXPB_PROP_SORT_RANGE_PARAMS, WXPB_PROP_SORT_MODE_PARAMS,
        WXPB_PROP_SORT_CAMERA_PLANE, WXPB_PROP_SORT_VIEW_MOTION, WXPB_PROP_SORT_PASS_PARAMS,
        WXPB_PROP_FRAME_BLOCK, WXPB_PROP_FRAME_BLOCK2, WXPB_PROP_PREVIOUS_FRAME_BLOCK,
        WXPB_PROP_PREVIOUS_FRAME_BLOCK2, WXPB_PROP_BLOCK_MAP_PARAMS, WXPB_PROP_SORT_SOURCE_PARAMS.xy);
}

uint4 WXPBSortLoadRecord(uint ordinal, uint widthMask, uint widthShift)
{
    return LOAD_TEXTURE2D(WXPB_PROP_SORT_INPUT,
        int2(ordinal & widthMask, ordinal >> widthShift));
}

// Lexicographic comparison without field-dependent control flow.
bool WXPBSortLessOrEqual(uint4 left, uint4 right)
{
    left.x &= 3u;
    right.x &= 3u;
    uint4 less = uint4(left < right);
    uint4 equal = uint4(left == right);
    return (less.x | (equal.x & (less.y | (equal.y &
        (less.z | (equal.z & (less.w | equal.w))))))) != 0u;
}

uint4 WXPBSortSelectRecord(bool selectFirst, uint4 first, uint4 second)
{
    // The fused GLES compare lost the high 16 bits when selecting with a mask.
    UNITY_BRANCH if (selectFirst)
        return first;
    return second;
}

uint4 WXPBSortSeedRecord(uint ordinal, uint pageBase, uint span, uint widthMask, uint widthShift)
{
    uint rank = (ordinal - pageBase) & (span - 1u);
    uint first = ordinal - rank;
    uint4 a = WXPBSortLoadRecord(first, widthMask, widthShift);
    uint4 b = WXPBSortLoadRecord(first + 1u, widthMask, widthShift);
    bool ab = WXPBSortLessOrEqual(a, b);
    UNITY_BRANCH if (span == 2u)
    {
        UNITY_BRANCH if (rank == 0u)
            return WXPBSortSelectRecord(ab, a, b);
        return WXPBSortSelectRecord(ab, b, a);
    }

    uint4 c = WXPBSortLoadRecord(first + 2u, widthMask, widthShift);
    uint4 d = WXPBSortLoadRecord(first + 3u, widthMask, widthShift);
    bool cd = WXPBSortLessOrEqual(c, d);
    uint4 low0 = WXPBSortSelectRecord(ab, a, b);
    uint4 high0 = WXPBSortSelectRecord(ab, b, a);
    uint4 low1 = WXPBSortSelectRecord(cd, c, d);
    uint4 high1 = WXPBSortSelectRecord(cd, d, c);

    // Rank selects the record operands. Comparing a predicate with the rank
    // predicate let GLES compare two differently encoded integer masks.
    UNITY_BRANCH if (rank < 2u)
    {
        bool firstMin = WXPBSortLessOrEqual(low0, low1);
        if (rank == 0u) return WXPBSortSelectRecord(firstMin, low0, low1);
        uint4 inside = WXPBSortSelectRecord(firstMin, high0, high1);
        uint4 other = WXPBSortSelectRecord(firstMin, low1, low0);
        return WXPBSortSelectRecord(WXPBSortLessOrEqual(inside, other), inside, other);
    }

    bool firstMaxIsLower = WXPBSortLessOrEqual(high0, high1);
    if (rank == 3u) return WXPBSortSelectRecord(firstMaxIsLower, high1, high0);
    uint4 upperInside = WXPBSortSelectRecord(firstMaxIsLower, low1, low0);
    uint4 upperOther = WXPBSortSelectRecord(firstMaxIsLower, high0, high1);
    return WXPBSortSelectRecord(WXPBSortLessOrEqual(upperInside, upperOther), upperOther, upperInside);
}

uint4 WXPBSortCompareRecord(uint2 coord, uint pageBase, uint seedSpan)
{
    // Compare parameters are (span, width-1, width, log2(width)). A negative
    // span selects the fused first stage; region geometry supplies span 2 or 4.
    float4 passParams = WXPB_PROP_SORT_PASS_PARAMS;
    uint widthMask = (uint)round(passParams.y);
    uint widthShift = (uint)round(passParams.w);
    uint ordinal = WXPBSortOrdinal(coord, passParams);
    UNITY_BRANCH if (passParams.x < 0.0)
        return WXPBSortSeedRecord(ordinal, pageBase, seedSpan, widthMask, widthShift);
    uint span = (uint)round(passParams.x);
    uint runLength = span >> 1;
    uint rank = (ordinal - pageBase) & (span - 1u);
    uint leftBase = ordinal - rank;
    uint rightBase = leftBase + runLength;
    uint low = rank > runLength ? rank - runLength : 0u;
    uint high = min(rank, runLength);

    // Rank zero has no search iteration and therefore no retained candidate.
    if (rank == 0u)
    {
        uint4 firstLeft = WXPBSortLoadRecord(leftBase, widthMask, widthShift);
        uint4 firstRight = WXPBSortLoadRecord(rightBase, widthMask, widthShift);
        return WXPBSortLessOrEqual(firstLeft, firstRight) ? firstLeft : firstRight;
    }

    uint4 leftCandidate = uint4(0u, 0u, 0u, 0u);
    uint4 rightCandidate = uint4(0u, 0u, 0u, 0u);
    // Split the first rank records between two ascending runs. While searching,
    // left < high <= rank guarantees right > 0 and both loads are in their run.
    while (low < high)
    {
        uint left = low + ((high - low) >> 1);
        uint right = rank - left;
        uint4 leftRecord = WXPBSortLoadRecord(leftBase + left, widthMask, widthShift);
        uint4 previousRight = WXPBSortLoadRecord(rightBase + right - 1u, widthMask, widthShift);
        if (WXPBSortLessOrEqual(leftRecord, previousRight))
        {
            low = left + 1u;
            rightCandidate = previousRight;
        }
        else
        {
            high = left;
            leftCandidate = leftRecord;
        }
    }

    // A lowered upper bound records L[high]. An increased lower bound
    // records R[rank - low]. Each is already the final candidate once
    // the two bounds meet, unless that bound never moved.
    uint right = rank - low;
    if (low == runLength) return rightCandidate;
    if (right == runLength) return leftCandidate;

    // Any remaining unchanged bound is at the start of its run.
    bool needRight = low == 0u;
    UNITY_BRANCH if (needRight || right == 0u)
    {
        uint missingOrdinal = needRight ? rightBase + right : leftBase + low;
        uint4 missing = WXPBSortLoadRecord(missingOrdinal, widthMask, widthShift);
        leftCandidate = WXPBSortSelectRecord(needRight, leftCandidate, missing);
        rightCandidate = WXPBSortSelectRecord(needRight, missing, rightCandidate);
    }
    return WXPBSortLessOrEqual(leftCandidate, rightCandidate) ? leftCandidate : rightCandidate;
}

#endif
