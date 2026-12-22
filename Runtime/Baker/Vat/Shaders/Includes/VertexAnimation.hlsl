#ifndef WXGAME_VERTEX_ANIMATION_INCLUDED
#define WXGAME_VERTEX_ANIMATION_INCLUDED

#if defined(WXGB_SKINNING_DATA) || defined(WXGB_SKINNING_POS_ROT)
    #define WXGB_ANY_SKINNING_DATA 1
#endif

#if !defined(TEXTURE2D_ARRAY)
    #define TEXTURE2D_ARRAY(textureName) UNITY_DECLARE_TEX2DARRAY_NOSAMPLER(textureName)
#endif

TEXTURE2D_ARRAY(_PositionTexture);
#if defined(WXGB_ANY_SKINNING_DATA)
TEXTURE2D_ARRAY(_SkinningTexture);
TEXTURE2D_ARRAY(_SkinWeightTexture);
#endif

#ifndef WXGB_LOAD_TEXTURE2D_ARRAY
    #if defined(LOAD_TEXTURE2D_ARRAY)
        #define WXGB_LOAD_TEXTURE2D_ARRAY( \
            textureName, coordinate, arrayIndex, textureSize) \
            LOAD_TEXTURE2D_ARRAY(textureName, coordinate, arrayIndex)
    #else
        #define WXGB_LOAD_TEXTURE2D_ARRAY( \
            textureName, coordinate, arrayIndex, textureSize) \
            textureName.Load(int4((coordinate), (arrayIndex), 0))
    #endif
#endif

float4 _PositionDecodeCenter;
float4 _PositionDecodeExtent;
float4 _PositionTextureLayout;
#if defined(WXGB_ANY_SKINNING_DATA)
float4 _SkinningTextureLayout;
float4 _SkinWeightTextureLayout;
float _SkinningBoneCount;
#endif

UNITY_INSTANCING_BUFFER_START(WXGBAnimationInstanceData)
    UNITY_DEFINE_INSTANCED_PROP(float4, _CurrentClipData)
    UNITY_DEFINE_INSTANCED_PROP(float4, _NextClipData)
    UNITY_DEFINE_INSTANCED_PROP(float4, _LayerClipData2)
    UNITY_DEFINE_INSTANCED_PROP(float4, _LayerClipData3)
    UNITY_DEFINE_INSTANCED_PROP(float4, _LayerPlaybackStartTimes)
    UNITY_DEFINE_INSTANCED_PROP(float4, _LayerClipWeights)
    UNITY_DEFINE_INSTANCED_PROP(float, _PlaybackStartTime)
    UNITY_DEFINE_INSTANCED_PROP(float, _NextPlaybackStartTime)
    UNITY_DEFINE_INSTANCED_PROP(float, _CrossFadeStartTime)
    UNITY_DEFINE_INSTANCED_PROP(float, _CrossFadeDuration)
    UNITY_DEFINE_INSTANCED_PROP(float, _MotionBlendWeight)
    UNITY_DEFINE_INSTANCED_PROP(float, _LayeredMotionEnabled)
    UNITY_DEFINE_INSTANCED_PROP(float, _padding0)
    UNITY_DEFINE_INSTANCED_PROP(float, _padding1)
UNITY_INSTANCING_BUFFER_END(WXGBAnimationInstanceData)

// CPU-precomputed 4-layer frame pairs (see WxRenderer instancing A1 design).
// Loose top-level globals on purpose: the GLSL instancing injector redirects
// reads to the instanced attributes and the driver DCEs these declarations.
// Declared via `#pragma shader_feature_local _ WXGB_PRECOMPUTED_FRAMES` in
// shader passes and VertexAnimationShaderSourceTransformer.
#if defined(WXGB_PRECOMPUTED_FRAMES)
// Skinning + AvatarMask falls back to the classic path (see
// WxVatAttributeEligibility); BakedVertices ignores WXGB_LAYER_MASK.
#if !(defined(WXGB_LAYER_MASK) && defined(WXGB_ANY_SKINNING_DATA))
    #define WXGB_FRAME_INTERP 1
#endif
uint4 _WxVatFramesPlaceholder;
float4 _WxVatFracsPlaceholder;
float4 _WxVatWeightsPlaceholder;
#endif

struct WXGBFrameSet
{
    int4 frames;
    float4 weights;
#if defined(WXGB_FRAME_INTERP)
    int4 framesB;
    float4 weightsB;
#endif
};

#if defined(WXGB_FRAME_INTERP)
    #define WXGB_FRAME_SET_SLOT_COUNT 8
#else
    #define WXGB_FRAME_SET_SLOT_COUNT 4
#endif

#include "GpuBakeDataTexture.hlsl"

// Rounds values that are known to be non-negative integers stored as float
// (layouts, frame indices, bone indices). round() lowers to roundEven() on
// GLSL ES 3.0, which ANGLE expands to ~14 instructions per component.
int WXGBRoundNonNegative(float value)
{
    return (int)(value + 0.5);
}

int4 WXGBRoundNonNegative(float4 value)
{
    return (int4)(value + 0.5);
}

int WXGBResolveFrame(float4 clipData, float playbackStartTime)
{
    int startFrame = max(0, WXGBRoundNonNegative(clipData.x));
    uint frameCount = (uint)max(1, WXGBRoundNonNegative(clipData.y));
    float sampleRate = max(0.0001, clipData.z);
    float localTime = max(0.0, _Time.y - playbackStartTime);
    uint localFrame =
        (uint)max(0, (int)floor(localTime * sampleRate));

    if (
#if defined(WXGB_LAYER_MASK)
        fmod(floor(clipData.w + 0.5), 2.0) > 0.5
#else
        clipData.w > 0.5
#endif
    )
        localFrame %= frameCount;
    else
        localFrame = min(localFrame, frameCount - 1);

    return startFrame + (int)localFrame;
}

#if defined(WXGB_FRAME_INTERP)
void WXGBUnpackPrecomputedSlot(
    uint packedPair,
    float rawFrac,
    float weight,
    int maxFrameIndex,
    out int frameA,
    out int frameB,
    out float weightA,
    out float weightB)
{
    frameA = min((int)(packedPair & 0xFFFFu), maxFrameIndex);
    frameB = min((int)(packedPair >> 16u), maxFrameIndex);
    float frac = saturate(rawFrac);
    bool hasInterp = (frameA != frameB) && (frac > 0.0001);
    weightA = hasInterp ? (weight * (1.0 - frac)) : weight;
    weightB = hasInterp ? (weight * frac) : 0.0;
}

