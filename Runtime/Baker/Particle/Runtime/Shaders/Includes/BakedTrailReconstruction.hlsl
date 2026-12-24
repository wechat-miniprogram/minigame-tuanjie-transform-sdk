#ifndef WXPB_TRAIL_RECONSTRUCTION_INCLUDED
#define WXPB_TRAIL_RECONSTRUCTION_INCLUDED

#if !defined(WXPB_USE_PLAYBACK_CBUFFER) || !WXPB_USE_PLAYBACK_CBUFFER
WXPB_DECLARE_TRAIL_SIMULATION_TO_WORLD;
WXPB_DECLARE_TRAIL_SIMULATION_TO_VIEW;
#endif
float3 WXPBTrailNativePoint(float4x4 m,float3 p)
{
    precise float3 x=m._m00_m10_m20*p.x;
    precise float3 y=m._m01_m11_m21*p.y;
    precise float3 z=m._m02_m12_m22*p.z;
    precise float3 xy=x+y;
    precise float3 zw=z+m._m03_m13_m23;
    precise float3 result=xy+zw;
    return result;
}

int WXPBTrailPointCorner(int first, int pointIndex)
{
    return first + (pointIndex == 0 ? 0 : 6 * (pointIndex - 1) + 1);
}

float3 WXPBTrailLocalViewPoint(int frame,int first,int pointIndex)
{
    int2 address = WXPBResolveTrailCorner(frame, WXPBTrailPointCorner(first, pointIndex));
    float3 center = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_SIMULATION_CENTER).xyz;
    return WXPBTrailNativePoint(WXPB_PROP_TRAIL_SIMULATION_TO_VIEW, center);
}

float3 WXPBTrailWorldViewPoint(int frame, int corner, float4x4 objectToWorld, float4x4 worldToView)
{
    int2 address = WXPBResolveTrailCorner(frame, corner);
    float3 center = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_NODE_CENTER).xyz;
    float3 compensation = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_NODE_COMPENSATION).xyz;
    float3 world = mul(objectToWorld, float4(center, 1)).xyz + mul((float3x3)objectToWorld, compensation);
    return mul(worldToView, float4(world, 1)).xyz;
}

// Current Trail schema semantic curve inputs are evaluated from the saved strip prefix. No baked view vertices.
float2 WXPBTrailSafeUnit(float2 value)
{
    return value * rsqrt(max(dot(value, value), 1e-30));
}
int WXPBTrailPrefixStart(WXPBBakedTrailData data, bool local, out float3 previousViewPoint)
{
    previousViewPoint = 0;
    // A ratio >= 1 resets the smoothed edge. In Local space the incoming
    // segment must also set the direction without relying on earlier points.
    // Bound the extra reads when a strip has no nearby reset.
    const int maxLookback = 8;
    int firstCandidate = max(2, data.pointIndex - maxLookback + 1);
    [loop] for (int k = data.pointIndex; k >= firstCandidate; k--)
    {
        float ratio = data.segmentToWidthRatio;
        if (k != data.pointIndex)
        {
            int2 address = WXPBResolveTrailCorner(data.frame, WXPBTrailPointCorner(data.firstCorner, k));
            ratio = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_METRICS).x;
        }
        if (ratio < 1) continue;
        if (!local) return k;

        float3 from = WXPBTrailLocalViewPoint(data.frame, data.firstCorner, k - 1);
        float3 to = WXPBTrailLocalViewPoint(data.frame, data.firstCorner, k);
        float3 direction = from - to;
        if (dot(direction, direction) >= 1e-5)
        {
            previousViewPoint = from;
            return k;
        }
    }
    return 0;
}

