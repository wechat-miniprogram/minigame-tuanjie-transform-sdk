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
    int3 coord0 = WXGBGetDataTextureCoord(
        frameIndex,
        boneIndex,
        0,
        2,
        totalFrameCount,
        pageWidth,
        pageHeight);
    int3 coord1 = WXGBAdvanceDataTextureCoord(
        coord0,
        pageWidth,
        pageHeight);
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

#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE) || defined(WXGB_LAYER_MASK)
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

void WXGBSampleBlendedPosRotDualQuat(
    int boneIndex,
    int4 frames,
    float4 weights,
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

    if (weights.x > 0.0001)
    {
        float4 ps, r;
        WXGBLoadSkinningPosRot(
            frames.x,
            boneIndex,
            totalFrameCount,
            pageWidth,
            pageHeight,
            ps,
            r);
        if (weights.x >= 0.9999)
        {
            blendedPosScale = ps;
            blendedRot = r;
            return;
        }
        WXGBAccumulateDualQuat(
            ps,
            r,
            weights.x,
            blendedReal,
            blendedDual,
            blendedScale,
            hasAny);
    }
    if (weights.y > 0.0001)
    {
        float4 ps, r;
        WXGBLoadSkinningPosRot(
            frames.y,
            boneIndex,
            totalFrameCount,
            pageWidth,
            pageHeight,
            ps,
            r);
        if (!hasAny && weights.y >= 0.9999)
        {
            blendedPosScale = ps;
            blendedRot = r;
            return;
        }
        WXGBAccumulateDualQuat(
            ps,
            r,
            weights.y,
            blendedReal,
            blendedDual,
            blendedScale,
            hasAny);
    }
    if (weights.z > 0.0001)
    {
        float4 ps, r;
        WXGBLoadSkinningPosRot(
            frames.z,
            boneIndex,
            totalFrameCount,
            pageWidth,
            pageHeight,
            ps,
            r);
        if (!hasAny && weights.z >= 0.9999)
        {
            blendedPosScale = ps;
            blendedRot = r;
            return;
        }
        WXGBAccumulateDualQuat(
            ps,
            r,
            weights.z,
            blendedReal,
            blendedDual,
            blendedScale,
            hasAny);
    }
    if (weights.w > 0.0001)
    {
        float4 ps, r;
        WXGBLoadSkinningPosRot(
            frames.w,
            boneIndex,
            totalFrameCount,
            pageWidth,
            pageHeight,
            ps,
            r);
        if (!hasAny && weights.w >= 0.9999)
        {
            blendedPosScale = ps;
            blendedRot = r;
            return;
        }
        WXGBAccumulateDualQuat(
            ps,
            r,
            weights.w,
            blendedReal,
            blendedDual,
            blendedScale,
            hasAny);
    }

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

#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE) || defined(WXGB_LAYER_MASK)
void WXGBSampleBlendedMatrixRows(
    int boneIndex,
    int4 frames,
    float4 weights,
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
    if (weights.x > 0.0001)
    {
        float4 r0, r1, r2;
        WXGBLoadSkinningMatrixRows(
            frames.x,
            boneIndex,
            totalFrameCount,
            pageWidth,
            pageHeight,
            r0,
            r1,
            r2);
        row0 = r0 * weights.x;
        row1 = r1 * weights.x;
        row2 = r2 * weights.x;
    }
    if (weights.y > 0.0001)
    {
        float4 r0, r1, r2;
        WXGBLoadSkinningMatrixRows(
            frames.y,
            boneIndex,
            totalFrameCount,
            pageWidth,
            pageHeight,
            r0,
            r1,
            r2);
        row0 += r0 * weights.y;
        row1 += r1 * weights.y;
        row2 += r2 * weights.y;
    }
    if (weights.z > 0.0001)
    {
        float4 r0, r1, r2;
        WXGBLoadSkinningMatrixRows(
            frames.z,
            boneIndex,
            totalFrameCount,
            pageWidth,
            pageHeight,
            r0,
            r1,
            r2);
        row0 += r0 * weights.z;
        row1 += r1 * weights.z;
        row2 += r2 * weights.z;
    }
    if (weights.w > 0.0001)
    {
        float4 r0, r1, r2;
        WXGBLoadSkinningMatrixRows(
            frames.w,
            boneIndex,
            totalFrameCount,
            pageWidth,
            pageHeight,
            r0,
            r1,
            r2);
        row0 += r0 * weights.w;
        row1 += r1 * weights.w;
        row2 += r2 * weights.w;
    }
}
#endif
#endif

void WXGBApplyVertexAnimation(
    uint vertexId,
    inout float3 positionOS,
    inout float3 normalOS,
    inout float4 tangentOS)
{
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
#else
    currentFrame = WXGBResolveFrame(
        currentClipData,
        playbackStartTime);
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

    int totalFrameCount =
        max(1, WXGBRoundNonNegative(_SkinningTextureLayout.z));
    int pageWidth =
        max(1, WXGBRoundNonNegative(_SkinningTextureLayout.x));
    int pageHeight =
        max(1, WXGBRoundNonNegative(_SkinningTextureLayout.y));
    float4 blendedRow0 = 0.0;
    float4 blendedRow1 = 0.0;
    float4 blendedRow2 = 0.0;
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
#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE) || defined(WXGB_LAYER_MASK)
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
                    sampleFrames,
                    baseSlotWeights,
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
                    sampleFrames,
                    overSlotWeights,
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
                sampleFrames,
                sampleWeights,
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
#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE) || defined(WXGB_LAYER_MASK)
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
                    sampleFrames,
                    baseSlotWeights,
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
                    sampleFrames,
                    overSlotWeights,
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
                sampleFrames,
                sampleWeights,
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

    float4 sourcePosition = float4(positionOS, 1.0);
    positionOS = float3(
        dot(blendedRow0, sourcePosition),
        dot(blendedRow1, sourcePosition),
        dot(blendedRow2, sourcePosition));
    normalOS = normalize(float3(
        dot(blendedRow0.xyz, normalOS),
        dot(blendedRow1.xyz, normalOS),
        dot(blendedRow2.xyz, normalOS)));
    tangentOS.xyz = normalize(float3(
        dot(blendedRow0.xyz, tangentOS.xyz),
        dot(blendedRow1.xyz, tangentOS.xyz),
        dot(blendedRow2.xyz, tangentOS.xyz)));
#else
#if defined(WXGB_CROSS_FADE) || defined(WXGB_FORCE_CROSS_FADE)
    if (layeredMotionEnabled > 0.5)
    {
        float3 layeredPosition = 0.0;
        float3 layeredNormal = 0.0;
        float4 layeredTangent = 0.0;

        if (layerClipWeights.x > 0.0001)
        {
            float3 samplePosition;
            float3 sampleNormal;
            float4 sampleTangent;
            WXGBLoadVertexData(
                vertexId,
                WXGBResolveFrame(
                    currentClipData,
                    layerPlaybackStartTimes.x),
                positionOS,
                samplePosition,
                sampleNormal,
                sampleTangent);
            layeredPosition +=
                samplePosition * layerClipWeights.x;
            layeredNormal += sampleNormal * layerClipWeights.x;
            layeredTangent +=
                sampleTangent * layerClipWeights.x;
        }
        if (layerClipWeights.y > 0.0001)
        {
            float3 samplePosition;
            float3 sampleNormal;
            float4 sampleTangent;
            WXGBLoadVertexData(
                vertexId,
                WXGBResolveFrame(
                    nextClipData,
                    layerPlaybackStartTimes.y),
                positionOS,
                samplePosition,
                sampleNormal,
                sampleTangent);
            layeredPosition +=
                samplePosition * layerClipWeights.y;
            layeredNormal += sampleNormal * layerClipWeights.y;
            layeredTangent +=
                sampleTangent * layerClipWeights.y;
        }
        if (layerClipWeights.z > 0.0001)
        {
            float3 samplePosition;
            float3 sampleNormal;
            float4 sampleTangent;
            WXGBLoadVertexData(
                vertexId,
                WXGBResolveFrame(
                    layerClipData2,
                    layerPlaybackStartTimes.z),
                positionOS,
                samplePosition,
                sampleNormal,
                sampleTangent);
            layeredPosition +=
                samplePosition * layerClipWeights.z;
            layeredNormal += sampleNormal * layerClipWeights.z;
            layeredTangent +=
                sampleTangent * layerClipWeights.z;
        }
        if (layerClipWeights.w > 0.0001)
        {
            float3 samplePosition;
            float3 sampleNormal;
            float4 sampleTangent;
            WXGBLoadVertexData(
                vertexId,
                WXGBResolveFrame(
                    layerClipData3,
                    layerPlaybackStartTimes.w),
                positionOS,
                samplePosition,
                sampleNormal,
                sampleTangent);
            layeredPosition +=
                samplePosition * layerClipWeights.w;
            layeredNormal += sampleNormal * layerClipWeights.w;
            layeredTangent +=
                sampleTangent * layerClipWeights.w;
        }

        positionOS = layeredPosition;
        normalOS = normalize(layeredNormal);
        tangentOS = float4(
            normalize(layeredTangent.xyz),
            layeredTangent.w < 0.0 ? -1.0 : 1.0);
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
#endif
}

#endif