WXGBFrameSet WXGBUnpackPrecomputedFrameSet(int totalFrameCount)
{
    int maxFrameIndex = max(0, totalFrameCount - 1);
    float4 weights = _WxVatWeightsPlaceholder;
    float weightSum =
        weights.x + weights.y + weights.z + weights.w;
    if (weightSum > 0.0001)
        weights /= weightSum;
    else
        weights = float4(1.0, 0.0, 0.0, 0.0);

    WXGBFrameSet result;
    WXGBUnpackPrecomputedSlot(
        _WxVatFramesPlaceholder.x,
        _WxVatFracsPlaceholder.x,
        weights.x,
        maxFrameIndex,
        result.frames.x,
        result.framesB.x,
        result.weights.x,
        result.weightsB.x);
    WXGBUnpackPrecomputedSlot(
        _WxVatFramesPlaceholder.y,
        _WxVatFracsPlaceholder.y,
        weights.y,
        maxFrameIndex,
        result.frames.y,
        result.framesB.y,
        result.weights.y,
        result.weightsB.y);
    WXGBUnpackPrecomputedSlot(
        _WxVatFramesPlaceholder.z,
        _WxVatFracsPlaceholder.z,
        weights.z,
        maxFrameIndex,
        result.frames.z,
        result.framesB.z,
        result.weights.z,
        result.weightsB.z);
    WXGBUnpackPrecomputedSlot(
        _WxVatFramesPlaceholder.w,
        _WxVatFracsPlaceholder.w,
        weights.w,
        maxFrameIndex,
        result.frames.w,
        result.framesB.w,
        result.weights.w,
        result.weightsB.w);
    return result;
}
#endif

WXGBFrameSet WXGBMakeClassicFrameSet(int4 frames, float4 weights)
{
    WXGBFrameSet result;
    result.frames = frames;
    result.weights = weights;
#if defined(WXGB_FRAME_INTERP)
    result.framesB = int4(0, 0, 0, 0);
    result.weightsB = float4(0.0, 0.0, 0.0, 0.0);
#endif
    return result;
}

#if defined(WXGB_FRAME_INTERP) && defined(WXGB_ANY_SKINNING_DATA)
void WXGBGetFrameSetSlot(
    WXGBFrameSet frameSet,
    int slotIndex,
    out int frameIndex,
    out float weight)
{
    int4 frames = frameSet.frames;
    float4 weights = frameSet.weights;
    if (slotIndex >= 4)
    {
        frames = frameSet.framesB;
        weights = frameSet.weightsB;
        slotIndex -= 4;
    }
    frameIndex = slotIndex == 0
        ? frames.x
        : (slotIndex == 1
            ? frames.y
            : (slotIndex == 2 ? frames.z : frames.w));
    weight = slotIndex == 0
        ? weights.x
        : (slotIndex == 1
            ? weights.y
            : (slotIndex == 2 ? weights.z : weights.w));
}
#endif

float3 WXGBDecodeOctahedral(float2 packedDirection)
{
    float2 encoded = packedDirection * 2.0 - 1.0;
    float3 direction = float3(
        encoded.x,
        encoded.y,
        1.0 - abs(encoded.x) - abs(encoded.y));
    float fold = saturate(-direction.z);
    direction.xy +=
        direction.xy >= 0.0 ? -fold : fold;
    return normalize(direction);
}

float3 WXGBDecodePackedPositionDelta10(float4 packedPosition)
{
    float4 bytes = floor(packedPosition * 255.0 + 0.5);
    float3 quantized = float3(
        bytes.x + fmod(bytes.y, 4.0) * 256.0,
        floor(bytes.y * 0.25) + fmod(bytes.z, 16.0) * 64.0,
        floor(bytes.z * (1.0 / 16.0)) +
            fmod(bytes.w, 64.0) * 16.0);
    return
        (quantized * (2.0 / 1023.0) - 1.0) *
        _PositionDecodeExtent.xyz +
        _PositionDecodeCenter.xyz;
}

void WXGBLoadVertexData(
    uint vertexId,
    int frameIndex,
    float3 referencePositionOS,
    out float3 positionOS,
    out float3 normalOS,
    out float4 tangentOS)
{
    int totalFrameCount =
        max(1, WXGBRoundNonNegative(_PositionTextureLayout.z));
    int pageWidth =
        max(1, WXGBRoundNonNegative(_PositionTextureLayout.x));
    int pageHeight =
        max(1, WXGBRoundNonNegative(_PositionTextureLayout.y));
    int3 positionCoord = WXGBGetDataTextureCoord(
        frameIndex,
        (int)vertexId,
        0,
        2,
        totalFrameCount,
        pageWidth,
        pageHeight);
    int3 directionCoord = WXGBAdvanceDataTextureCoord(
        positionCoord,
        pageWidth,
        pageHeight);
    float4 packedPosition = WXGB_LOAD_TEXTURE2D_ARRAY(
        _PositionTexture,
        positionCoord.xy,
        positionCoord.z,
        _PositionTextureLayout.xy);
    float4 packedDirections = WXGB_LOAD_TEXTURE2D_ARRAY(
        _PositionTexture,
        directionCoord.xy,
        directionCoord.z,
        _PositionTextureLayout.xy);
#if defined(WXGB_PACKED_POSITION_DELTA10)
    float4 packedBytes = floor(packedPosition * 255.0 + 0.5);
    positionOS =
        referencePositionOS +
        WXGBDecodePackedPositionDelta10(packedPosition);
#else
    positionOS =
        (packedPosition.xyz * 2.0 - 1.0) *
        _PositionDecodeExtent.xyz +
        _PositionDecodeCenter.xyz;
#endif
    normalOS = WXGBDecodeOctahedral(packedDirections.xy);
#if defined(WXGB_PACKED_POSITION_DELTA10)
    tangentOS = float4(
        WXGBDecodeOctahedral(packedDirections.zw),
        fmod(floor(packedBytes.w * (1.0 / 64.0)), 2.0) < 0.5
            ? -1.0
            : 1.0);
#else
    tangentOS = float4(
        WXGBDecodeOctahedral(packedDirections.zw),
        packedPosition.w < 0.5 ? -1.0 : 1.0);
#endif
}

#if !defined(WXGB_ANY_SKINNING_DATA) && (defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE) || defined(WXGB_PRECOMPUTED_FRAMES))
void WXGBAccumulateVertexFrame(
    uint vertexId,
    int frameIndex,
    float weight,
    float3 referencePositionOS,
    inout float3 accumPosition,
    inout float3 accumNormal,
    inout float4 accumTangent)
{
    if (weight <= 0.0001)
        return;
    float3 samplePosition;
    float3 sampleNormal;
    float4 sampleTangent;
    WXGBLoadVertexData(
        vertexId,
        frameIndex,
        referencePositionOS,
        samplePosition,
        sampleNormal,
        sampleTangent);
    accumPosition += samplePosition * weight;
    accumNormal += sampleNormal * weight;
    accumTangent += sampleTangent * weight;
}

