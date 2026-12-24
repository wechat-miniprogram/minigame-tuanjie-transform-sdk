#ifndef WXPB_BAKED_URP_PARTICLES_LIT_VERTEX_INCLUDED
#define WXPB_BAKED_URP_PARTICLES_LIT_VERTEX_INCLUDED

#include "WXPBShaderProperties.generated.hlsl"

// Include the matching Particles Input before this bridge. Do not import
// ParticlesLitInput here: Simple Lit and Unlit have different material CBUFFERs.
#include "BakedUrpSurfaceVertex.hlsl"
#include "BakedQuadSurface.hlsl"
#define WXPBParticlesLitAttributes WXPBSurfaceAttributes

#if defined(WXPB_TRAIL_INPUT)
WXPB_DECLARE_TRAIL_ALPHA_FADE;
WXPB_DECLARE_TRAIL_ENABLED;
#include "BakedTrailData.hlsl"
#include "BakedTrailReconstruction.hlsl"
#endif

// The geometry stage supplies its world position once; no payload inspection here.
float4 WXPBParticlesWorldClip(float3 worldPosition,float4 originalClip)
{
#if defined(WXPB_TRAIL_INPUT)
    return TransformWorldToHClip(worldPosition);
#else
    return originalClip;
#endif
}

// Runtime paths bind _BatchParams.w as input role: Billboard=0, Mesh=1.
// Bit 1 selects the frozen World reference, bit 2 selects the Mesh current
// object override, and the role remains bit 0.
bool WXPBUsesBillboardSurfaceInput()
{
#if defined(WXPB_TRAIL_INPUT) || defined(WXPB_MESH_SLOT_RANGE)
    return false;
#elif defined(WXPB_QUAD_SLOT_INPUT)
    return true;
#else
    return ((int(round(WXPB_PROP_BATCH_PARAMS.w)) & WXPB_BATCH_INPUT_ROLE_MASK) == 0);
#endif
}

#if defined(_FLIPBOOKBLENDING_ON) && !defined(WXPB_TRAIL_INPUT) && !defined(WXPB_MESH_SLOT_RANGE)
#define WXPB_PARTICLES_FLIPBOOK_ADDRESS
bool WXPBLoadQuadFlipbookSample(WXPBPayloadAddress address,
    out WXPBQuadFlipbookSample flipbook)
{
    flipbook = (WXPBQuadFlipbookSample)0;
    if (address.valid == 0 || address.slot < (int)round(WXPB_PROP_BATCH_PARAMS.x) ||
        address.slot >= (int)round(WXPB_PROP_BATCH_PARAMS.x + WXPB_PROP_BATCH_PARAMS.y)) return false;
    float4 secondaryUvRect = WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_SECONDARY_UV_RECT);
    float4 state = WXPBLoadUrpSurfaceField(address, WXPB_BAKED_ROW_RENDERER_STATE);
    flipbook = WXPBDecodeQuadFlipbookSample(secondaryUvRect, state);
    return flipbook.valid == WXPB_BAKED_VALID_SAMPLE &&
        flipbook.animationBlend >= 0.0 && flipbook.animationBlend <= 1.0;
}

#endif

#if !defined(WXPB_MESH_SLOT_RANGE)
bool WXPBReconstructParticlesLitVertex(float3 topology, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 sourceUV, out half4 color, out float3 worldPosition
#if defined(WXPB_PARTICLES_FLIPBOOK_ADDRESS)
    , out WXPBPayloadAddress address
#endif
)
{
    worldPosition=0;
#if defined(WXPB_TRAIL_INPUT)
    {
        positionOS=0; normalOS=0; tangentOS=0; sourceUV=0; color=0;
        int corner=(int)round(topology.z);
        if((int)WXPB_PROP_TRAIL_ENABLED!=1 || corner<0 || corner>=WXPBTrailCountValue ||
            WXPBTrailFrameValue<0) return false;
        WXPBBakedTrailData trail=WXPBLoadBakedTrailData(WXPBTrailFrameValue,corner);
        float3 world=WXPBReconstructStraightTrail(trail,WXPB_PROP_RUNTIME_OBJECT_TO_WORLD,UNITY_MATRIX_V,sourceUV);
        worldPosition=world;
        positionOS=TransformWorldToObject(world);
        color=half4(trail.color);
        #if !defined(UNITY_COLORSPACE_GAMMA)
            if (WXPB_PROP_APPLY_ACTIVE_COLOR_SPACE > .5) color.rgb=SRGBToLinear(color.rgb);
        #endif
        // Default native Trail buffers omit Normal; their GPU default is world +Z.
        // An explicit custom Normal stream instead carries camera-backward normals.
        float3 normalWS=WXPB_PROP_VERTEX_NORMAL_DISABLED>.5 ? float3(0,0,1) : normalize(UNITY_MATRIX_V[2].xyz);
        normalOS=TransformWorldToObjectNormal(normalWS);
        // Missing native Tangent has default (+X,w=1), not a zero tangent frame.
        tangentOS=float4(TransformWorldToObjectDir(float3(1,0,0)),GetOddNegativeScale());
        return true;
    }
#else
    bool visible = WXPBReconstructUrpSurfaceVertex(topology, positionOS, normalOS, tangentOS, sourceUV, color
#if defined(WXPB_PARTICLES_FLIPBOOK_ADDRESS)
        , address
#endif
    );
    worldPosition=TransformObjectToWorld(positionOS);
    return visible;
#endif
}
#endif

