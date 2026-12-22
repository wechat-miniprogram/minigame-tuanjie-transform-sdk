// BEGIN WXGB VAT FALLBACK
// Derived from Unity Built-in Shader source (Unlit/Unlit-AlphaTest.shader), adapted for WxGame VAT / GPU Skinning.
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

Shader "Hidden/WxVAT/BuiltIn/UnlitTransparentCutout"
{
    Properties
    {
        _MainTex ("Base (RGB) Trans (A)", 2D) = "white" {}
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
        Tags {"Queue"="AlphaTest" "IgnoreProjector"="True" "RenderType"="TransparentCutout"}
        LOD 100

        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options forcemaxcount:32
            #pragma shader_feature_local _ WXGB_SKINNING_DATA WXGB_SKINNING_POS_ROT
            #pragma shader_feature_local _ WXGB_PACKED_POSITION_DELTA10
            #pragma shader_feature_local _ WXGB_CROSS_FADE
            #pragma shader_feature_local _ WXGB_LAYER_MASK
            #pragma shader_feature_local _ WXGB_PRECOMPUTED_FRAMES

            #include "UnityCG.cginc"
            #include "../Includes/VertexAnimation.hlsl"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float2 texcoord : TEXCOORD0;
                uint wxgbVertexId : SV_VertexID;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 texcoord : TEXCOORD0;
                UNITY_FOG_COORDS(1)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed _Cutoff;

            v2f vert(appdata_t v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 normalOS = float3(0.0, 1.0, 0.0);
                float4 tangentOS = float4(1.0, 0.0, 0.0, 1.0);
                WXGBApplyVertexAnimation(v.wxgbVertexId, v.vertex.xyz, normalOS, tangentOS);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                UNITY_TRANSFER_FOG(o, o.vertex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 col = tex2D(_MainTex, i.texcoord);
                clip(col.a - _Cutoff);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
}
// END WXGB VAT FALLBACK
