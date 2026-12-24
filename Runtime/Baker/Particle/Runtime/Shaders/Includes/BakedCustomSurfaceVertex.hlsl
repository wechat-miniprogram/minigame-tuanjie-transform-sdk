#ifndef WXPB_BAKED_CUSTOM_SURFACE_VERTEX_INCLUDED
#define WXPB_BAKED_CUSTOM_SURFACE_VERTEX_INCLUDED
#include "BakedUrpSurfaceVertex.hlsl"
#include "BakedAtlasTile.hlsl"

// Explicit 2D main-Atlas contract. The caller owns the final source UV and
// sampler declaration. The same helper works in fixed and generated targets.
#define WXPB_SAMPLE_MAIN_ATLAS(page, pageSampler, sourceUV) \
    WXPBSampleCustomMainAtlas(TEXTURE2D_ARGS(page, pageSampler), WXPB_PROP_ATLAS_SAMPLING, sourceUV)

// Packed tiles own the padded edge. Dedicated pages keep native filtering/mips.
float4 WXPBSampleCustomMainAtlas(TEXTURE2D_PARAM(page, pageSampler), float4 sampling, float2 sourceUV)
{
#if defined(WXPB_PARTICLE_ATLAS) && defined(WXPB_PACKED_ATLAS)
    WXPBAtlasTile tile;
    tile.pixels = WXPB_PROP_ATLAS_PIXELS;
    tile.sampling = sampling;
    return WXPBSampleTile(TEXTURE2D_ARGS(page, pageSampler), tile, WXPB_PROP_ATLAS_SIZE.xy, sourceUV);
#else
    return SAMPLE_TEXTURE2D(page, pageSampler, sourceUV);
#endif
}

// Only adapters declaring Particle UV may call this bridge. Capture omitted the
// material ST before the ordinary Atlas remap, so its inverse returns raw UV/TSA.
// No ST inversion, alternate slot address or additional payload is involved.
#if !defined(WXPB_MESH_SLOT_RANGE)
bool WXPBReconstructParticleUvSurfaceVertex(float3 topology, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 particleUV, out half4 color,
    out WXPBPayloadAddress address)
{
    return WXPBReconstructUrpSurfaceVertex(topology, positionOS, normalOS, tangentOS,
        particleUV, color, address);
}
#endif

// Preserve the existing draw role: instance ID for Mesh, topology.z for Billboard.
// Both successful branches return the address used by the same CustomData reader.
bool WXPBReconstructParticleUvSurfaceVertex(WXPBSurfaceAttributes input, out float3 positionOS,
    out float3 normalOS, out float4 tangentOS, out float2 particleUV, out half4 color,
    out WXPBPayloadAddress address)
{
    positionOS = 0; normalOS = float3(0,0,1); tangentOS = float4(1,0,0,1);
    particleUV = 0; color = 0; address.frame = -1; address.slot = -1;
    bool visible = false;
    #if defined(WXPB_MESH_SLOT_RANGE)
        visible = WXPBReconstructUrpMeshVertex(input, positionOS, normalOS, tangentOS, particleUV, color, address);
    #else
    #if defined(WXPB_URP_MESH_INPUT)
        if (WXPB_PROP_VTF_PARAMS.x > .5)
            visible = WXPBReconstructUrpMeshVertex(input, positionOS, normalOS, tangentOS, particleUV, color, address);
        else
    #endif
            visible = WXPBReconstructUrpSurfaceVertex(input.topology, positionOS, normalOS,
        tangentOS, particleUV, color, address);
    #endif
    return visible;
}

// The node clock already owns speed, pause, seek and loop. Snapshot addressing
// remains address.frame from the geometry bridge, never derived from seconds here.
float WXPBPlaybackLocalSeconds() { return WXPB_PROP_TIME_PARAM.x; }
#endif
