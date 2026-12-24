#ifndef WXPB_BAKED_BILLBOARD_ALIGNMENT_INCLUDED
#define WXPB_BAKED_BILLBOARD_ALIGNMENT_INCLUDED

// Declare the dependency explicitly so this include remains safe when a new
// material Shader includes alignment without knowing its required order.
#include "BakedParticleData.hlsl"

// Non-freeform Stretch: U runs from the particle head towards its tail.
void WXPBResolveStretchAxes(float3 velocity, float3 position, float3 cameraPosition,
    float3 cameraRight, float3 cameraUp, bool hasNativeSizeAxis, inout float3 sizeAxis, out float3 side)
{
    float speed = length(velocity);
    float3 direction = speed > 1e-8 ? velocity / speed : cameraUp;
    float3 planeNormal = normalize(cross(cameraRight, cameraUp));
    // Native non-freeform Stretch uses cross(viewDirection, velocity).
    // The inverse order mirrors the quad across its length axis.
    side = cross(position - cameraPosition, direction);
    side -= planeNormal * dot(side, planeNormal);
    float sideLength = length(side);
    // When the view is parallel to the velocity the cross product is degenerate.
    // Native keeps the Stretch quad edge-on there (zero visible width), so fall back
    // to the view direction (width parallel to view) instead of cameraRight, which
    // would draw a visible quad from a camera looking along the velocity.
    side = sideLength > 1e-8 ? side / sideLength : planeNormal;
    sizeAxis = hasNativeSizeAxis ? sizeAxis : direction;
}

float3 WXPBResolveStretchOffset(float2 corner, float2 size, float3 velocity,
    float lengthScale, float velocityScale, float3 pivot, float3 sizeAxis, float3 side)
{
    return sizeAxis * (-(corner.x + 0.5) * size.y * lengthScale + 2.0 * pivot.y * size.y)
        - velocity * ((corner.x + 0.5) * velocityScale)
        + side * ((corner.y + pivot.x) * size.x);
}

float3 WXPBResolveStretchOffset(float2 corner, float2 size, float3 velocity,
    float lengthScale, float velocityScale, float3 pivot, float3 position,
    float3 cameraPosition, float3 cameraRight, float3 cameraUp, float3 sizeAxis, bool hasNativeSizeAxis)
{
    float3 side;
    WXPBResolveStretchAxes(velocity, position, cameraPosition, cameraRight, cameraUp, hasNativeSizeAxis, sizeAxis, side);
    return WXPBResolveStretchOffset(corner, size, velocity, lengthScale, velocityScale, pivot, sizeAxis, side);
}

float3 WXPBOffsetVerticalBillboard(float2 corner, float2 size,
    float3 right, float3 up, float3 planePivot, float3 depthPivot)
{
    float3 plane = right * corner.x + up * corner.y + planePivot;
    return plane * float3(size.x, size.y, size.x) + depthPivot;
}

float3 WXPBOffsetCenteredBillboard(float2 corner, float2 size,
    float3 right, float3 up, float3 pivot, float3 depthPivot)
{
    return right * (corner.x + pivot.x) * size.x
        + up * (corner.y + pivot.y) * size.y
        + depthPivot;
}

struct WXPBBillboardOffsets
{
    // Keep corner/origin on their existing direct evaluation path. The axes are
    // analytic affine derivatives, mathematically equal to the former finite
    // differences without spending two more full offset evaluations.
    float3 corner, origin, axisU, axisV;
};

