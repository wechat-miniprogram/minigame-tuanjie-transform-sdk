#ifndef WXVAT_BUILTIN_LEGACY_COMMON_INCLUDED
#define WXVAT_BUILTIN_LEGACY_COMMON_INCLUDED

#include "UnityCG.cginc"
#include "Lighting.cginc"
#include "AutoLight.cginc"
#include "../Includes/VertexAnimation.hlsl"

sampler2D _MainTex;
float4 _MainTex_ST;
fixed4 _Color;

#if defined(WXVAT_LEGACY_BUMP)
sampler2D _BumpMap;
float4 _BumpMap_ST;
#endif

#if defined(WXVAT_LEGACY_SPECULAR)
half _Shininess;
#endif

#if defined(WXVAT_LEGACY_CUTOUT)
fixed _Cutoff;
#endif

struct WxVatLegacyAppdata
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
#if defined(WXVAT_LEGACY_BUMP)
    float4 tangent : TANGENT;
#endif
    float2 uv : TEXCOORD0;
    uint wxgbVertexId : SV_VertexID;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct WxVatLegacyV2f
{
    float4 pos : SV_POSITION;
    float2 uv : TEXCOORD0;
#if defined(WXVAT_LEGACY_BUMP)
    float2 uvBump : TEXCOORD1;
    float4 tspace0 : TEXCOORD2;
    float4 tspace1 : TEXCOORD3;
    float4 tspace2 : TEXCOORD4;
#else
    float3 worldNormal : TEXCOORD1;
    float3 worldPos : TEXCOORD2;
#endif
    UNITY_SHADOW_COORDS(5)
    UNITY_FOG_COORDS(6)
#if defined(WXVAT_LEGACY_FWD_BASE) && !defined(LIGHTMAP_ON)
    fixed3 sh : TEXCOORD7;
#endif
    UNITY_VERTEX_OUTPUT_STEREO
};

WxVatLegacyV2f WxVatLegacyVert(WxVatLegacyAppdata v)
{
    WxVatLegacyV2f o;
    UNITY_INITIALIZE_OUTPUT(WxVatLegacyV2f, o);
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

#if defined(WXVAT_LEGACY_BUMP)
    float4 tangentOS = v.tangent;
#else
    float4 tangentOS = float4(1.0, 0.0, 0.0, 1.0);
#endif
    WXGBApplyVertexAnimation(v.wxgbVertexId, v.vertex.xyz, v.normal, tangentOS);
#if defined(WXVAT_LEGACY_BUMP)
    v.tangent = tangentOS;
#endif

    o.pos = UnityObjectToClipPos(v.vertex);
    o.uv = TRANSFORM_TEX(v.uv, _MainTex);
    float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
    float3 worldNormal = UnityObjectToWorldNormal(v.normal);

#if defined(WXVAT_LEGACY_BUMP)
    o.uvBump = TRANSFORM_TEX(v.uv, _BumpMap);
    float3 worldTangent = UnityObjectToWorldDir(v.tangent.xyz);
    float tangentSign = v.tangent.w * unity_WorldTransformParams.w;
    float3 worldBitangent = cross(worldNormal, worldTangent) * tangentSign;
    o.tspace0 = float4(worldTangent.x, worldBitangent.x, worldNormal.x, worldPos.x);
    o.tspace1 = float4(worldTangent.y, worldBitangent.y, worldNormal.y, worldPos.y);
    o.tspace2 = float4(worldTangent.z, worldBitangent.z, worldNormal.z, worldPos.z);
#else
    o.worldNormal = worldNormal;
    o.worldPos = worldPos;
#endif

#if defined(WXVAT_LEGACY_FWD_BASE) && !defined(LIGHTMAP_ON)
    o.sh = ShadeSH9(float4(worldNormal, 1.0));
#endif

    UNITY_TRANSFER_SHADOW(o, v.uv);
    UNITY_TRANSFER_FOG(o, o.pos);
    return o;
}