void WXGBSampleBlendedVertexData(
    uint vertexId,
    float3 referencePositionOS,
    WXGBFrameSet frameSet,
    out float3 positionOS,
    out float3 normalOS,
    out float4 tangentOS)
{
    float3 accumPosition = 0.0;
    float3 accumNormal = 0.0;
    float4 accumTangent = 0.0;

    WXGBAccumulateVertexFrame(vertexId, frameSet.frames.x, frameSet.weights.x, referencePositionOS, accumPosition, accumNormal, accumTangent);
    WXGBAccumulateVertexFrame(vertexId, frameSet.frames.y, frameSet.weights.y, referencePositionOS, accumPosition, accumNormal, accumTangent);
    WXGBAccumulateVertexFrame(vertexId, frameSet.frames.z, frameSet.weights.z, referencePositionOS, accumPosition, accumNormal, accumTangent);
    WXGBAccumulateVertexFrame(vertexId, frameSet.frames.w, frameSet.weights.w, referencePositionOS, accumPosition, accumNormal, accumTangent);
#if defined(WXGB_FRAME_INTERP)
    WXGBAccumulateVertexFrame(vertexId, frameSet.framesB.x, frameSet.weightsB.x, referencePositionOS, accumPosition, accumNormal, accumTangent);
    WXGBAccumulateVertexFrame(vertexId, frameSet.framesB.y, frameSet.weightsB.y, referencePositionOS, accumPosition, accumNormal, accumTangent);
    WXGBAccumulateVertexFrame(vertexId, frameSet.framesB.z, frameSet.weightsB.z, referencePositionOS, accumPosition, accumNormal, accumTangent);
    WXGBAccumulateVertexFrame(vertexId, frameSet.framesB.w, frameSet.weightsB.w, referencePositionOS, accumPosition, accumNormal, accumTangent);
#endif

    positionOS = accumPosition;
    normalOS = normalize(accumNormal);
    tangentOS = float4(
        normalize(accumTangent.xyz),
        accumTangent.w < 0.0 ? -1.0 : 1.0);
}
#endif

#if defined(WXGB_SKINNING_POS_ROT) || defined(WXGB_LAYER_MASK)
void WXGBSkinningPosRotToRows(
    float4 posScale,
    float4 rot,
    out float4 row0,
    out float4 row1,
    out float4 row2)
{
    float scale = posScale.w;
    float qNormSq = dot(rot, rot);
    float twoScaleOverNormSq = qNormSq > 1e-8
        ? (2.0 * scale) / max(qNormSq, 1e-8)
        : 0.0;
    float3 kq = rot.xyz * twoScaleOverNormSq;
    float wx = rot.w * kq.x;
    float wy = rot.w * kq.y;
    float wz = rot.w * kq.z;
    float xx = rot.x * kq.x;
    float xy = rot.x * kq.y;
    float xz = rot.x * kq.z;
    float yy = rot.y * kq.y;
    float yz = rot.y * kq.z;
    float zz = rot.z * kq.z;

    row0 = float4(scale - (yy + zz), xy - wz, xz + wy, posScale.x);
    row1 = float4(xy + wz, scale - (xx + zz), yz - wx, posScale.y);
    row2 = float4(xz - wy, yz + wx, scale - (xx + yy), posScale.z);
}
#endif

#if defined(WXGB_LAYER_MASK)
float4 WXGBMulQuat(float4 a, float4 b)
{
    return float4(
        a.w * b.xyz + b.w * a.xyz + cross(a.xyz, b.xyz),
        a.w * b.w - dot(a.xyz, b.xyz));
}

float4 WXGBSafeNormalizeQuat(float4 q)
{
    float lenSq = dot(q, q);
    return lenSq > 1e-8
        ? q * rsqrt(lenSq)
        : float4(0.0, 0.0, 0.0, 1.0);
}

void WXGBApplyPosRotCorrection(
    float3 corrPos,
    float4 corrScaledRot,
    inout float4 posScale,
    inout float4 rot)
{
    float sC = dot(corrScaledRot, corrScaledRot);
    float3 t = 2.0 * cross(corrScaledRot.xyz, posScale.xyz);
    posScale.xyz =
        sC * posScale.xyz +
        corrScaledRot.w * t +
        cross(corrScaledRot.xyz, t) +
        corrPos;
    posScale.w *= sC;
    rot = WXGBMulQuat(corrScaledRot, rot);
}

void WXGBApplyMatrixCorrection(
    float4 cRow0,
    float4 cRow1,
    float4 cRow2,
    inout float4 row0,
    inout float4 row1,
    inout float4 row2)
{
    float4 out0 = float4(
        cRow0.x * row0.xyz + cRow0.y * row1.xyz + cRow0.z * row2.xyz,
        cRow0.x * row0.w + cRow0.y * row1.w + cRow0.z * row2.w + cRow0.w);
    float4 out1 = float4(
        cRow1.x * row0.xyz + cRow1.y * row1.xyz + cRow1.z * row2.xyz,
        cRow1.x * row0.w + cRow1.y * row1.w + cRow1.z * row2.w + cRow1.w);
    float4 out2 = float4(
        cRow2.x * row0.xyz + cRow2.y * row1.xyz + cRow2.z * row2.xyz,
        cRow2.x * row0.w + cRow2.y * row1.w + cRow2.z * row2.w + cRow2.w);
    row0 = out0;
    row1 = out1;
    row2 = out2;
}
#endif

#if defined(WXGB_SKINNING_POS_ROT)
void WXGBLoadSkinningPosRot(
    int frameIndex,
    int boneIndex,
    int totalFrameCount,
    int pageWidth,
    int pageHeight,
    out float4 posScale,
    out float4 rot)
{
    int3 coord0, coord1;
    // One logical row per bone: adjacent fields never wrap. Check height
    // as well, since a legacy multi-page texture can have the same width.
    [branch]
    if (pageWidth == totalFrameCount * 2 &&
        pageHeight >= WXGBRoundNonNegative(_SkinningBoneCount))
    {
        coord0 = int3(frameIndex * 2, boneIndex, 0);
        coord1 = coord0 + int3(1, 0, 0);
    }
    else
    {
        coord0 = WXGBGetDataTextureCoord(
            frameIndex, boneIndex, 0, 2, totalFrameCount, pageWidth, pageHeight);
        coord1 = WXGBAdvanceDataTextureCoord(coord0, pageWidth, pageHeight);
    }
    posScale = WXGB_LOAD_TEXTURE2D_ARRAY(
        _SkinningTexture,
        coord0.xy,
        coord0.z,
        _SkinningTextureLayout.xy);
    rot = WXGB_LOAD_TEXTURE2D_ARRAY(
        _SkinningTexture,
        coord1.xy,
        coord1.z,
        _SkinningTextureLayout.xy);
}