WXPBBillboardOffsets WXPBResolveBillboardOffsets(int renderMode, int renderAlignment,
    float2 corner, float2 size, float3 right, float3 up, float3 pivot, float3 velocity,
    float lengthScale, float velocityScale, float3 position, float3 cameraPosition,
    float3 cameraRight, float3 cameraUp, float3 nativeSizeAxis, bool hasNativeSizeAxis, bool sampleSurface)
{
    // Single-corner callers supply false, so the auxiliary samples compile out.
    WXPBBillboardOffsets offsets = (WXPBBillboardOffsets)0;
    // Keep the near-zero billboard fallback and evaluate all samples with the same axes.
    // Native Stretch still stretches along a tiny (nonzero) velocity; the old 1e-6
    // squared-speed gate sent such systems through the billboard fallback, which made
    // them face the camera instead of staying edge-on from the side.
    if (renderMode == WXPB_RENDER_MODE_STRETCH && dot(velocity, velocity) > 1e-12)
    {
        float3 side;
        WXPBResolveStretchAxes(velocity, position, cameraPosition, cameraRight, cameraUp,
            hasNativeSizeAxis, nativeSizeAxis, side);
        offsets.corner = WXPBResolveStretchOffset(corner, size,
            velocity, lengthScale, velocityScale, pivot, nativeSizeAxis, side);
        if (sampleSurface)
        {
            offsets.origin = WXPBResolveStretchOffset(float2(0, 0), size,
                velocity, lengthScale, velocityScale, pivot, nativeSizeAxis, side);
            offsets.axisU = -nativeSizeAxis * (size.y * lengthScale)
                - velocity * velocityScale;
            offsets.axisV = side * size.x;
        }
        return offsets;
    }

    float3 forward = normalize(cross(right, up));
    // View's positive Z pivot is camera-facing.
    if (renderMode == WXPB_RENDER_MODE_BILLBOARD && renderAlignment == WXPB_RENDER_ALIGNMENT_VIEW)
        forward = -forward;
    float3 depthPivot = forward * pivot.z * size.x;
    if (renderMode == WXPB_RENDER_MODE_VERTICAL_BILLBOARD)
    {
        // Apply independent plane sizes after rotating the corner and translating its pivot.
        float3 planePivot = (right - up) * float3(pivot.x, -pivot.y, pivot.x);
        offsets.corner = WXPBOffsetVerticalBillboard(corner, size, right, up, planePivot, depthPivot);
        if (sampleSurface)
        {
            offsets.origin = WXPBOffsetVerticalBillboard(float2(0, 0), size, right, up, planePivot, depthPivot);
            float3 scaledAxes = float3(size.x, size.y, size.x);
            offsets.axisU = right * scaledAxes;
            offsets.axisV = up * scaledAxes;
        }
        return offsets;
    }

    offsets.corner = WXPBOffsetCenteredBillboard(corner, size, right, up, pivot, depthPivot);
    if (sampleSurface)
    {
        offsets.origin = WXPBOffsetCenteredBillboard(float2(0, 0), size, right, up, pivot, depthPivot);
        offsets.axisU = right * size.x;
        offsets.axisV = up * size.y;
    }
    return offsets;
}

float3 WXPBResolveBillboardOffset(int renderMode, int renderAlignment, float2 corner, float2 size,
    float3 right, float3 up, float3 pivot, float3 velocity,
    float lengthScale, float velocityScale, float3 position,
    float3 cameraPosition, float3 cameraRight, float3 cameraUp, float3 nativeSizeAxis, bool hasNativeSizeAxis)
{
    WXPBBillboardOffsets offsets = WXPBResolveBillboardOffsets(renderMode, renderAlignment, corner, size,
        right, up, pivot, velocity, lengthScale, velocityScale, position, cameraPosition, cameraRight, cameraUp,
        nativeSizeAxis, hasNativeSizeAxis, false);
    return offsets.corner;
}

void WXPBApplyBillboardParticleRoll(
    float3 basisRight,
    float3 basisUp,
    float sinAngle,
    float cosAngle,
    out float3 right,
    out float3 up)
{
    right = basisRight * cosAngle - basisUp * sinAngle;
    up = basisRight * sinAngle + basisUp * cosAngle;
}

// Planar particle size is a diagonal, not an edge length. Both modes consume roll.
static const float WXPB_PLANAR_DIAGONAL_TO_EDGE = 0.7071067811865475; // 1 / sqrt(2)
void WXPBResolveHorizontalBasis(int alignment, float4x4 objectToWorld,
    float sine, float cosine, out float3 right, out float3 up)
{
    float3 basisRight = alignment == WXPB_RENDER_ALIGNMENT_LOCAL
        ? normalize(mul((float3x3)objectToWorld, float3(1,0,0))) : float3(1,0,0);
    float3 basisUp = alignment == WXPB_RENDER_ALIGNMENT_LOCAL
        ? normalize(mul((float3x3)objectToWorld, float3(0,0,1))) : float3(0,0,1);
    WXPBApplyBillboardParticleRoll(basisRight, basisUp, sine, cosine, right, up);
    right *= WXPB_PLANAR_DIAGONAL_TO_EDGE;
    up *= WXPB_PLANAR_DIAGONAL_TO_EDGE;
}

