#ifndef WXPB_BAKED_URP_SURFACE_VERTEX_INCLUDED
#define WXPB_BAKED_URP_SURFACE_VERTEX_INCLUDED

#include "WXPBShaderProperties.generated.hlsl"

// The caller owns the native surface Input/UnityPerMaterial layout.
#if !defined(WXPB_BAKED_BUILTIN_COMMON_INCLUDED)
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#endif
#include "BakedParticleData.hlsl"
#include "BakedBillboardAlignment.hlsl"

#if !defined(WXPB_USE_PLAYBACK_CBUFFER) || !WXPB_USE_PLAYBACK_CBUFFER
WXPB_DECLARE_META;
WXPB_DECLARE_BATCH_PARAMS;
WXPB_DECLARE_TIME_PARAM;
WXPB_DECLARE_OBJECT_TO_WORLD;
WXPB_DECLARE_WORLD_REFERENCE_OBJECT_TO_WORLD;
#if !defined(WXPB_MESH_SLOT_RANGE)
WXPB_DECLARE_CAMERA_RIGHT;
WXPB_DECLARE_CAMERA_UP;
WXPB_DECLARE_CAMERA_POS;
WXPB_DECLARE_CAMERA_FORWARD;
WXPB_DECLARE_CAMERA_PROJECTION;
#endif
WXPB_DECLARE_PARTICLE_ORDER_PARAMS;
#endif
WXPB_DECLARE_SCREEN_SIZE;
WXPB_DECLARE_SCALE_BIAS;
#ifndef WXPB_MAIN_ATLAS_PLACEMENT_DECLARED
WXPB_DECLARE_ATLAS_PIXELS;
WXPB_DECLARE_ATLAS_SIZE;
#endif
WXPB_DECLARE_VERTEX_COLOR_ENABLED;
WXPB_DECLARE_VERTEX_NORMAL_DISABLED;
#ifndef WXPB_MATERIAL_ACTIVE_COLOR_SPACE
WXPB_DECLARE_APPLY_ACTIVE_COLOR_SPACE;
#endif
WXPB_DECLARE_NORMAL_DIRECTION;
WXPB_DECLARE_NORMAL_DIRECTION_VALID;
#if !defined(WXPB_TRAIL_INPUT)
#include "BakedParticleExecutionOrder.hlsl"
#if !defined(WXPB_MESH_SLOT_RANGE)
int WXPBResolveUrpSurfaceSlot(int localSlot, int frame)
{
    return WXPBResolveOrderSlot(localSlot, frame, WXPB_PROP_BATCH_PARAMS, WXPB_PROP_PARTICLE_ORDER_PARAMS);
}
#endif
#endif