float3 WXPBReconstructStraightTrail(inout WXPBBakedTrailData data, float4x4 objectToWorld, float4x4 worldToView, out float2 surfaceUV)
{
    surfaceUV = data.uv;
    int first = data.firstCorner, pointIndex = data.pointIndex, count = data.pointCount;
    int last = count - 1;
    bool local = WXPBTrailUsesLocalCenters();
    bool localCurve = local && count > 2;
    float3 center = local
        ? WXPBTrailNativePoint(WXPB_PROP_TRAIL_SIMULATION_TO_WORLD, data.center)
        : mul(objectToWorld, float4(data.center, 1)).xyz + mul((float3x3)objectToWorld, data.centerCompensation);
    if (first < 0 || pointIndex < 0 || pointIndex >= count || count < 2 ||
        first + 6 * (count - 1) > WXPBTrailCountValue) return center;
    float4x4 nodeToView = mul(worldToView, objectToWorld);
    float2 prior = 0, left = 0, right = 0;
    float shortLength = 0;
    bool twoPoint = count == 2;
    float3 headView = 0, tailView = 0, shortDirection = 0;
    UNITY_BRANCH if (twoPoint)
    {
        UNITY_BRANCH if (local)
        {
            headView = WXPBTrailLocalViewPoint(data.frame, first, 0);
            tailView = WXPBTrailLocalViewPoint(data.frame, first, 1);
        }
        else
        {
            headView = WXPBTrailWorldViewPoint(data.frame, first, objectToWorld, worldToView);
            tailView = WXPBTrailWorldViewPoint(data.frame, first + 1, objectToWorld, worldToView);
        }
        shortDirection = headView - tailView;
        shortLength = length(shortDirection);
    }
    float3 previousDirection = 0, previousViewPoint = 0;
    float3 secondViewPoint = 0;
    int start = 0;
    UNITY_BRANCH if (!twoPoint && pointIndex > 2)
        start = WXPBTrailPrefixStart(data, local, previousViewPoint);
    int payloadWidth = WXPBTrailPayloadWidth;
    const int pointStep = 6 * WXPB_STRAIGHT_TRAIL_ROWS;
    int pointRows = 0;
    UNITY_BRANCH if (payloadWidth < pointStep)
        pointRows = pointStep / payloadWidth;
    int pointColumns = pointStep - pointRows * payloadWidth;
    int2 address = WXPBResolveTrailCorner(data.frame, WXPBTrailPointCorner(first, start));
    [loop] for (int k = start; k <= min(pointIndex + 2, last); k++)
    {
        float4 metrics = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_METRICS);
        float3 p, d;
        UNITY_BRANCH if (twoPoint)
        {
            d = shortDirection;
            p = k == 0 ? headView : tailView;
        }
        else if (localCurve)
        {
            UNITY_BRANCH if (k == 1)
            {
                // Both leading points use the same direction and look-ahead.
                p = secondViewPoint;
                d = previousDirection;
            }
            else
            {
                float3 simulationCenter = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_SIMULATION_CENTER).xyz;
                p = WXPBTrailNativePoint(WXPB_PROP_TRAIL_SIMULATION_TO_VIEW, simulationCenter);
                float3 from = previousViewPoint, to = p;
                int next = k + 1;
                UNITY_BRANCH if (k == 0)
                {
                    secondViewPoint = WXPBTrailLocalViewPoint(data.frame, first, 1);
                    from = p;
                    to = secondViewPoint;
                    next = 2;
                }
                d = from - to;
                UNITY_BRANCH if (dot(d, d) < 1e-5 && next < count)
                    d = to - WXPBTrailLocalViewPoint(data.frame, first, next);
                if (dot(d, d) < 1e-5) d = previousDirection; else previousDirection = d;
            }
            previousViewPoint = p;
        }
        else
        {
            float3 nodeCenter = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_NODE_CENTER).xyz;
            float3 nodeDirection = WXPBLoadTrailField(address, WXPB_TRAIL_FIELD_NODE_DIRECTION).xyz;
            p = mul(nodeToView, float4(nodeCenter, 1)).xyz;
            d = mul((float3x3)nodeToView, nodeDirection);
        }
        if (dot(d,d) < 1e-30) d = float3(1,0,0);
        p = (step(0, p) * 2 - 1) * max(abs(p), .01);
        float2 current = WXPBTrailSafeUnit(float2(d.z*p.y-d.y*p.z, d.x*p.z-d.z*p.x));
        float2 previous = prior;
        float ratio = twoPoint
            ? shortLength / (2 * metrics.z * length(mul((float3x3)nodeToView, float3(1, 0, 0))))
            : metrics.x;
        if (k > 0 && ratio < 1)
        {
            float2 average = (prior + current) * .5;
            float weight = max(2 * ratio - 1, 0);
            float2 previousBlend = lerp(average, prior, weight);
            float2 currentBlend = lerp(average, current, weight);
            previous = dot(previousBlend,previousBlend)>1e-30 ? WXPBTrailSafeUnit(previousBlend) : prior;
            current = dot(currentBlend,currentBlend)>1e-30 ? WXPBTrailSafeUnit(currentBlend) : current;
        }
        if (k - 1 == pointIndex) left = previous;
        if (k - 1 == pointIndex + 1) right = previous;
        if (k == last) { if (pointIndex == last) left = current; if (pointIndex + 1 == last) right = current; }
        prior = current;

        // The first representative corner advances by one corner. All later
        // representatives are six corners apart in the expanded triangle list.
        int nextColumn = address.x + (k == 0 ? WXPB_STRAIGHT_TRAIL_ROWS : pointColumns);
        int carry = (int)(nextColumn >= payloadWidth);
        address = int2(nextColumn - carry * payloadWidth, address.y + carry + (k == 0 ? 0 : pointRows));
    }
    float2 edge = pointIndex == 0 ? right : left;
    if (pointIndex > 0 && pointIndex < last)
    {
        float2 sideSum = left + right;
        float reverseBlend = dot(sideSum, sideSum) * 50;
        float sideDot = dot(left, right);
        if (reverseBlend < 1 && sideDot < 0)
        {
            // Cancel the small miter denominator against the reverse blend.
            edge = left * (1 - reverseBlend) + sideSum * 100;
        }
        else
        {
            float blend = min(saturate(dot(left-right,left-right)*50), saturate(reverseBlend));
            edge = lerp(left, sideSum / (1 + sideDot), blend);
        }
        edge *= min(1, data.joinLimit * rsqrt(max(dot(edge,edge),1e-30)));
    }
    float3 worldSide = mul(transpose((float3x3)worldToView), float3(edge, 0));
    float scale = length(mul((float3x3)objectToWorld, float3(1,0,0)));
    float t=twoPoint && pointIndex>0 ? shortLength/max(shortLength,1e-6) : 0;