void WXPBResolveVerticalBasis(float3 cameraRight, float sine, float cosine,
    out float3 right, out float3 up)
{
    // Native Vertical uses camera orientation even for off-axis particles.
    // Preserve the camera right axis' yaw sine, then remove its vertical tilt.
    // Normalizing XZ instead changes yaw when the camera carries roll/pitch.
    float yawSine = clamp(cameraRight.z, -1.0, 1.0);
    float yawCosine = sqrt(max(0.0, 1.0 - yawSine * yawSine));
    float3 basisRight = float3(cameraRight.x < 0 ? -yawCosine : yawCosine, 0, yawSine);
    WXPBApplyBillboardParticleRoll(basisRight, float3(0,1,0), sine, cosine, right, up);
    right *= WXPB_PLANAR_DIAGONAL_TO_EDGE;
    up *= WXPB_PLANAR_DIAGONAL_TO_EDGE;
}

void WXPBResolveCameraPlaneBasis(
    float3 cameraRight,
    float3 cameraUp,
    bool allowCameraRoll,
    out float3 planeRight,
    out float3 planeUp,
    out float3 planeForward)
{
    float3 forwardCross = cross(cameraRight, cameraUp);
    float forwardSqrMagnitude = dot(forwardCross, forwardCross);
    planeForward = forwardSqrMagnitude > 1e-10
        ? forwardCross * rsqrt(forwardSqrMagnitude)
        : float3(0.0, 0.0, 1.0);
    if (allowCameraRoll)
    {
        planeRight = cameraRight;
        planeUp = cameraUp;
        return;
    }

    // ParticleSystemRenderer.allowRoll controls Camera Z-axis roll. It does
    // not disable the particle's own rotation. Rebuild the camera plane from
    // a stable world reference when Camera roll is disabled.
    float3 referenceUp = abs(planeForward.y) < 0.999
        ? float3(0.0, 1.0, 0.0)
        : float3(0.0, 0.0, 1.0);
    planeRight = normalize(cross(referenceUp, planeForward));
    planeUp = normalize(cross(planeForward, planeRight));
}

#if !defined(WXPB_USE_PLAYBACK_CBUFFER) || !WXPB_USE_PLAYBACK_CBUFFER
WXPB_DECLARE_SOURCE_SPACES;
#endif
float3 WXPBRotateX(float3 v,float angle) { float s,c; sincos(angle,s,c); return float3(v.x,c*v.y-s*v.z,s*v.y+c*v.z); }
float3 WXPBRotateY(float3 v,float angle) { float s,c; sincos(angle,s,c); return float3(c*v.x+s*v.z,v.y,-s*v.x+c*v.z); }
float3 WXPBRotateZ(float3 v,float angle) { float s,c; sincos(angle,s,c); return float3(c*v.x-s*v.y,s*v.x+c*v.y,v.z); }