#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE) || defined(WXGB_LAYER_MASK) || defined(WXGB_PRECOMPUTED_FRAMES)
void WXGBPosRotToDualQuat(
    float3 pos,
    float4 qReal,
    out float4 qDual)
{
    qDual = float4(
         0.5 * ( pos.x * qReal.w + pos.y * qReal.z - pos.z * qReal.y),
         0.5 * (-pos.x * qReal.z + pos.y * qReal.w + pos.z * qReal.x),
         0.5 * ( pos.x * qReal.y - pos.y * qReal.x + pos.z * qReal.w),
         0.5 * (-pos.x * qReal.x - pos.y * qReal.y - pos.z * qReal.z));
}

void WXGBDualQuatToPosRot(
    float4 blendedReal,
    float4 blendedDual,
    float blendedScale,
    out float4 posScale,
    out float4 unitReal)
{
    float lenSq = dot(blendedReal, blendedReal);
    if (lenSq > 1e-8)
    {
        float invLen = rsqrt(lenSq);
        unitReal = blendedReal * invLen;
        float4 unitDual = blendedDual * invLen;
        float3 pos = 2.0 * (
            unitReal.w * unitDual.xyz -
            unitDual.w * unitReal.xyz +
            cross(unitReal.xyz, unitDual.xyz));
        posScale = float4(pos, blendedScale);
    }
    else
    {
        unitReal = float4(0.0, 0.0, 0.0, 1.0);
        posScale = float4(0.0, 0.0, 0.0, blendedScale);
    }
}

void WXGBAccumulateDualQuat(
    float4 ps,
    float4 rot,
    float weight,
    inout float4 blendedReal,
    inout float4 blendedDual,
    inout float blendedScale,
    inout bool hasAny)
{
    float4 qReal = rot;
    float qLenSq = dot(qReal, qReal);
    if (qLenSq > 1e-8)
        qReal *= rsqrt(qLenSq);
    else
        qReal = float4(0.0, 0.0, 0.0, 1.0);

    float4 qDual;
    WXGBPosRotToDualQuat(ps.xyz, qReal, qDual);

    if (!hasAny)
    {
        blendedReal = qReal * weight;
        blendedDual = qDual * weight;
        blendedScale = ps.w * weight;
        hasAny = true;
    }
    else
    {
        float sign = dot(blendedReal, qReal) < 0.0 ? -1.0 : 1.0;
        float signedWeight = sign * weight;
        blendedReal += qReal * signedWeight;
        blendedDual += qDual * signedWeight;
        blendedScale += ps.w * weight;
    }
}

bool WXGBAccumulatePosRotFrame(
    int frameIndex,
    float weight,
    int boneIndex,
    int totalFrameCount,
    int pageWidth,
    int pageHeight,
    inout float4 blendedReal,
    inout float4 blendedDual,
    inout float blendedScale,
    inout bool hasAny,
    out float4 fastPosScale,
    out float4 fastRot)
{
    fastPosScale = 0.0;
    fastRot = float4(0.0, 0.0, 0.0, 1.0);
    if (weight <= 0.0001)
        return false;

    float4 ps, r;
    WXGBLoadSkinningPosRot(
        frameIndex,
        boneIndex,
        totalFrameCount,
        pageWidth,
        pageHeight,
        ps,
        r);
    if (!hasAny && weight >= 0.9999)
    {
        fastPosScale = ps;
        fastRot = r;
        return true;
    }
    WXGBAccumulateDualQuat(
        ps,
        r,
        weight,
        blendedReal,
        blendedDual,
        blendedScale,
        hasAny);
    return false;
}

void WXGBSampleBlendedPosRotDualQuat(
    int boneIndex,
    WXGBFrameSet frameSet,
    int totalFrameCount,
    int pageWidth,
    int pageHeight,
    out float4 blendedPosScale,
    out float4 blendedRot)
{
    float4 blendedReal = 0.0;
    float4 blendedDual = 0.0;
    float blendedScale = 0.0;
    bool hasAny = false;
    float4 fastPS, fastR;

#if defined(WXGB_FRAME_INTERP)
    [loop]
    for (int slotIndex = 0;
         slotIndex < WXGB_FRAME_SET_SLOT_COUNT;
         slotIndex++)
    {
        int frameIndex;
        float weight;
        WXGBGetFrameSetSlot(frameSet, slotIndex, frameIndex, weight);
        if (WXGBAccumulatePosRotFrame(
                frameIndex,
                weight,
                boneIndex,
                totalFrameCount,
                pageWidth,
                pageHeight,
                blendedReal,
                blendedDual,
                blendedScale,
                hasAny,
                fastPS,
                fastR))
        {
            blendedPosScale = fastPS;
            blendedRot = fastR;
            return;
        }
    }
#else
    if (WXGBAccumulatePosRotFrame(frameSet.frames.x, frameSet.weights.x, boneIndex, totalFrameCount, pageWidth, pageHeight, blendedReal, blendedDual, blendedScale, hasAny, fastPS, fastR))
    {
        blendedPosScale = fastPS;
        blendedRot = fastR;
        return;
    }
    if (WXGBAccumulatePosRotFrame(frameSet.frames.y, frameSet.weights.y, boneIndex, totalFrameCount, pageWidth, pageHeight, blendedReal, blendedDual, blendedScale, hasAny, fastPS, fastR))
    {
        blendedPosScale = fastPS;
        blendedRot = fastR;
        return;
    }
    if (WXGBAccumulatePosRotFrame(frameSet.frames.z, frameSet.weights.z, boneIndex, totalFrameCount, pageWidth, pageHeight, blendedReal, blendedDual, blendedScale, hasAny, fastPS, fastR))
    {
        blendedPosScale = fastPS;
        blendedRot = fastR;
        return;
    }
    if (WXGBAccumulatePosRotFrame(frameSet.frames.w, frameSet.weights.w, boneIndex, totalFrameCount, pageWidth, pageHeight, blendedReal, blendedDual, blendedScale, hasAny, fastPS, fastR))
    {
        blendedPosScale = fastPS;
        blendedRot = fastR;
        return;
    }
#endif

    WXGBDualQuatToPosRot(
        blendedReal,
        blendedDual,
        blendedScale,
        blendedPosScale,
        blendedRot);
}