#if defined(WXPB_TRAIL_LOCAL_STRETCH_UV)
    // Local Stretch uses cumulative distances after the current view transform.
    // Never use the join-direction fallback or the width polynomial as arc length.
    if (twoPoint) surfaceUV.x = t;
    else if (pointIndex == 0) surfaceUV.x = 0;
    else
    {
        float3 previousPoint = WXPBTrailLocalViewPoint(data.frame, first, 0);
        precise float total = 0;
        float prefix = 0;
        [loop] for (int pointOrdinal = 1; pointOrdinal < count; pointOrdinal++)
        {
            float3 nextPoint = WXPBTrailLocalViewPoint(data.frame, first, pointOrdinal);
            total += length(previousPoint - nextPoint);
            if (pointOrdinal == pointIndex) prefix = total;
            previousPoint = nextPoint;
        }
        surfaceUV.x = prefix / max(total, 1e-6);
    }
    float2 fade = WXPB_PROP_TRAIL_ALPHA_FADE.xy;
    UNITY_BRANCH if (fade.y > fade.x)
    {
        int2 head = WXPBResolveTrailCorner(data.frame, first);
        float headAlpha = WXPBLoadTrailField(head, WXPB_TRAIL_FIELD_COLOR).a;
        float2 bytes = floor(saturate((fade.y - float2(data.uv.x, surfaceUV.x)) / (fade.y - fade.x)) * 255 + .5);
        if (headAlpha == 1 && bytes.x == round(data.color.a * 255)) data.color.a = bytes.y * (1.0 / 255.0);
    }
#endif
    float4 poly=data.widthPolynomial;
    float width=((poly.x*t+poly.y)*t+poly.z)*t+poly.w;
    return center + worldSide * (data.role * width * .5 * scale);
}

#endif