// Angular state, source motion and coordinate frame are separate semantic inputs.
void WXPBResolveBillboardAlignmentBasis(
    int renderAlignment,
    float4 particleRotation,
    float3 sourceVelocity,
    float3 sourceEulerDegrees,
    float4 sourceToNodeRotation,
    float3 worldPosition,
    float3 cameraRight,
    float3 cameraUp,
    float3 cameraPosition,
    float4x4 objectToWorld,
    bool allowCameraRoll,
    float sinAngle,
    float cosAngle,
    out float3 right,
    out float3 up)
{
    float3 cameraPlaneRight;
    float3 cameraPlaneUp;
    float3 cameraPlaneForward;
    WXPBResolveCameraPlaneBasis(
        cameraRight,
        cameraUp,
        allowCameraRoll,
        cameraPlaneRight,
        cameraPlaneUp,
        cameraPlaneForward);

    // Particle rotation is independent from Renderer.allowRoll. The latter
    // only decides whether Camera Z-axis roll participates in camera-facing
    // alignment.
    float3 viewRight;
    float3 viewUp;
    WXPBApplyBillboardParticleRoll(
        cameraPlaneRight,
        cameraPlaneUp,
        sinAngle,
        cosAngle,
        viewRight,
        viewUp);

    // Fail-safe default for unsupported/corrupt alignment values.
    right = viewRight;
    up = viewUp;

    if (renderAlignment == WXPB_RENDER_ALIGNMENT_VIEW)
    {
        // View consumes the full particle rotation: X/Y tilt turns the camera
        // plane out of plane; reducing it to a Z/W roll would drop that tilt.
        // The stored Z half-angle is the opposite handedness of the View roll
        // contract; flip it before applying the full quaternion (X/Y stay).
        float4 viewRotation = float4(particleRotation.x, particleRotation.y, -particleRotation.z, particleRotation.w);
        float3 qr = WXPBRotateByQuaternion(float3(1.0, 0.0, 0.0), viewRotation);
        float3 qu = WXPBRotateByQuaternion(float3(0.0, 1.0, 0.0), viewRotation);
        right = cameraPlaneRight * qr.x + cameraPlaneUp * qr.y + cameraPlaneForward * qr.z;
        up = cameraPlaneRight * qu.x + cameraPlaneUp * qu.y + cameraPlaneForward * qu.z;
        // Local/World View keeps raw payload size (0=Local, 1=World, 2=Custom);
        // Hierarchy projects the node scale onto the camera-plane basis instead.
        // Custom simulation keeps its existing converted-size path.
        if ((int)WXPB_PROP_SOURCE_SPACES.x <= 1 && (int)WXPB_PROP_SOURCE_SPACES.y == 0)
        {
            right *= length(mul((float3x3)objectToWorld, right));
            up *= length(mul((float3x3)objectToWorld, up));
        }
        return;
    }

    if (renderAlignment == WXPB_RENDER_ALIGNMENT_WORLD)
    {
        float3 worldRight = float3(1.0, 0.0, 0.0);
        float3 worldUp = float3(0.0, 1.0, 0.0);
        WXPBApplyBillboardParticleRoll(
            worldRight,
            worldUp,
            sinAngle,
            cosAngle,
            right,
            up);
        return;
    }

    if (renderAlignment == WXPB_RENDER_ALIGNMENT_LOCAL)
    {
        float3 nodeRight = WXPBRotateByQuaternion(
            float3(1.0, 0.0, 0.0),
            particleRotation);
        float3 nodeUp = WXPBRotateByQuaternion(
            float3(0.0, 1.0, 0.0),
            particleRotation);

        // World simulation stores the rotation converted by sourceToNode (the
        // node world inverse); undo that conversion before the node matrix is
        // applied again for the Local alignment basis.
        if ((int)WXPB_PROP_SOURCE_SPACES.x == 1)
        {
            nodeRight = normalize(mul((float3x3)objectToWorld, nodeRight));
            nodeUp = normalize(mul((float3x3)objectToWorld, nodeUp));
        }

        // Preserve the complete parent-chain linear transform. Normalizing
        // would silently remove hierarchy scale.
        right = mul((float3x3)objectToWorld, nodeRight);
        up = mul((float3x3)objectToWorld, nodeUp);
        return;
    }

    if (renderAlignment == WXPB_RENDER_ALIGNMENT_FACING)
    {
        // UV right x up points away from the eye: topology (0,2,1) then
        // faces the eye with Cull Back. Mesh Facing uses a different frame.
        float3 fromEye = worldPosition - cameraPosition;
        float3 forward = dot(fromEye, fromEye) < 1e-6
            ? cameraPlaneForward : normalize(fromEye);
        float3 facingRight = cross(cameraUp, forward);
        facingRight = dot(facingRight, facingRight) < 1e-6
            ? cameraRight
            : normalize(facingRight);
        float3 facingUp = normalize(cross(forward, facingRight));
        // Native Facing uses the complete inverse-Euler particle rotation.
        // A Z/W twist alone drops the tilt of 3D-rotated billboards.
        float3 qr = WXPBRotateByQuaternion(float3(1,0,0), particleRotation);
        float3 qu = WXPBRotateByQuaternion(float3(0,1,0), particleRotation);
        right = facingRight * qr.x + facingUp * qr.y + forward * qr.z;
        up = facingRight * qu.x + facingUp * qu.y + forward * qu.z;
        if (!allowCameraRoll)
        {
            // Native removes camera roll inside the particle-facing plane,
            // after the full particle rotation. De-rolling the camera first
            // differs for off-axis or 3D-rotated particles.
            float cameraRoll = cameraRight.y == 0 && cameraUp.y == 0
                ? 0 : atan2(cameraRight.y, cameraUp.y);
            float sr, cr;
            sincos(cameraRoll, sr, cr);
            float3 unrolledRight = right * cr - up * sr;
            up = right * sr + up * cr;
            right = unrolledRight;
        }
        return;
    }

    if (renderAlignment == WXPB_RENDER_ALIGNMENT_VELOCITY)
    {
        bool local=(int)WXPB_PROP_SOURCE_SPACES.x==WXPB_SIMULATION_LOCAL && (int)WXPB_PROP_SOURCE_SPACES.z==WXPB_COORDINATE_NODE_LOCAL;
        float3 x=mul((float3x3)objectToWorld,float3(1,0,0)), y=mul((float3x3)objectToWorld,float3(0,1,0)), z=mul((float3x3)objectToWorld,float3(0,0,1));
        float3 lengths=float3(length(x),length(y),length(z));
        float scale=(lengths.x+lengths.y+lengths.z)/3;
        float tolerance=1e-4*max(1,max(lengths.x,max(lengths.y,lengths.z)));
        float3 xn=x/max(lengths.x,1e-20),yn=y/max(lengths.y,1e-20),zn=z/max(lengths.z,1e-20);
        bool uniformScaleBasis=all(lengths>1e-6) && dot(cross(x,y),z)>1e-6 && abs(lengths.x-lengths.y)<=tolerance && abs(lengths.x-lengths.z)<=tolerance &&
            abs(dot(xn,yn))<=1e-4 && abs(dot(xn,zn))<=1e-4 && abs(dot(yn,zn))<=1e-4;
        float3 qr=WXPBRotateByQuaternion(float3(1,0,0),particleRotation);
        float3 qu=WXPBRotateByQuaternion(float3(0,1,0),particleRotation);
        if(dot(sourceVelocity,sourceVelocity)<=1e-10 && local && (int)WXPB_PROP_SOURCE_SPACES.y==WXPB_SCALING_LOCAL && uniformScaleBasis)
        {
            float3 f=z/scale, second=cross(f,float3(1,0,0));
            right=(float3(qr.x,0,0)+second*qr.y+f*qr.z)*scale;
            up=(float3(qu.x,0,0)+second*qu.y+f*qu.z)*scale;
            return;
        }
        if(dot(sourceVelocity,sourceVelocity)>1e-10)
        {
            float3 d=normalize(sourceVelocity);
            // At the exact polar axis Metal atan2(0,0) can produce NaN.
            // Native polar alignment has zero azimuth (no extra quarter turn).
            float azimuth=d.x == 0 && d.y == 0 ? 0 : atan2(d.y,d.x)+1.5707963267948966;
            float polar=acos(clamp(d.z,-1,1));
            qr=WXPBRotateZ(WXPBRotateX(qr,polar),azimuth);
            qu=WXPBRotateZ(WXPBRotateX(qu,polar),azimuth);
        }
        else
        {
            float3 e=radians(sourceEulerDegrees);
            qr=local ? WXPBRotateY(WXPBRotateX(float3(1,0,0),-e.x),-e.y) : WXPBRotateZ(WXPBRotateX(float3(1,0,0),-1.5707963267948966-e.x),e.y);
            qu=local ? WXPBRotateY(WXPBRotateX(float3(0,1,0),-e.x),-e.y) : WXPBRotateZ(WXPBRotateX(float3(0,1,0),-1.5707963267948966-e.x),e.y);
        }
        right=mul((float3x3)objectToWorld,WXPBRotateByQuaternion(qr,sourceToNodeRotation));
        up=mul((float3x3)objectToWorld,WXPBRotateByQuaternion(qu,sourceToNodeRotation));
    }
}

// Shared viewport limit contract; the particle aspect ratio is preserved.
float2 WXPBConstrainBillboardScreenSize(float2 size, float3 center, float basisXScale,
    float4 limits, float3 cameraPosition, float3 cameraForward, float4 projection)
{
    float depth = projection.z > 0.5 ? 1.0 : dot(center - cameraPosition, cameraForward);
    if (depth <= 0) return size;
    depth = max(1e-6, depth);
    float fraction = max(abs(size.x), abs(size.y)) * basisXScale * projection.x / (2.0 * depth);
    return fraction > 1e-20 ? size * clamp(fraction, limits.x, limits.y) / fraction : size;
}

#endif
