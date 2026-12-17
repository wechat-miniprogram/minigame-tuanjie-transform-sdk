#ifndef WXVAT_BUILTIN_STANDARD_COMMON_INCLUDED
#define WXVAT_BUILTIN_STANDARD_COMMON_INCLUDED

#include "../Includes/VertexAnimation.hlsl"

#if defined(UNITY_STANDARD_CORE_FORWARD_INCLUDED)
    #if UNITY_STANDARD_SIMPLE
        VertexOutputBaseSimple vertBaseWxgb(VertexInput v, uint wxgbVertexId : SV_VertexID)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            float3 posOS = v.vertex.xyz;
            float3 normalOS = v.normal;
        #ifdef _TANGENT_TO_WORLD
            float4 tangentOS = v.tangent;
        #else
            float4 tangentOS = float4(1.0, 0.0, 0.0, 1.0);
        #endif
            WXGBApplyVertexAnimation(wxgbVertexId, posOS, normalOS, tangentOS);
            v.vertex.xyz = posOS;
            v.normal = normalOS;
        #ifdef _TANGENT_TO_WORLD
            v.tangent = tangentOS;
        #endif
            return vertBase(v);
        }

        VertexOutputForwardAddSimple vertAddWxgb(VertexInput v, uint wxgbVertexId : SV_VertexID)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            float3 posOS = v.vertex.xyz;
            float3 normalOS = v.normal;
        #ifdef _TANGENT_TO_WORLD
            float4 tangentOS = v.tangent;
        #else
            float4 tangentOS = float4(1.0, 0.0, 0.0, 1.0);
        #endif
            WXGBApplyVertexAnimation(wxgbVertexId, posOS, normalOS, tangentOS);
            v.vertex.xyz = posOS;
            v.normal = normalOS;
        #ifdef _TANGENT_TO_WORLD
            v.tangent = tangentOS;
        #endif
            return vertAdd(v);
        }
    #else
        VertexOutputForwardBase vertBaseWxgb(VertexInput v, uint wxgbVertexId : SV_VertexID)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            float3 posOS = v.vertex.xyz;
            float3 normalOS = v.normal;
        #ifdef _TANGENT_TO_WORLD
            float4 tangentOS = v.tangent;
        #else
            float4 tangentOS = float4(1.0, 0.0, 0.0, 1.0);
        #endif
            WXGBApplyVertexAnimation(wxgbVertexId, posOS, normalOS, tangentOS);
            v.vertex.xyz = posOS;
            v.normal = normalOS;
        #ifdef _TANGENT_TO_WORLD
            v.tangent = tangentOS;
        #endif
            return vertBase(v);
        }

        VertexOutputForwardAdd vertAddWxgb(VertexInput v, uint wxgbVertexId : SV_VertexID)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            float3 posOS = v.vertex.xyz;
            float3 normalOS = v.normal;
        #ifdef _TANGENT_TO_WORLD
            float4 tangentOS = v.tangent;
        #else
            float4 tangentOS = float4(1.0, 0.0, 0.0, 1.0);
        #endif
            WXGBApplyVertexAnimation(wxgbVertexId, posOS, normalOS, tangentOS);
            v.vertex.xyz = posOS;
            v.normal = normalOS;
        #ifdef _TANGENT_TO_WORLD
            v.tangent = tangentOS;
        #endif
            return vertAdd(v);
        }
    #endif
#elif defined(UNITY_STANDARD_CORE_INCLUDED)
    VertexOutputDeferred vertDeferredWxgb(VertexInput v, uint wxgbVertexId : SV_VertexID)
    {
        UNITY_SETUP_INSTANCE_ID(v);
        float3 posOS = v.vertex.xyz;
        float3 normalOS = v.normal;
    #ifdef _TANGENT_TO_WORLD
        float4 tangentOS = v.tangent;
    #else
        float4 tangentOS = float4(1.0, 0.0, 0.0, 1.0);
    #endif
        WXGBApplyVertexAnimation(wxgbVertexId, posOS, normalOS, tangentOS);
        v.vertex.xyz = posOS;
        v.normal = normalOS;
    #ifdef _TANGENT_TO_WORLD
        v.tangent = tangentOS;
    #endif
        return vertDeferred(v);
    }
#elif defined(UNITY_STANDARD_SHADOW_INCLUDED)
    void vertShadowCasterWxgb(
        VertexInput v,
        uint wxgbVertexId : SV_VertexID,
        out VertexOutput output
        #ifdef UNITY_STANDARD_USE_SHADOW_OUTPUT_STRUCT
        , out VertexOutputShadowCaster o
        #endif
        #ifdef UNITY_STANDARD_USE_STEREO_SHADOW_OUTPUT_STRUCT
        , out VertexOutputStereoShadowCaster os
        #endif
    )
    {
        UNITY_SETUP_INSTANCE_ID(v);
        float3 posOS = v.vertex.xyz;
        float3 normalOS = v.normal;
    #if defined(UNITY_STANDARD_USE_SHADOW_UVS) && defined(_PARALLAXMAP)
        float4 tangentOS = v.tangent;
    #else
        float4 tangentOS = float4(1.0, 0.0, 0.0, 1.0);
    #endif
        WXGBApplyVertexAnimation(wxgbVertexId, posOS, normalOS, tangentOS);
        v.vertex.xyz = posOS;
        v.normal = normalOS;
    #if defined(UNITY_STANDARD_USE_SHADOW_UVS) && defined(_PARALLAXMAP)
        v.tangent = tangentOS;
    #endif
        vertShadowCaster(
            v,
            output
            #ifdef UNITY_STANDARD_USE_SHADOW_OUTPUT_STRUCT
            , o
            #endif
            #ifdef UNITY_STANDARD_USE_STEREO_SHADOW_OUTPUT_STRUCT
            , os
            #endif
        );
    }
#endif

#endif // WXVAT_BUILTIN_STANDARD_COMMON_INCLUDED