void WXGBBlendTwoPosRotDualQuat(
    float4 posScaleA,
    float4 rotA,
    float4 posScaleB,
    float4 rotB,
    float weightB,
    out float4 outPosScale,
    out float4 outRot)
{
    float4 blendedReal = 0.0;
    float4 blendedDual = 0.0;
    float blendedScale = 0.0;
    bool hasAny = false;
    WXGBAccumulateDualQuat(
        posScaleA,
        rotA,
        1.0 - weightB,
        blendedReal,
        blendedDual,
        blendedScale,
        hasAny);
    WXGBAccumulateDualQuat(
        posScaleB,
        rotB,
        weightB,
        blendedReal,
        blendedDual,
        blendedScale,
        hasAny);
    WXGBDualQuatToPosRot(
        blendedReal,
        blendedDual,
        blendedScale,
        outPosScale,
        outRot);
}
#endif
#elif defined(WXGB_SKINNING_DATA)
void WXGBLoadSkinningMatrixRows(
    int frameIndex,
    int boneIndex,
    int totalFrameCount,
    int pageWidth,
    int pageHeight,
    out float4 row0,
    out float4 row1,
    out float4 row2)
{
    int3 coord0 = WXGBGetDataTextureCoord(
        frameIndex,
        boneIndex,
        0,
        3,
        totalFrameCount,
        pageWidth,
        pageHeight);
    int3 coord1 = WXGBAdvanceDataTextureCoord(
        coord0,
        pageWidth,
        pageHeight);
    int3 coord2 = WXGBAdvanceDataTextureCoord(
        coord1,
        pageWidth,
        pageHeight);
    row0 = WXGB_LOAD_TEXTURE2D_ARRAY(
        _SkinningTexture,
        coord0.xy,
        coord0.z,
        _SkinningTextureLayout.xy);
    row1 = WXGB_LOAD_TEXTURE2D_ARRAY(
        _SkinningTexture,
        coord1.xy,
        coord1.z,
        _SkinningTextureLayout.xy);
    row2 = WXGB_LOAD_TEXTURE2D_ARRAY(
        _SkinningTexture,
        coord2.xy,
        coord2.z,
        _SkinningTextureLayout.xy);
}

#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE) || defined(WXGB_LAYER_MASK) || defined(WXGB_PRECOMPUTED_FRAMES)
void WXGBAccumulateMatrixFrame(
    int frameIndex,
    float weight,
    int boneIndex,
    int totalFrameCount,
    int pageWidth,
    int pageHeight,
    inout float4 row0,
    inout float4 row1,
    inout float4 row2)
{
    if (weight <= 0.0001)
        return;
    float4 r0, r1, r2;
    WXGBLoadSkinningMatrixRows(
        frameIndex,
        boneIndex,
        totalFrameCount,
        pageWidth,
        pageHeight,
        r0,
        r1,
        r2);
    row0 += r0 * weight;
    row1 += r1 * weight;
    row2 += r2 * weight;
}

// Note: linear matrix-row blending (including frame interpolation under
// WXGB_FRAME_INTERP); large inter-frame rotations may shrink slightly compared
// to PosScaleAndRot dual-quaternion blending.
void WXGBSampleBlendedMatrixRows(
    int boneIndex,
    WXGBFrameSet frameSet,
    int totalFrameCount,
    int pageWidth,
    int pageHeight,
    out float4 row0,
    out float4 row1,
    out float4 row2)
{
    row0 = 0.0;
    row1 = 0.0;
    row2 = 0.0;
#if defined(WXGB_FRAME_INTERP)
    [loop]
    for (int slotIndex = 0;
         slotIndex < WXGB_FRAME_SET_SLOT_COUNT;
         slotIndex++)
    {
        int frameIndex;
        float weight;
        WXGBGetFrameSetSlot(frameSet, slotIndex, frameIndex, weight);
        WXGBAccumulateMatrixFrame(
            frameIndex,
            weight,
            boneIndex,
            totalFrameCount,
            pageWidth,
            pageHeight,
            row0,
            row1,
            row2);
    }
#else
    WXGBAccumulateMatrixFrame(frameSet.frames.x, frameSet.weights.x, boneIndex, totalFrameCount, pageWidth, pageHeight, row0, row1, row2);
    WXGBAccumulateMatrixFrame(frameSet.frames.y, frameSet.weights.y, boneIndex, totalFrameCount, pageWidth, pageHeight, row0, row1, row2);
    WXGBAccumulateMatrixFrame(frameSet.frames.z, frameSet.weights.z, boneIndex, totalFrameCount, pageWidth, pageHeight, row0, row1, row2);
    WXGBAccumulateMatrixFrame(frameSet.frames.w, frameSet.weights.w, boneIndex, totalFrameCount, pageWidth, pageHeight, row0, row1, row2);
#endif
}
#endif
#endif

#if defined(WXGB_ANY_SKINNING_DATA)
void WXGBApplySkinningRows(
    float4 row0, float4 row1, float4 row2,
    inout float3 positionOS, inout float3 normalOS, inout float4 tangentOS)
{
    float4 sourcePosition = float4(positionOS, 1.0);
    positionOS = float3(
        dot(row0, sourcePosition),
        dot(row1, sourcePosition),
        dot(row2, sourcePosition));
    normalOS = normalize(float3(
        dot(row0.xyz, normalOS),
        dot(row1.xyz, normalOS),
        dot(row2.xyz, normalOS)));
    tangentOS.xyz = normalize(float3(
        dot(row0.xyz, tangentOS.xyz),
        dot(row1.xyz, tangentOS.xyz),
        dot(row2.xyz, tangentOS.xyz)));
}
#endif

void WXGBApplyVertexAnimation(
    uint vertexId,
    inout float3 positionOS,
    inout float3 normalOS,
    inout float4 tangentOS)
{
#if !defined(WXGB_PRECOMPUTED_FRAMES) || defined(WXGB_LAYER_MASK)
    float4 currentClipData = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _CurrentClipData);
    float4 nextClipData = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _NextClipData);
    float playbackStartTime = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _PlaybackStartTime);
    float nextPlaybackStartTime = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _NextPlaybackStartTime);
    float crossFadeStartTime = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _CrossFadeStartTime);
    float crossFadeDuration = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _CrossFadeDuration);
    float motionBlendWeight = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _MotionBlendWeight);
    float4 layerClipData2 = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _LayerClipData2);
    float4 layerClipData3 = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _LayerClipData3);
    float4 layerPlaybackStartTimes = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _LayerPlaybackStartTimes);
    float4 layerClipWeights = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _LayerClipWeights);
    float layeredMotionEnabled = UNITY_ACCESS_INSTANCED_PROP(
        WXGBAnimationInstanceData,
        _LayeredMotionEnabled);
#endif