fixed4 WxVatLegacyFrag(WxVatLegacyV2f i) : SV_Target
{
    fixed4 tex = tex2D(_MainTex, i.uv);
    fixed4 albedo = tex * _Color;

#if defined(WXVAT_LEGACY_CUTOUT)
    clip(albedo.a - _Cutoff);
#endif

#if defined(WXVAT_LEGACY_BUMP)
    float3 tangentNormal = UnpackNormal(tex2D(_BumpMap, i.uvBump));
    float3 worldNormal = normalize(float3(
        dot(i.tspace0.xyz, tangentNormal),
        dot(i.tspace1.xyz, tangentNormal),
        dot(i.tspace2.xyz, tangentNormal)));
    float3 worldPos = float3(i.tspace0.w, i.tspace1.w, i.tspace2.w);
#else
    float3 worldNormal = normalize(i.worldNormal);
    float3 worldPos = i.worldPos;
#endif

    float3 lightDir = normalize(UnityWorldSpaceLightDir(worldPos));
    UNITY_LIGHT_ATTENUATION(atten, i, worldPos);

    fixed ndotl = max(0.0, dot(worldNormal, lightDir));
    fixed3 color = albedo.rgb * _LightColor0.rgb * (ndotl * atten);

#if defined(WXVAT_LEGACY_SPECULAR)
    float3 viewDir = normalize(UnityWorldSpaceViewDir(worldPos));
    float3 halfDir = normalize(lightDir + viewDir);
    float nh = max(0.0, dot(worldNormal, halfDir));
    float spec = pow(nh, max(1e-4, _Shininess * 128.0)) * tex.a;
    color += _LightColor0.rgb * _SpecColor.rgb * (spec * atten);
#endif

#if defined(WXVAT_LEGACY_FWD_BASE) && !defined(LIGHTMAP_ON)
    color += albedo.rgb * i.sh;
#endif

#if defined(WXVAT_LEGACY_FWD_BASE)
    UNITY_APPLY_FOG(i.fogCoord, color);
#else
    UNITY_APPLY_FOG_COLOR(i.fogCoord, color, fixed4(0, 0, 0, 0));
#endif

#if defined(WXVAT_LEGACY_TRANSPARENT) || defined(WXVAT_LEGACY_CUTOUT)
    return fixed4(color, albedo.a);
#else
    return fixed4(color, 1.0);
#endif
}

struct WxVatLegacyShadowAppdata
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
#if defined(WXVAT_LEGACY_CUTOUT)
    float2 uv : TEXCOORD0;
#endif
    uint wxgbVertexId : SV_VertexID;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct WxVatLegacyShadowV2f
{
    V2F_SHADOW_CASTER;
#if defined(WXVAT_LEGACY_CUTOUT)
    float2 uv : TEXCOORD1;
#endif
};

WxVatLegacyShadowV2f WxVatLegacyShadowVert(WxVatLegacyShadowAppdata v)
{
    WxVatLegacyShadowV2f o;
    UNITY_SETUP_INSTANCE_ID(v);
    float4 tangentOS = float4(1.0, 0.0, 0.0, 1.0);
    WXGBApplyVertexAnimation(v.wxgbVertexId, v.vertex.xyz, v.normal, tangentOS);
    TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
#if defined(WXVAT_LEGACY_CUTOUT)
    o.uv = TRANSFORM_TEX(v.uv, _MainTex);
#endif
    return o;
}

float4 WxVatLegacyShadowFrag(WxVatLegacyShadowV2f i) : SV_Target
{
#if defined(WXVAT_LEGACY_CUTOUT)
    fixed alpha = tex2D(_MainTex, i.uv).a * _Color.a;
    clip(alpha - _Cutoff);
#endif
    SHADOW_CASTER_FRAGMENT(i)
}

#endif // WXVAT_BUILTIN_LEGACY_COMMON_INCLUDED
