// BEGIN WXGB VAT FALLBACK
// Derived from Unity Built-in Shader source (Standard.shader), adapted for WxGame VAT / GPU Skinning.
//
// Copyright (c) 2016 Unity Technologies
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of
// this software and associated documentation files (the "Software"), to deal in
// the Software without restriction, including without limitation the rights to
// use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies
// of the Software, and to permit persons to whom the Software is furnished to do
// so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS
// FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
// COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER
// IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
// CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

Shader "Hidden/WxVAT/BuiltIn/Standard"
{
    Properties
    {
        _Color("Color", Color) = (1,1,1,1)
        _MainTex("Albedo", 2D) = "white" {}

        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        _Glossiness("Smoothness", Range(0.0, 1.0)) = 0.5
        _GlossMapScale("Smoothness Scale", Range(0.0, 1.0)) = 1.0
        [Enum(Metallic Alpha,0,Albedo Alpha,1)] _SmoothnessTextureChannel ("Smoothness texture channel", Float) = 0

        [Gamma] _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _MetallicGlossMap("Metallic", 2D) = "white" {}

        [ToggleOff] _SpecularHighlights("Specular Highlights", Float) = 1.0
        [ToggleOff] _GlossyReflections("Glossy Reflections", Float) = 1.0

        _BumpScale("Scale", Float) = 1.0
        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}

        _Parallax ("Height Scale", Range (0.005, 0.08)) = 0.02
        _ParallaxMap ("Height Map", 2D) = "black" {}

        _OcclusionStrength("Strength", Range(0.0, 1.0)) = 1.0
        _OcclusionMap("Occlusion", 2D) = "white" {}

        _EmissionColor("Color", Color) = (0,0,0)
        _EmissionMap("Emission", 2D) = "white" {}

        _DetailMask("Detail Mask", 2D) = "white" {}

        _DetailAlbedoMap("Detail Albedo x2", 2D) = "grey" {}
        _DetailNormalMapScale("Scale", Float) = 1.0
        [Normal] _DetailNormalMap("Normal Map", 2D) = "bump" {}

        [Enum(UV0,0,UV1,1)] _UVSec ("UV Set for secondary textures", Float) = 0

        // Blending state
        [HideInInspector] _Mode ("__mode", Float) = 0.0
        [HideInInspector] _SrcBlend ("__src", Float) = 1.0
        [HideInInspector] _DstBlend ("__dst", Float) = 0.0
        [HideInInspector] _ZWrite ("__zw", Float) = 1.0

        // BEGIN WXGB VAT FALLBACK properties
        [HideInInspector][NoScaleOffset] _PositionTexture("Vertex Animation Texture", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset] _SkinningTexture("Skinning Texture", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset] _SkinWeightTexture("Skin Weight Texture", 2DArray) = "" {}
        [HideInInspector] _PositionDecodeCenter("Position Decode Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _PositionDecodeExtent("Position Decode Extent", Vector) = (1, 1, 1, 0)
        [HideInInspector] _PositionTextureLayout("Position Texture Layout", Vector) = (1, 1, 1, 1)
        [HideInInspector] _SkinningTextureLayout("Skinning Texture Layout", Vector) = (1, 1, 1, 1)
        [HideInInspector] _SkinWeightTextureLayout("Skin Weight Texture Layout", Vector) = (1, 1, 1, 1)
        [HideInInspector] _SkinningBoneCount("Skinning Bone Count", Float) = 1
        [HideInInspector] _CurrentClipData("Current Clip Data", Vector) = (0, 1, 1, 1)
        [HideInInspector] _NextClipData("Next Clip Data", Vector) = (0, 1, 1, 1)
        [HideInInspector] _PlaybackStartTime("Playback Start Time", Float) = 0
        [HideInInspector] _NextPlaybackStartTime("Next Playback Start Time", Float) = 0
        [HideInInspector] _CrossFadeStartTime("Cross Fade Start Time", Float) = 0
        [HideInInspector] _CrossFadeDuration("Cross Fade Duration", Float) = 0
        // END WXGB VAT FALLBACK properties
    }

    CGINCLUDE
        #define UNITY_SETUP_BRDF_INPUT MetallicSetup
    ENDCG

    SubShader
    {
        Tags { "RenderType"="Opaque" "PerformanceChecks"="False" }
        LOD 300

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode" = "ForwardBase" }

            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]

            CGPROGRAM
            #pragma target 3.5

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _ _ALPHATEST_ON _ALPHABLEND_ON _ALPHAPREMULTIPLY_ON
            #pragma shader_feature_fragment _EMISSION
            #pragma shader_feature_local _METALLICGLOSSMAP
            #pragma shader_feature_local_fragment _DETAIL_MULX2
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local_fragment _GLOSSYREFLECTIONS_OFF
            #pragma shader_feature_local _PARALLAXMAP

            #pragma shader_feature_local _ WXGB_SKINNING_DATA WXGB_SKINNING_POS_ROT
            #pragma shader_feature_local _ WXGB_PACKED_POSITION_DELTA10
            #pragma shader_feature_local _ WXGB_CROSS_FADE
            #pragma shader_feature_local _ WXGB_LAYER_MASK
            #pragma shader_feature_local _ WXGB_PRECOMPUTED_FRAMES

            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options forcemaxcount:32

            #pragma vertex vertBaseWxgb
            #pragma fragment fragBase
            #include "UnityStandardCoreForward.cginc"
            #include "WxVATBuiltInStandardCommon.cginc"

            ENDCG
        }

        Pass
        {
            Name "FORWARD_DELTA"
            Tags { "LightMode" = "ForwardAdd" }
            Blend [_SrcBlend] One
            Fog { Color (0,0,0,0) }
            ZWrite Off
            ZTest LEqual

            CGPROGRAM
            #pragma target 3.5

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _ _ALPHATEST_ON _ALPHABLEND_ON _ALPHAPREMULTIPLY_ON
            #pragma shader_feature_local _METALLICGLOSSMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local_fragment _DETAIL_MULX2
            #pragma shader_feature_local _PARALLAXMAP

            #pragma shader_feature_local _ WXGB_SKINNING_DATA WXGB_SKINNING_POS_ROT
            #pragma shader_feature_local _ WXGB_PACKED_POSITION_DELTA10
            #pragma shader_feature_local _ WXGB_CROSS_FADE
            #pragma shader_feature_local _ WXGB_LAYER_MASK
            #pragma shader_feature_local _ WXGB_PRECOMPUTED_FRAMES

            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options forcemaxcount:32

            #pragma vertex vertAddWxgb
            #pragma fragment fragAdd
            #include "UnityStandardCoreForward.cginc"
            #include "WxVATBuiltInStandardCommon.cginc"

            ENDCG
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On ZTest LEqual

            CGPROGRAM
            #pragma target 3.5

            #pragma shader_feature_local _ _ALPHATEST_ON _ALPHABLEND_ON _ALPHAPREMULTIPLY_ON
            #pragma shader_feature_local _METALLICGLOSSMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local _PARALLAXMAP

            #pragma shader_feature_local _ WXGB_SKINNING_DATA WXGB_SKINNING_POS_ROT
            #pragma shader_feature_local _ WXGB_PACKED_POSITION_DELTA10
            #pragma shader_feature_local _ WXGB_CROSS_FADE
            #pragma shader_feature_local _ WXGB_LAYER_MASK
            #pragma shader_feature_local _ WXGB_PRECOMPUTED_FRAMES

            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #pragma instancing_options forcemaxcount:32

            #pragma vertex vertShadowCasterWxgb
            #pragma fragment fragShadowCaster

            #include "UnityStandardShadow.cginc"
            #include "WxVATBuiltInStandardCommon.cginc"

            ENDCG
        }

        Pass
        {
            Name "DEFERRED"
            Tags { "LightMode" = "Deferred" }

            CGPROGRAM
            #pragma target 3.5
            #pragma exclude_renderers nomrt

            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _ _ALPHATEST_ON _ALPHABLEND_ON _ALPHAPREMULTIPLY_ON
            #pragma shader_feature_fragment _EMISSION
            #pragma shader_feature_local _METALLICGLOSSMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local_fragment _DETAIL_MULX2
            #pragma shader_feature_local _PARALLAXMAP

            #pragma shader_feature_local _ WXGB_SKINNING_DATA WXGB_SKINNING_POS_ROT
            #pragma shader_feature_local _ WXGB_PACKED_POSITION_DELTA10
            #pragma shader_feature_local _ WXGB_CROSS_FADE
            #pragma shader_feature_local _ WXGB_LAYER_MASK
            #pragma shader_feature_local _ WXGB_PRECOMPUTED_FRAMES

            #pragma multi_compile_prepassfinal
            #pragma multi_compile_instancing
            #pragma instancing_options forcemaxcount:32

            #pragma vertex vertDeferredWxgb
            #pragma fragment fragDeferred

            #include "UnityStandardCore.cginc"
            #include "WxVATBuiltInStandardCommon.cginc"

            ENDCG
        }

        Pass
        {
            Name "META"
            Tags { "LightMode"="Meta" }

            Cull Off

            CGPROGRAM
            #pragma vertex vert_meta
            #pragma fragment frag_meta

            #pragma shader_feature_fragment _EMISSION
            #pragma shader_feature_local _METALLICGLOSSMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _DETAIL_MULX2
            #pragma shader_feature EDITOR_VISUALIZATION

            #include "UnityStandardMeta.cginc"
            ENDCG
        }
    }

    FallBack Off
    CustomEditor "StandardShaderGUI"
}
// END WXGB VAT FALLBACK