#if defined(WXGB_ANY_SKINNING_DATA)
    int weightPageWidth =
        max(1, WXGBRoundNonNegative(_SkinWeightTextureLayout.x));
    int weightPageHeight =
        max(1, WXGBRoundNonNegative(_SkinWeightTextureLayout.y));
    int3 weightCoord = WXGBGetDataTextureCoord(
        0,
        (int)vertexId,
        0,
        2,
        1,
        weightPageWidth,
        weightPageHeight);
    int3 indexCoord = WXGBAdvanceDataTextureCoord(
        weightCoord,
        weightPageWidth,
        weightPageHeight);
    float4 boneWeights = WXGB_LOAD_TEXTURE2D_ARRAY(
        _SkinWeightTexture,
        weightCoord.xy,
        weightCoord.z,
        _SkinWeightTextureLayout.xy);
    int4 boneIndices = WXGBRoundNonNegative(
        WXGB_LOAD_TEXTURE2D_ARRAY(
            _SkinWeightTexture,
            indexCoord.xy,
            indexCoord.z,
            _SkinWeightTextureLayout.xy));
#if defined(WXGB_LAYER_MASK)
    int4 boneRoles = boneIndices >> 9;
    boneIndices = boneIndices & 511;
#endif
    int maximumBoneIndex =
        max(0, WXGBRoundNonNegative(_SkinningBoneCount) - 1);
    boneIndices = clamp(
        boneIndices,
        int4(0, 0, 0, 0),
        int4(
            maximumBoneIndex,
            maximumBoneIndex,
            maximumBoneIndex,
            maximumBoneIndex));

    int totalFrameCount =
        max(1, WXGBRoundNonNegative(_SkinningTextureLayout.z));
    int pageWidth =
        max(1, WXGBRoundNonNegative(_SkinningTextureLayout.x));
    int pageHeight =
        max(1, WXGBRoundNonNegative(_SkinningTextureLayout.y));

#if defined(WXGB_PRECOMPUTED_FRAMES) && !defined(WXGB_LAYER_MASK)
    WXGBFrameSet frameSet = WXGBUnpackPrecomputedFrameSet(totalFrameCount);
#else
    int currentFrame = 0;
#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE) || defined(WXGB_LAYER_MASK)
    int targetFrame = 0;
    int layerFrame2 = 0;
    int layerFrame3 = 0;
    float4 sampleWeights = float4(1.0, 0.0, 0.0, 0.0);
    if (layeredMotionEnabled > 0.5)
    {
        sampleWeights = layerClipWeights;
        if (sampleWeights.x > 0.0001)
        {
            currentFrame = WXGBResolveFrame(
                currentClipData,
                layerPlaybackStartTimes.x);
        }
        if (sampleWeights.y > 0.0001)
        {
            targetFrame = WXGBResolveFrame(
                nextClipData,
                layerPlaybackStartTimes.y);
        }
        if (sampleWeights.z > 0.0001)
        {
            layerFrame2 = WXGBResolveFrame(
                layerClipData2,
                layerPlaybackStartTimes.z);
        }
        if (sampleWeights.w > 0.0001)
        {
            layerFrame3 = WXGBResolveFrame(
                layerClipData3,
                layerPlaybackStartTimes.w);
        }
    }
    else
    {
        currentFrame = WXGBResolveFrame(
            currentClipData,
            playbackStartTime);
        if (motionBlendWeight >= 0.0 ||
            crossFadeDuration > 0.0)
        {
            float crossFadeWeight = motionBlendWeight >= 0.0
                ? saturate(motionBlendWeight)
                : saturate(
                    (_Time.y - crossFadeStartTime) /
                    max(crossFadeDuration, 0.0001));
            sampleWeights = float4(
                1.0 - crossFadeWeight,
                crossFadeWeight,
                0.0,
                0.0);
            if (sampleWeights.y > 0.0001)
            {
                targetFrame = WXGBResolveFrame(
                    nextClipData,
                    nextPlaybackStartTime);
            }
        }
    }
    int4 sampleFrames = int4(
        currentFrame,
        targetFrame,
        layerFrame2,
        layerFrame3);
    WXGBFrameSet frameSet = WXGBMakeClassicFrameSet(sampleFrames, sampleWeights);
#else
    currentFrame = WXGBResolveFrame(
        currentClipData,
        playbackStartTime);
#endif
#endif

#if defined(WXGB_LAYER_MASK)
    bool useLayerMask = layeredMotionEnabled >= 1.5;
    float maskOverlayWeight = saturate(layeredMotionEnabled - 2.0);
    float4 baseSlotWeights = 0.0;
    float4 overSlotWeights = 0.0;
    float effectiveOverlayWeight = 0.0;
    float3 maskCorrPos = 0.0;
    float4 maskCorrRot = float4(0.0, 0.0, 0.0, 1.0);
    float4 corrRow0 = float4(1.0, 0.0, 0.0, 0.0);
    float4 corrRow1 = float4(0.0, 1.0, 0.0, 0.0);
    float4 corrRow2 = float4(0.0, 0.0, 1.0, 0.0);
    if (useLayerMask)
    {
        float4 rawClipW = float4(
            currentClipData.w,
            nextClipData.w,
            layerClipData2.w,
            layerClipData3.w);
        int4 slotLayers = WXGBRoundNonNegative(rawClipW) >> 1;
        baseSlotWeights = sampleWeights * float4(
            slotLayers.x == 0 ? 1.0 : 0.0,
            slotLayers.y == 0 ? 1.0 : 0.0,
            slotLayers.z == 0 ? 1.0 : 0.0,
            slotLayers.w == 0 ? 1.0 : 0.0);
        overSlotWeights = sampleWeights * float4(
            slotLayers.x == 1 ? 1.0 : 0.0,
            slotLayers.y == 1 ? 1.0 : 0.0,
            slotLayers.z == 1 ? 1.0 : 0.0,
            slotLayers.w == 1 ? 1.0 : 0.0);
        float baseWeightSum =
            dot(baseSlotWeights, float4(1.0, 1.0, 1.0, 1.0));
        float overWeightSum =
            dot(overSlotWeights, float4(1.0, 1.0, 1.0, 1.0));
        if (baseWeightSum > 0.0001)
            baseSlotWeights /= baseWeightSum;
        if (overWeightSum > 0.0001)
            overSlotWeights /= overWeightSum;
        effectiveOverlayWeight = overWeightSum > 0.0001
            ? (baseWeightSum > 0.0001 ? maskOverlayWeight : 1.0)
            : 0.0;
        maskCorrPos = float3(
            playbackStartTime,
            nextPlaybackStartTime,
            crossFadeStartTime);
        maskCorrRot = float4(
            crossFadeDuration,
            motionBlendWeight,
            UNITY_ACCESS_INSTANCED_PROP(WXGBAnimationInstanceData, _padding0),
            UNITY_ACCESS_INSTANCED_PROP(WXGBAnimationInstanceData, _padding1));
        WXGBSkinningPosRotToRows(
            float4(maskCorrPos, dot(maskCorrRot, maskCorrRot)),
            maskCorrRot,
            corrRow0,
            corrRow1,
            corrRow2);
    }
