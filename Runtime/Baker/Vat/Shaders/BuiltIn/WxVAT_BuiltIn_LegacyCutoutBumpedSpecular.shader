// BEGIN WXGB VAT FALLBACK
// Pre-adapted Unity Built-in Legacy/Mobile Shader for WxGame VAT / GPU Skinning.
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

Shader "Hidden/WxVAT/BuiltIn/LegacyCutoutBumpedSpecular"
{
    Properties
    {
        _Color ("Main Color", Color) = (1,1,1,1)
        _MainTex ("Base (RGB)", 2D) = "white" {}
        _SpecColor ("Specular Color", Color) = (0.5, 0.5, 0.5, 1)
        _Shininess ("Shininess", Range (0.01, 1)) = 0.078125
        _BumpMap ("Normalmap", 2D) = "bump" {}
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0.5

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

    SubShader
    {
        Tags { "Queue"="AlphaTest" "IgnoreProjector"="True" "RenderType"="TransparentCutout" }
        LOD 200

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma instancing_options forcemaxcount:32
            #pragma shader_feature_local _ WXGB_SKINNING_DATA WXGB_SKINNING_POS_ROT
            #pragma shader_feature_local _ WXGB_PACKED_POSITION_DELTA10
            #pragma shader_feature_local _ WXGB_CROSS_FADE
            #pragma shader_feature_local _ WXGB_LAYER_MASK
            #pragma shader_feature_local _ WXGB_PRECOMPUTED_FRAMES
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma vertex WxVatLegacyVert
            #pragma fragment WxVatLegacyFrag
            #define WXVAT_LEGACY_FWD_BASE 1
            #define WXVAT_LEGACY_SPECULAR 1
            #define WXVAT_LEGACY_BUMP 1
            #define WXVAT_LEGACY_CUTOUT 1
            #include "WxVATBuiltInLegacyCommon.cginc"
            ENDCG
        }

        Pass
        {
            Name "FORWARD_DELTA"
            Tags { "LightMode" = "ForwardAdd" }
            ZWrite Off
            Blend One One

            CGPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma instancing_options forcemaxcount:32
            #pragma shader_feature_local _ WXGB_SKINNING_DATA WXGB_SKINNING_POS_ROT
            #pragma shader_feature_local _ WXGB_PACKED_POSITION_DELTA10
            #pragma shader_feature_local _ WXGB_CROSS_FADE
            #pragma shader_feature_local _ WXGB_LAYER_MASK
            #pragma shader_feature_local _ WXGB_PRECOMPUTED_FRAMES
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile_fog
            #pragma vertex WxVatLegacyVert
            #pragma fragment WxVatLegacyFrag
            #define WXVAT_LEGACY_SPECULAR 1
            #define WXVAT_LEGACY_BUMP 1
            #define WXVAT_LEGACY_CUTOUT 1
            #include "WxVATBuiltInLegacyCommon.cginc"
            ENDCG
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma instancing_options forcemaxcount:32
            #pragma shader_feature_local _ WXGB_SKINNING_DATA WXGB_SKINNING_POS_ROT
            #pragma shader_feature_local _ WXGB_PACKED_POSITION_DELTA10
            #pragma shader_feature_local _ WXGB_CROSS_FADE
            #pragma shader_feature_local _ WXGB_LAYER_MASK
            #pragma shader_feature_local _ WXGB_PRECOMPUTED_FRAMES
            #pragma multi_compile_shadowcaster
            #pragma vertex WxVatLegacyShadowVert
            #pragma fragment WxVatLegacyShadowFrag
            #define WXVAT_LEGACY_SPECULAR 1
            #define WXVAT_LEGACY_BUMP 1
            #define WXVAT_LEGACY_CUTOUT 1
            #include "WxVATBuiltInLegacyCommon.cginc"
            ENDCG
        }
    }

    FallBack Off
}
// END WXGB VAT FALLBACK