bool WXPBReconstructParticlesLitVertex(WXPBParticlesLitAttributes input, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 sourceUV, out half4 color, out float3 worldPosition
#if defined(WXPB_PARTICLES_FLIPBOOK_ADDRESS)
    , out WXPBPayloadAddress address
#endif
)
{
    positionOS = 0; normalOS = float3(0,0,1); tangentOS = float4(1,0,0,1);
    sourceUV = 0; color = 0; worldPosition=0;
    #if defined(WXPB_MESH_SLOT_RANGE)
        bool visible = WXPBReconstructUrpMeshVertex(input, positionOS, normalOS, tangentOS, sourceUV, color);
        worldPosition = TransformObjectToWorld(positionOS);
        return visible;
    #else
    #if defined(WXPB_URP_MESH_INPUT) && !defined(WXPB_TRAIL_INPUT) && !defined(WXPB_QUAD_SLOT_INPUT)
        // The shared template can also be used by older Mesh materials.
        // Bake-generated Quad shaders already know the input role.
        if (WXPB_PROP_VTF_PARAMS.x > 0.5)
        {
            #if defined(WXPB_PARTICLES_FLIPBOOK_ADDRESS)
                address = (WXPBPayloadAddress)0;
            #endif
            bool visible=WXPBReconstructUrpMeshVertex(input, positionOS, normalOS, tangentOS, sourceUV, color);
            worldPosition=TransformObjectToWorld(positionOS);
            return visible;
        }
    #endif
    return WXPBReconstructParticlesLitVertex(input.topology, positionOS, normalOS, tangentOS, sourceUV, color, worldPosition
        #if defined(WXPB_PARTICLES_FLIPBOOK_ADDRESS)
            , address
        #endif
    );
    #endif
}

bool WXPBFillParticlesLitAttributes(WXPBParticlesLitAttributes input, out AttributesParticle source, out float3 worldPosition)
{
    source = (AttributesParticle)0;
    worldPosition = 0;
    UNITY_TRANSFER_INSTANCE_ID(input, source);
    float3 normal = 0;
    float4 tangent = 0;
    float2 uv = 0;
    #if defined(WXPB_PARTICLES_FLIPBOOK_ADDRESS)
        WXPBPayloadAddress address = (WXPBPayloadAddress)0;
    #endif
    bool visible = WXPBReconstructParticlesLitVertex(input, source.positionOS.xyz,
        normal, tangent, uv, source.color, worldPosition
        #if defined(WXPB_PARTICLES_FLIPBOOK_ADDRESS)
            , address
        #endif
    );
    source.positionOS.w = 1.0; // Homogeneous point, not a direction.
    source.texcoords.xy = uv;
    #if !defined(PARTICLES_EDITOR_META_PASS)
        source.normalOS = normal;
        source.tangentOS = tangent;
    #endif
    bool flipbookVisible = true;
    #if defined(_FLIPBOOKBLENDING_ON)
        source.texcoords.zw = uv;
        source.texcoordBlend = 0.0; // Default: current UV only, no next-frame blend.
        #if defined(WXPB_PARTICLES_FLIPBOOK_ADDRESS)
        if (visible && WXPBUsesBillboardSurfaceInput())
        {
            WXPBQuadFlipbookSample flipbook = (WXPBQuadFlipbookSample)0;
            // D8 and D9 belong to the exact frame and slot chosen for geometry.
            flipbookVisible = WXPBLoadQuadFlipbookSample(address, flipbook);
            if (flipbookVisible)
            {
                source.texcoords.zw = flipbook.secondaryUvOffset +
                    WXPBQuadCornerToUnitUv(input.topology.xy) * flipbook.secondaryUvScale;
                source.texcoordBlend = flipbook.animationBlend;
            }
        }
        #endif
    #endif
    return visible && flipbookVisible;
}

// Other surface adapters retain their compact call site; the world output is explicit in Trail passes.
#if defined(WXPB_PARTICLES_FLIPBOOK_ADDRESS)
bool WXPBReconstructParticlesLitVertex(float3 topology, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 sourceUV, out half4 color, out float3 worldPosition)
{
    WXPBPayloadAddress address;
    return WXPBReconstructParticlesLitVertex(topology, positionOS, normalOS, tangentOS, sourceUV, color, worldPosition, address);
}

bool WXPBReconstructParticlesLitVertex(WXPBParticlesLitAttributes input, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 sourceUV, out half4 color, out float3 worldPosition)
{
    WXPBPayloadAddress address;
    return WXPBReconstructParticlesLitVertex(input, positionOS, normalOS, tangentOS, sourceUV, color, worldPosition, address);
}
#endif

#if !defined(WXPB_MESH_SLOT_RANGE)
bool WXPBReconstructParticlesLitVertex(float3 topology, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 sourceUV, out half4 color)
{
    float3 worldPosition;
    return WXPBReconstructParticlesLitVertex(topology, positionOS, normalOS, tangentOS, sourceUV, color, worldPosition);
}
#endif

bool WXPBReconstructParticlesLitVertex(WXPBParticlesLitAttributes input,out float3 positionOS,
    out float3 normalOS,out float4 tangentOS,out float2 sourceUV,out half4 color)
{
    float3 worldPosition;
    return WXPBReconstructParticlesLitVertex(input,positionOS,normalOS,tangentOS,sourceUV,color,worldPosition);
}
bool WXPBFillParticlesLitAttributes(WXPBParticlesLitAttributes input,out AttributesParticle source)
{
    float3 worldPosition;
    return WXPBFillParticlesLitAttributes(input,source,worldPosition);
}
#undef WXPB_PARTICLES_FLIPBOOK_ADDRESS
#endif