#endif

    float4 blendedRow0 = 0.0;
    float4 blendedRow1 = 0.0;
    float4 blendedRow2 = 0.0;
#if defined(WXGB_SKINNING_POS_ROT) && !defined(WXGB_LAYER_MASK) && (defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE) || defined(WXGB_PRECOMPUTED_FRAMES))
    // Same first-slot early out as WXGBAccumulatePosRotFrame, but decide
    // once per vertex, before entering the multi-frame influence loop.
    [branch]
    if (frameSet.weights.x >= 0.9999)
    {
        [loop]
        for (int i = 0; i < 4; ++i)
        {
            float weight = boneWeights[i];
            if (weight <= 0.0)
                continue;
            float4 ps, rot, r0, r1, r2;
            WXGBLoadSkinningPosRot(frameSet.frames.x, boneIndices[i],
                totalFrameCount, pageWidth, pageHeight, ps, rot);
            WXGBSkinningPosRotToRows(ps, rot, r0, r1, r2);
            blendedRow0 += r0 * weight;
            blendedRow1 += r1 * weight;
            blendedRow2 += r2 * weight;
        }
        WXGBApplySkinningRows(blendedRow0, blendedRow1, blendedRow2,
            positionOS, normalOS, tangentOS);
        return;
    }
#endif
    [loop]
    for (int influenceIndex = 0;
         influenceIndex < 4;
         influenceIndex++)
    {
        float influenceWeight = boneWeights[influenceIndex];
        if (influenceWeight <= 0.0)
            continue;

        int boneIndex = boneIndices[influenceIndex];
        float4 row0 = 0.0;
        float4 row1 = 0.0;
        float4 row2 = 0.0;
#if defined(WXGB_SKINNING_POS_ROT)
#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE) || defined(WXGB_LAYER_MASK) || defined(WXGB_PRECOMPUTED_FRAMES)
        float4 blendedPosScale = 0.0;
        float4 blendedRot = float4(0.0, 0.0, 0.0, 1.0);
#if defined(WXGB_LAYER_MASK)
        if (useLayerMask)
        {
            int role = boneRoles[influenceIndex];
            bool isOverlayRole = (role == 1 || role == 3);
            bool needsCorrection = (role == 1 || role == 2);
            bool needBase =
                !isOverlayRole || (effectiveOverlayWeight < 0.9999);
            bool needOver =
                isOverlayRole && (effectiveOverlayWeight > 0.0001);

            float4 basePosScale = 0.0;
            float4 baseRot = float4(0.0, 0.0, 0.0, 1.0);
            if (needBase)
            {
                WXGBSampleBlendedPosRotDualQuat(
                    boneIndex,
                    WXGBMakeClassicFrameSet(sampleFrames, baseSlotWeights),
                    totalFrameCount,
                    pageWidth,
                    pageHeight,
                    basePosScale,
                    baseRot);
            }

            float4 overPosScale = 0.0;
            float4 overRot = float4(0.0, 0.0, 0.0, 1.0);
            if (needOver)
            {
                WXGBSampleBlendedPosRotDualQuat(
                    boneIndex,
                    WXGBMakeClassicFrameSet(sampleFrames, overSlotWeights),
                    totalFrameCount,
                    pageWidth,
                    pageHeight,
                    overPosScale,
                    overRot);
                if (needsCorrection)
                {
                    WXGBApplyPosRotCorrection(
                        maskCorrPos,
                        maskCorrRot,
                        overPosScale,
                        overRot);
                }
            }

            if (!isOverlayRole)
            {
                blendedPosScale = basePosScale;
                blendedRot = baseRot;
                if (needsCorrection && effectiveOverlayWeight > 0.0001)
                {
                    float4 corrPosScale = basePosScale;
                    float4 corrRot = baseRot;
                    WXGBApplyPosRotCorrection(
                        maskCorrPos,
                        maskCorrRot,
                        corrPosScale,
                        corrRot);
                    if (effectiveOverlayWeight >= 0.9999)
                    {
                        blendedPosScale = corrPosScale;
                        blendedRot = corrRot;
                    }
                    else
                    {
                        WXGBBlendTwoPosRotDualQuat(
                            basePosScale,
                            baseRot,
                            corrPosScale,
                            corrRot,
                            effectiveOverlayWeight,
                            blendedPosScale,
                            blendedRot);
                    }
                }
            }
            else if (effectiveOverlayWeight <= 0.0001)
            {
                blendedPosScale = basePosScale;
                blendedRot = baseRot;
            }
            else if (effectiveOverlayWeight >= 0.9999)
            {
                blendedPosScale = overPosScale;
                blendedRot = overRot;
            }
            else
            {
                WXGBBlendTwoPosRotDualQuat(
                    basePosScale,
                    baseRot,
                    overPosScale,
                    overRot,
                    effectiveOverlayWeight,
                    blendedPosScale,
                    blendedRot);
            }
        }
        else
#endif
        {
            WXGBSampleBlendedPosRotDualQuat(
                boneIndex,
                frameSet,
                totalFrameCount,
                pageWidth,
                pageHeight,
                blendedPosScale,
                blendedRot);
        }
        WXGBSkinningPosRotToRows(
            blendedPosScale,
            blendedRot,
            row0,
            row1,
            row2);
#else
        float4 posScale, rot;
        WXGBLoadSkinningPosRot(
            currentFrame,
            boneIndex,
            totalFrameCount,
            pageWidth,
            pageHeight,
            posScale,
            rot);
        WXGBSkinningPosRotToRows(
            posScale,
            rot,
            row0,
            row1,
            row2);
#endif
#else
#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE) || defined(WXGB_LAYER_MASK) || defined(WXGB_PRECOMPUTED_FRAMES)
#if defined(WXGB_LAYER_MASK)
        if (useLayerMask)
        {
            int role = boneRoles[influenceIndex];
            bool isOverlayRole = (role == 1 || role == 3);
            bool needsCorrection = (role == 1 || role == 2);
            bool needBase =
                !isOverlayRole || (effectiveOverlayWeight < 0.9999);
            bool needOver =
                isOverlayRole && (effectiveOverlayWeight > 0.0001);

            float4 baseRow0 = 0.0;
            float4 baseRow1 = 0.0;
            float4 baseRow2 = 0.0;
            if (needBase)
            {
                WXGBSampleBlendedMatrixRows(
                    boneIndex,
                    WXGBMakeClassicFrameSet(sampleFrames, baseSlotWeights),
                    totalFrameCount,
                    pageWidth,
                    pageHeight,
                    baseRow0,
                    baseRow1,
                    baseRow2);
            }

            float4 overRow0 = 0.0;
            float4 overRow1 = 0.0;
            float4 overRow2 = 0.0;
            if (needOver)
            {
                WXGBSampleBlendedMatrixRows(
                    boneIndex,
                    WXGBMakeClassicFrameSet(sampleFrames, overSlotWeights),
                    totalFrameCount,
                    pageWidth,
                    pageHeight,
                    overRow0,
                    overRow1,
                    overRow2);
                if (needsCorrection)
                {
                    WXGBApplyMatrixCorrection(
                        corrRow0,
                        corrRow1,
                        corrRow2,
                        overRow0,
                        overRow1,
                        overRow2);
                }
            }

            if (!isOverlayRole)
            {
                row0 = baseRow0;
                row1 = baseRow1;
                row2 = baseRow2;
                if (needsCorrection && effectiveOverlayWeight > 0.0001)
                {
                    float4 corrBaseRow0 = baseRow0;
                    float4 corrBaseRow1 = baseRow1;
                    float4 corrBaseRow2 = baseRow2;
                    WXGBApplyMatrixCorrection(
                        corrRow0,
                        corrRow1,
                        corrRow2,
                        corrBaseRow0,
                        corrBaseRow1,
                        corrBaseRow2);
                    if (effectiveOverlayWeight >= 0.9999)
                    {
                        row0 = corrBaseRow0;
                        row1 = corrBaseRow1;
                        row2 = corrBaseRow2;
                    }
                    else
                    {
                        row0 = lerp(
                            baseRow0,
                            corrBaseRow0,
                            effectiveOverlayWeight);
                        row1 = lerp(
                            baseRow1,
                            corrBaseRow1,
                            effectiveOverlayWeight);
                        row2 = lerp(
                            baseRow2,
                            corrBaseRow2,
                            effectiveOverlayWeight);
                    }
                }
            }
            else if (effectiveOverlayWeight <= 0.0001)
            {
                row0 = baseRow0;
                row1 = baseRow1;
                row2 = baseRow2;
            }
            else if (effectiveOverlayWeight >= 0.9999)
            {
                row0 = overRow0;
                row1 = overRow1;
                row2 = overRow2;
            }
            else
            {
                row0 = lerp(baseRow0, overRow0, effectiveOverlayWeight);
                row1 = lerp(baseRow1, overRow1, effectiveOverlayWeight);
                row2 = lerp(baseRow2, overRow2, effectiveOverlayWeight);
            }
        }
        else
#endif
        {
            WXGBSampleBlendedMatrixRows(
                boneIndex,
                frameSet,
                totalFrameCount,
                pageWidth,
                pageHeight,
                row0,
                row1,
                row2);
        }
#else
        WXGBLoadSkinningMatrixRows(
            currentFrame,
            boneIndex,
            totalFrameCount,
            pageWidth,
            pageHeight,
            row0,
            row1,
            row2);
#endif
#endif

        blendedRow0 += row0 * influenceWeight;
        blendedRow1 += row1 * influenceWeight;
        blendedRow2 += row2 * influenceWeight;
    }

    WXGBApplySkinningRows(blendedRow0, blendedRow1, blendedRow2,
        positionOS, normalOS, tangentOS);