struct WXPBSurfaceAttributes
{
    float3 topology : POSITION;
    #if defined(WXPB_MESH_COMMON_INPUT)
        WXPB_MESH_COMMON_ATTRIBUTES
    #elif defined(WXPB_URP_MESH_INPUT)
        float3 normal : NORMAL;
        float4 tangent : TANGENT;
        float2 uv : TEXCOORD0;
    #endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

#if !defined(WXPB_TRAIL_INPUT)
float4 WXPBLoadUrpSurfaceField(WXPBPayloadAddress address, int field)
{
    // Body admission requires exact V12 RGBAFloat with fallback disabled.
    return WXPBLoadPayloadField(WXPB_PROP_PAYLOAD, address, field);
}

// No sampler or second address calculation: consume the successful geometry address.
WXPBPayloadCustomData WXPBLoadUrpSurfaceCustomData(WXPBPayloadAddress address)
{
    return WXPBLoadPayloadCustomData(WXPB_PROP_PAYLOAD, address);
}

#if !defined(WXPB_MESH_SLOT_RANGE)
bool WXPBReconstructUrpSurfaceVertex(float3 topology, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 sourceUV, out half4 color,
    out WXPBPayloadAddress address)
{
    address = (WXPBPayloadAddress)0;
    address.frame = -1; address.slot = -1;
    positionOS = 0.0;
    normalOS = float3(0, 0, -1);
    tangentOS = float4(1, 0, 0, -1);
    sourceUV = 0.0;
    color = 0.0;
    int localSlot = (int)round(topology.z);
    int frame = WXPBResolveBakedSnapshotFrameIndex(WXPB_PROP_TIME_PARAM.w, WXPB_PROP_META.y);
    if (frame < 0 || localSlot < 0 || localSlot >= (int)round(WXPB_PROP_BATCH_PARAMS.y) ||
        any(WXPB_PROP_ATLAS_PIXELS.zw <= 0.0) || any(WXPB_PROP_ATLAS_SIZE.xy <= 0.0)) return false;
    int slot = WXPBResolveUrpSurfaceSlot(localSlot, frame);
    if (slot < 0) return false;
    if (!WXPBResolvePayloadAddress(frame, slot, address)) return false;
    float4 positionFlags = WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_POSITION_FLAGS);
    UNITY_BRANCH if (!WXPBIsVisibleParticlePayload(positionFlags)) return false;
    float4 frameOrAxis = 0;
    UNITY_BRANCH if (WXPBUsesQuadFrameOrAxis(positionFlags))
        frameOrAxis = WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_FRAME_OR_AXIS);

    WXPBDecodedParticlePayload data = WXPBDecodeParticlePayload(
        positionFlags,
        WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_SIZE_MODE_PARAMETERS),
        WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_ROTATION),
        WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_UV_RECT),
        WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_COLOR),
        WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_MOTION_ROLL),
        WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_PIVOT),
        frameOrAxis);
    float4x4 objectToWorld = WXPB_PROP_RUNTIME_OBJECT_TO_WORLD;
    float3 center = mul(objectToWorld, float4(data.position, 1)).xyz;
    if (WXPB_PROP_SCREEN_SIZE.x < 0 || WXPB_PROP_SCREEN_SIZE.y < WXPB_PROP_SCREEN_SIZE.x || WXPB_PROP_SCREEN_SIZE.z < 1 || WXPB_PROP_SCREEN_SIZE.w != 1 ||
        any(WXPB_PROP_CAMERA_PROJECTION.xy <= 0)) return false;
    // Camera basis is written from Transform rotation or the equivalent
    // PlaybackCameraInput axes, so normalizing every vertex is redundant.
    float3 cameraRight = WXPB_PROP_CAMERA_RIGHT.xyz;
    float3 cameraUp = WXPB_PROP_CAMERA_UP.xyz;
    float sinAngle, cosAngle;
    WXPBDecodeParticlePayloadRoll(data.rotation, sinAngle, cosAngle);
    float3 right, up;
    if (data.renderMode == WXPB_RENDER_MODE_STRETCH)
    {
        right = data.allowCameraRoll > 0.0 ? cameraRight * cosAngle - cameraUp * sinAngle : cameraRight;
        up = data.allowCameraRoll > 0.0 ? cameraRight * sinAngle + cameraUp * cosAngle : cameraUp;
    }
    else if (data.renderMode == WXPB_RENDER_MODE_HORIZONTAL_BILLBOARD)
    {
        WXPBResolveHorizontalBasis(data.renderAlignment, objectToWorld, sinAngle, cosAngle, right, up);
    }
    else if (data.renderMode == WXPB_RENDER_MODE_VERTICAL_BILLBOARD)
    {
        WXPBResolveVerticalBasis(cameraRight, sinAngle, cosAngle, right, up);
    }
    else
        WXPBResolveBillboardAlignmentBasis(data.renderAlignment, data.rotation, data.sourceTotalVelocity, data.sourceEulerDegrees, data.sourceToNodeRotation,
            center, cameraRight, cameraUp, WXPB_PROP_CAMERA_POS.xyz, objectToWorld,
            data.allowCameraRoll > 0.0, sinAngle, cosAngle, right, up);
    // Native calibration uses the X-basis scale for both size components.
    // Taking the longest scaled world edge incorrectly shrinks Local Y when
    // its hierarchy scale exceeds X (the original aspect must be preserved).
    data.size = WXPBConstrainBillboardScreenSize(data.size, center, length(right),
        WXPB_PROP_SCREEN_SIZE, WXPB_PROP_CAMERA_POS.xyz, WXPB_PROP_CAMERA_FORWARD.xyz, WXPB_PROP_CAMERA_PROJECTION);
    float3 velocity = mul((float3x3)objectToWorld, data.velocity);
    float3 sizeAxis = mul((float3x3)objectToWorld, data.nativeStretchAxis);
    WXPBBillboardOffsets offsets = WXPBResolveBillboardOffsets(data.renderMode, data.renderAlignment, topology.xy,
        data.size, right, up, data.pivot, velocity, data.lengthScale, data.pathValue, center,
        WXPB_PROP_CAMERA_POS.xyz, cameraRight, cameraUp, sizeAxis, data.hasNativeStretchAxis, true);
    // Corner and origin retain their original direct evaluation. The axes are
    // mathematically equivalent analytic derivatives of the affine offset.
    float3 offset = offsets.corner;
    float3 origin = offsets.origin;
    float3 u = offsets.axisU;
    float3 v = offsets.axisV;
    // Native View normals use the upper corner directions relative to the
    // particle center, including pivot. Opposite corners negate those vectors;
    // the plane is their unnormalized cross product (not the geometry normal).
    float3 upperLeft = origin + (v - u) * 0.5;
    float3 upperRight = origin + (v + u) * 0.5;
    upperLeft = dot(upperLeft,upperLeft) > 1e-20 ? normalize(upperLeft) : 0;
    upperRight = dot(upperRight,upperRight) > 1e-20 ? normalize(upperRight) : 0;
    // Zero-area particles carry no visible surface. Keep varyings finite.
    u = dot(u,u) > 1e-20 ? normalize(u) : normalize(right);
    v = dot(v,v) > 1e-20 ? normalize(v) : normalize(up);
    float3 n = -cross(u,v);
    n = dot(n,n) > 1e-20 ? normalize(n) : -normalize(cross(cameraRight,cameraUp));
    if (data.renderMode == WXPB_RENDER_MODE_BILLBOARD &&
        (data.renderAlignment == WXPB_RENDER_ALIGNMENT_VIEW || data.renderAlignment == WXPB_RENDER_ALIGNMENT_FACING) &&
        WXPB_PROP_NORMAL_DIRECTION_VALID > .5)
    {
        float3 radial = topology.y > 0
            ? (topology.x < 0 ? upperLeft : upperRight)
            : (topology.x > 0 ? -upperLeft : -upperRight);
        const float inverseSqrtTwo = .7071067811865475;
        const float halfPi = 1.5707963267948966;
        float radialWeight = inverseSqrtTwo * cos(WXPB_PROP_NORMAL_DIRECTION * halfPi);
        n = radial * radialWeight + cross(upperLeft, upperRight) * (1 - radialWeight);
    }
    else if (data.renderMode == WXPB_RENDER_MODE_STRETCH && dot(velocity, velocity) > 1e-6 && WXPB_PROP_NORMAL_DIRECTION_VALID > .5)
    {
        // Native Stretch radial endpoints are side/tail, not View's diagonals.
        float3 radial = topology.y > 0 ? (topology.x < 0 ? v : u) : (topology.x > 0 ? -v : -u);
        const float halfPi = 1.5707963267948966;
        float radialWeight = cos(WXPB_PROP_NORMAL_DIRECTION * halfPi);
        n = radial * radialWeight + cross(v, u) * (1 - radialWeight);
    }
    positionOS = TransformWorldToObject(center + offset);
    normalOS = TransformWorldToObjectNormal(n);
    tangentOS = float4(TransformWorldToObjectDir(u), -GetOddNegativeScale());
    float2 cornerUV = topology.xy + 0.5;
    float2 atlasUV = data.uvRect.xy + cornerUV * data.uvRect.zw;
    sourceUV = (atlasUV * WXPB_PROP_ATLAS_SIZE.xy - WXPB_PROP_ATLAS_PIXELS.xy) / WXPB_PROP_ATLAS_PIXELS.zw;
    // SourceMainTexture adapters captured source ST in Row3. Particle-UV adapters
    // omitted ST and consume this through BakedCustomSurfaceVertex instead.
    // This inverse only removes Atlas packing; it never applies/inverts material ST.
    color = WXPB_PROP_VERTEX_COLOR_ENABLED > 0.5 ? half4(data.color) : half4(1,1,1,1);
    if (WXPB_PROP_VERTEX_NORMAL_DISABLED > .5) normalOS = 0;
    #if !defined(UNITY_COLORSPACE_GAMMA)
        if (WXPB_PROP_APPLY_ACTIVE_COLOR_SPACE > .5) color.rgb = SRGBToLinear(color.rgb);
    #endif
    return true;
}


