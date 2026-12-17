// Bake-only conversion from Unity's active platform normal packing to linear RGB.
Shader "Hidden/ParticleBaker/UnpackAtlasNormal"
{
    Properties { _MainTex("Normal", 2D) = "bump" {} }
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            Texture2D _MainTex;
            SamplerState sampler_MainTex;
            struct VertexInput { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(VertexInput input)
            {
                Varyings output;
                output.positionCS = UnityObjectToClipPos(input.positionOS);
                output.uv = input.uv;
                return output;
            }
            half4 frag(Varyings input) : SV_Target
            {
                half4 packedNormal = _MainTex.SampleLevel(sampler_MainTex, input.uv, 0);
                return half4(UnpackNormal(packedNormal) * 0.5h + 0.5h, 1);
            }
            ENDHLSL
        }
    }
}