#else
#if defined(WXGB_PRECOMPUTED_FRAMES)
    int totalFrameCount =
        max(1, WXGBRoundNonNegative(_PositionTextureLayout.z));
    WXGBFrameSet vatFrameSet = WXGBUnpackPrecomputedFrameSet(totalFrameCount);
    WXGBSampleBlendedVertexData(
        vertexId,
        positionOS,
        vatFrameSet,
        positionOS,
        normalOS,
        tangentOS);
    return;
#else
#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE)
    if (layeredMotionEnabled > 0.5)
    {
        int4 layerFrames = int4(
            layerClipWeights.x > 0.0001 ? WXGBResolveFrame(currentClipData, layerPlaybackStartTimes.x) : 0,
            layerClipWeights.y > 0.0001 ? WXGBResolveFrame(nextClipData, layerPlaybackStartTimes.y) : 0,
            layerClipWeights.z > 0.0001 ? WXGBResolveFrame(layerClipData2, layerPlaybackStartTimes.z) : 0,
            layerClipWeights.w > 0.0001 ? WXGBResolveFrame(layerClipData3, layerPlaybackStartTimes.w) : 0);
        WXGBSampleBlendedVertexData(
            vertexId,
            positionOS,
            WXGBMakeClassicFrameSet(layerFrames, layerClipWeights),
            positionOS,
            normalOS,
            tangentOS);
        return;
    }
#endif

    int currentFrame = WXGBResolveFrame(
        currentClipData,
        playbackStartTime);
    float3 bakedPosition;
    float3 bakedNormal;
    float4 bakedTangent;
    WXGBLoadVertexData(
        vertexId,
        currentFrame,
        positionOS,
        bakedPosition,
        bakedNormal,
        bakedTangent);

#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE)
    if (motionBlendWeight >= 0.0 ||
        crossFadeDuration > 0.0)
    {
        int nextFrame = WXGBResolveFrame(
            nextClipData,
            nextPlaybackStartTime);
        float3 nextPosition;
        float3 nextNormal;
        float4 nextTangent;
        WXGBLoadVertexData(
            vertexId,
            nextFrame,
            positionOS,
            nextPosition,
            nextNormal,
            nextTangent);
        float crossFadeWeight = motionBlendWeight >= 0.0
            ? saturate(motionBlendWeight)
            : saturate(
                (_Time.y - crossFadeStartTime) /
                max(crossFadeDuration, 0.0001));
        bakedPosition = lerp(
            bakedPosition,
            nextPosition,
            crossFadeWeight);
        bakedNormal = lerp(
            bakedNormal,
            nextNormal,
            crossFadeWeight);
        bakedTangent = lerp(
            bakedTangent,
            nextTangent,
            crossFadeWeight);
    }
#endif

    positionOS = bakedPosition;
    normalOS = normalize(bakedNormal);
    tangentOS = float4(
        normalize(bakedTangent.xyz),
        bakedTangent.w < 0.0 ? -1.0 : 1.0);
#endif  // WXGB_PRECOMPUTED_FRAMES
#endif  // WXGB_ANY_SKINNING_DATA
}

#endif