// Keep existing consumers source-compatible; custom adapters request the address overload.
bool WXPBReconstructUrpSurfaceVertex(float3 topology, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 sourceUV, out half4 color)
{
    WXPBPayloadAddress address;
    return WXPBReconstructUrpSurfaceVertex(topology, positionOS, normalOS, tangentOS, sourceUV, color, address);
}
#endif

#if defined(WXPB_URP_MESH_INPUT)
// Existing MeshRendererInternal owns this input role and chunk-local instance IDs.
// Billboard slots still come from topology.z; source Mesh vertices never do.
WXPB_DECLARE_VTF_PARAMS;
#if !defined(WXPB_MESH_SLOT_RANGE)
WXPB_DECLARE_MESH_INDEX;
#endif

#if defined(WXPB_MESH_COMMON_INPUT)
struct WXPBCommonMeshInput
{
    float3 Position, Normal, BoundsSize;
    float4 Tangent;
    float2 Uv0;
};
bool WXPBReadCommonMesh(WXPBSurfaceAttributes input, int candidate, out WXPBCommonMeshInput meshInput)
{
    meshInput = (WXPBCommonMeshInput)0;
    WXPB_SELECT_COMMON_MESH(candidate, input.topology)
    return true;
}
#endif

bool WXPBReconstructUrpMeshVertex(WXPBSurfaceAttributes input, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 sourceUV, out half4 color,
    out WXPBPayloadAddress address)
{
    address = (WXPBPayloadAddress)0;
    address.frame = -1; address.slot = -1;
    positionOS = 0; normalOS = float3(0,0,1); tangentOS = float4(1,0,0,1);
    sourceUV = 0; color = 0;
    int localSlot = 0;
    #if UNITY_ANY_INSTANCING_ENABLED
        localSlot = (int)unity_InstanceID;
    #endif
    int frame = WXPBResolveBakedSnapshotFrameIndex(WXPB_PROP_TIME_PARAM.w, WXPB_PROP_META.y);
    if (frame < 0 || any(WXPB_PROP_ATLAS_PIXELS.zw <= 0) || any(WXPB_PROP_ATLAS_SIZE.xy <= 0)) return false;
    int slot = WXPBResolveMeshExecutionSlot(localSlot, frame,
        WXPB_PROP_BATCH_PARAMS, WXPB_PROP_PARTICLE_ORDER_PARAMS);
    if (slot < 0 || !WXPBResolvePayloadAddress(frame, slot, address)) return false;
    float4 positionFlags = WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_POSITION_FLAGS);
    UNITY_BRANCH if (!WXPBIsVisibleParticlePayload(positionFlags)) return false;
    float4 observation = WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_RENDERER_STATE);
    int guard = (int)round(observation.z);
    int candidate = (int)round(observation.x);
    if ((guard & WXPB_BAKED_VALID_SAMPLE) == 0 || observation.y < 1) return false;
    #if defined(WXPB_MESH_SLOT_RANGE)
        if (observation.x != candidate || observation.y != round(observation.y) ||
            observation.y > 16777215 || observation.z != guard ||
            (guard != WXPB_BAKED_VALID_SAMPLE && guard != WXPB_BAKED_CONTINUOUS_SAMPLE))
            return false;
    #endif
    #if defined(WXPB_MESH_COMMON_INPUT)
        if (candidate < 0 || candidate >= WXPB_MESH_COMMON_CANDIDATES) return false;
    #elif defined(WXPB_MESH_SLOT_RANGE)
        if (candidate != 0) return false;
    #else
        if (candidate != (int)round(WXPB_PROP_MESH_INDEX)) return false;
    #endif
    if (guard == WXPB_BAKED_CONTINUOUS_SAMPLE)
    {
        if (frame == 0) return false;
        WXPBPayloadAddress previousAddress;
        if (!WXPBResolvePayloadAddress(frame - 1, slot, previousAddress)) return false;
        float4 previous = WXPBLoadUrpSurfaceField(previousAddress, WXPB_BAKED_ROW_RENDERER_STATE);
        if (previous.y != observation.y) return false;
        #if defined(WXPB_MESH_SLOT_RANGE)
        if (previous.z != WXPB_BAKED_VALID_SAMPLE && previous.z != WXPB_BAKED_CONTINUOUS_SAMPLE) return false;
        #else
        if (((int)round(previous.z) & WXPB_BAKED_VALID_SAMPLE) == 0) return false;
        #endif
    }
    WXPBDecodedParticlePayload data = WXPBDecodeParticlePayloadCore(
        positionFlags,
        WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_SIZE_MODE_PARAMETERS),
        WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_ROTATION),
        WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_UV_RECT),
        WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_COLOR),
        WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_MOTION_ROLL));
    if (data.renderMode != WXPB_RENDER_MODE_MESH) return false;
    float4x4 objectToWorld = WXPB_PROP_RUNTIME_OBJECT_TO_WORLD;
    float3 center = mul(objectToWorld, float4(data.position, 1)).xyz;
    float3 right = float3(1,0,0), up = float3(0,1,0), forward = float3(0,0,1);
    int alignment = (int)round(WXPB_PROP_BATCH_PARAMS.z);
    if (alignment == WXPB_RENDER_ALIGNMENT_LOCAL)
    {
        right = mul((float3x3)objectToWorld, right);
        up = mul((float3x3)objectToWorld, up);
        forward = mul((float3x3)objectToWorld, forward);
    }
    else if (alignment == WXPB_RENDER_ALIGNMENT_VIEW || alignment == WXPB_RENDER_ALIGNMENT_FACING || alignment == WXPB_RENDER_ALIGNMENT_VELOCITY)
    {
        #if defined(WXPB_MESH_SLOT_RANGE)
            float3 viewRight = normalize(GetWorldToViewMatrix()[0].xyz);
            float3 viewUp = normalize(GetWorldToViewMatrix()[1].xyz);
            float3 viewForward = normalize(GetViewForwardDir());
            float3 cameraPosition = GetCameraPositionWS();
        #else
            float3 viewRight = WXPB_PROP_CAMERA_RIGHT.xyz;
            float3 viewUp = WXPB_PROP_CAMERA_UP.xyz;
            float3 viewForward = WXPB_PROP_CAMERA_FORWARD.xyz;
            float3 cameraPosition = WXPB_PROP_CAMERA_POS.xyz;
        #endif
        float3 objectRight = mul((float3x3)objectToWorld, float3(1,0,0));
        float3 objectUp = mul((float3x3)objectToWorld, float3(0,1,0));
        float3 objectForward = mul((float3x3)objectToWorld, float3(0,0,1));
        float3 objectScale = float3(length(objectRight), length(objectUp), length(objectForward));
        right = viewRight; up = viewUp; forward = viewForward;
        if (alignment == WXPB_RENDER_ALIGNMENT_FACING || alignment == WXPB_RENDER_ALIGNMENT_VELOCITY)
        {
            float3 direction = alignment == WXPB_RENDER_ALIGNMENT_FACING ? cameraPosition - center :
                objectRight * data.velocity.x + objectUp * data.velocity.y + objectForward * data.velocity.z;
            forward = dot(direction, direction) > 1e-8 ? normalize(direction) :
                (alignment == WXPB_RENDER_ALIGNMENT_FACING ? viewForward : float3(0,0,1));
            float3 upReference = alignment == WXPB_RENDER_ALIGNMENT_FACING ? viewUp :
                (abs(forward.y) < .999 ? float3(0,1,0) : float3(1,0,0));
            right = cross(upReference, forward);
            right = dot(right,right) > 1e-8 ? normalize(right) : viewRight;
            up = normalize(cross(forward, right));
        }
        // Same View/Facing/Velocity scale convention as the existing Mesh path.
        right *= objectScale.x;
        up *= objectScale.y;
        forward *= objectScale.z;
    }
    else if (alignment != WXPB_RENDER_ALIGNMENT_WORLD) return false;

    float3 rx = WXPBRotateByQuaternion(float3(data.size.x,0,0), data.rotation);
    float3 ry = WXPBRotateByQuaternion(float3(0,data.size.y,0), data.rotation);
    float3 rz = WXPBRotateByQuaternion(float3(0,0,data.pathValue), data.rotation);
    float3 x = right * rx.x + up * rx.y + forward * rx.z;
    float3 y = right * ry.x + up * ry.y + forward * ry.z;
    float3 z = right * rz.x + up * rz.y + forward * rz.z;
    // A singular Local matrix cannot round-trip through TransformWorldToObject.
    // Use the already-known object-space particle basis for position, normal and tangent.
    bool singularLocal = alignment == WXPB_RENDER_ALIGNMENT_LOCAL &&
        abs(dot(right, cross(up, forward))) < 1e-12;
    float3 basisX = singularLocal ? rx : x;
    float3 basisY = singularLocal ? ry : y;
    float3 basisZ = singularLocal ? rz : z;
    float basisDeterminant = dot(basisX, cross(basisY, basisZ));
    float orientation = basisDeterminant < 0 ? -1 : 1;
    float3 pivot = WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_PIVOT).xyz;
    #if defined(WXPB_MESH_COMMON_INPUT)
        WXPBCommonMeshInput meshInput;
        if (!WXPBReadCommonMesh(input, candidate, meshInput)) return false;
        float3 meshPosition = meshInput.Position;
        float3 meshNormal = meshInput.Normal;
        float4 meshTangent = meshInput.Tangent;
        float2 meshUv = meshInput.Uv0;
        float3 meshBoundsSize = meshInput.BoundsSize;
    #else
        float3 meshPosition = input.topology;
        float3 meshNormal = input.normal;
        float4 meshTangent = input.tangent;
        float2 meshUv = input.uv;
        float3 meshBoundsSize = WXPB_PROP_VTF_PARAMS.yzw;
    #endif
    float3 vertex = meshPosition + pivot * float3(1,1,-1) * meshBoundsSize;
    if (singularLocal)
        positionOS = data.position + rx * vertex.x + ry * vertex.y + rz * vertex.z;
    else
        positionOS = TransformWorldToObject(center + x * vertex.x + y * vertex.y + z * vertex.z);
    // Inverse-transpose normal and transformed tangent, including non-uniform scale.
    // A flat Mesh can still draw with a zero scale axis; keep its varyings finite.
    float3 normal = (cross(basisY,basisZ) * meshNormal.x + cross(basisZ,basisX) * meshNormal.y +
        cross(basisX,basisY) * meshNormal.z) * orientation;
    float3 fallbackNormal = cross(basisX,basisY);
    normal = dot(normal,normal) > 1e-20 ? normalize(normal) :
        (dot(fallbackNormal,fallbackNormal) > 1e-20 ? normalize(fallbackNormal) : float3(0,0,1));
    float3 tangent = basisX * meshTangent.x + basisY * meshTangent.y + basisZ * meshTangent.z;
    tangent = dot(tangent,tangent) > 1e-20 ? normalize(tangent) :
        (dot(basisX,basisX) > 1e-20 ? normalize(basisX) : float3(1,0,0));
    float handedness = abs(meshTangent.w) > .5 ? meshTangent.w : 1;
    if (singularLocal)
    {
        normalOS = normal;
        tangentOS = float4(tangent, handedness * orientation);
    }
    else
    {
        normalOS = TransformWorldToObjectNormal(normal);
        tangentOS = float4(TransformWorldToObjectDir(tangent), handedness * orientation * GetOddNegativeScale());
    }
    // Mesh topology already owns UV0. A zero-area TSA rectangle is not a
    // valid source UV domain and collapses the mesh to a single texel column;
    // use the complete Mesh UV domain in source-tile space instead. Non-zero
    // signed TSA rectangles remain unchanged so flipbook and mirrored meshes
    // keep their existing sampling behavior.
    if (abs(data.uvRect.z) < 1e-6 || abs(data.uvRect.w) < 1e-6)
        sourceUV = meshUv;
    else
    {
        float2 atlasUV = data.uvRect.xy + meshUv * data.uvRect.zw;
        sourceUV = (atlasUV * WXPB_PROP_ATLAS_SIZE.xy - WXPB_PROP_ATLAS_PIXELS.xy) / WXPB_PROP_ATLAS_PIXELS.zw;
    }
    color = WXPB_PROP_VERTEX_COLOR_ENABLED > .5 ? half4(data.color) : half4(1,1,1,1);
    if (WXPB_PROP_VERTEX_NORMAL_DISABLED > .5) normalOS = 0;
    #if !defined(UNITY_COLORSPACE_GAMMA)
        if (WXPB_PROP_APPLY_ACTIVE_COLOR_SPACE > .5) color.rgb = SRGBToLinear(color.rgb);
    #endif
    return true;
}
bool WXPBReconstructUrpMeshVertex(WXPBSurfaceAttributes input, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 sourceUV, out half4 color)
{
    WXPBPayloadAddress address;
    return WXPBReconstructUrpMeshVertex(input, positionOS, normalOS, tangentOS, sourceUV, color, address);
}
#endif

#endif // Main particle reconstruction

#endif
