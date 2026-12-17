Shader "Legacy Shaders/Particles/_Baked_Multiply (Double)"
{
    Properties
    {
        [HideInInspector] _WXPBScaleBias("Baked Data Decode", Vector) = (0,1,0,0) // WXPB-GENERATED:ScaleBias:0
        [HideInInspector] _WXPBAtlasPixels("Source Atlas Pixels", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasPixels:0
        [HideInInspector] _WXPBAtlasSampling("Source Atlas Sampling", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasSampling:0
        [HideInInspector] _WXPBAtlasSize("Logical Atlas Size", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasSize:0
        [HideInInspector] _WXPBAtlasLod("Source Atlas LOD", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasLod:0
        // Baker extension: per-frame particle state texture. The Built-in
        // source shader has no equivalent property; Bake saves the reference
        // from ParticlePayloadDescriptor.payload into the generated material.
        [HideInInspector] _payload("Particle Payload", 2DArray) = "black" {} // WXPB-GENERATED:Payload:0

        // Source _MainTex is replaced by the generation-local Atlas texture.
        [HideInInspector] _MainTex ("Main Atlas", 2D) = "white" {}

        // Baker extension: optional runtime noise input. It is only read
        // when the Playback material enables NOISE_ON; otherwise unused.
        _NoiseTex("Noise Texture", 2D) = "white" {} // WXPB-GENERATED:NoiseTex:0
        _NoiseStrength("Noise Strength", Range(0, 1)) = 0.0 // WXPB-GENERATED:NoiseStrength:0

        // Shared material ABI only; the source Multiply (Double) equation
        // does not consume _TintColor.
        [HideInInspector] _TintColor ("Legacy Particle Tint", Color) = (0.5, 0.5, 0.5, 0.5)

        // Baker compatibility property for the shared material ABI. The
        // dedicated Multiply (Double) path does not consume _BaseColor; URP
        // material variants use it in their own baked Shader.
        [HideInInspector] _BaseColor ("URP Particle Base Color", Color) = (1, 1, 1, 1)

        // Source _InvFade. It is consumed only by SOFTPARTICLES_ON.
        _InvFade ("Soft Particles Factor", Range(0.01, 3.0)) = 1.0

        // Baker compatibility metadata. The dedicated Multiply (Double) Shader
        // does not branch on this value because its source fragment formula
        // is fixed; Playback still sets it for the shared material ABI.
        [HideInInspector] _MaterialProfile ("Material Profile", Float) = 0

        // Playback writes these values from BakeMaterialDescriptor.RenderState.
        // Defaults mirror the Built-in Multiply (Double) source:
        // Blend DstColor SrcColor, ZWrite Off, Cull Off, ColorMask RGB.
        [HideInInspector] [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 2
        [HideInInspector] [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 3
        [HideInInspector] [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlendAlpha ("Src Blend Alpha", Float) = 2
        [HideInInspector] [Enum(UnityEngine.Rendering.BlendMode)] _DstBlendAlpha ("Dst Blend Alpha", Float) = 3
        [HideInInspector] [Enum(UnityEngine.Rendering.BlendOp)] _BlendOp ("Blend Op", Float) = 0
        [HideInInspector] [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        [HideInInspector] [Enum(UnityEngine.Rendering.ColorWriteMask)] _ColorMask ("Color Mask", Float) = 14
        [HideInInspector] [Toggle] _ZWrite ("Z Write", Float) = 0
    }

    SubShader
    {
        HLSLINCLUDE
        #define WXPB_USE_PLAYBACK_CBUFFER 1
        ENDHLSL

        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "DisableBatching" = "True"
        }

        BlendOp [_BlendOp]
        Blend [_SrcBlend] [_DstBlend], [_SrcBlendAlpha] [_DstBlendAlpha]
        ZWrite [_ZWrite]
        Cull [_Cull]
        ColorMask [_ColorMask]
        Lighting Off

        Pass
        {
            Name "BakedParticle"

            // Step S-06 修复: CGPROGRAM → HLSLPROGRAM，兼容 URP SRP Batcher
            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #include "../../Includes/WXPBShaderProperties.generated.hlsl"
            #pragma vertex vert
            #pragma shader_feature_local _ WXPB_PACKED_ATLAS
            #pragma fragment frag
            #pragma target 3.5
            #pragma shader_feature_local _ SOFTPARTICLES_ON
            #pragma multi_compile_fog

            // Optional color extension. Strict Bake disables it in the saved material;
            // playback never rewrites the keyword or re-simulates Shuriken Noise.
            #pragma shader_feature_local _ NOISE_ON

            #include "../../Includes/BakedBuiltinCommon.hlsl"
            #include "../../Includes/BakedParticleData.hlsl"
            #include "../../Includes/BakedBillboardAlignment.hlsl"

            // ============================================================
            // Textures (在 CBUFFER 外声明，符合 URP 规范)
            // ============================================================
            WXPB_DECLARE_PAYLOAD_SAMPLER;

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            #include "../../Includes/BakedNoise.hlsl"

            // ============================================================
            // Step S-06 修复: 所有 per-material 属性移入 CBUFFER_START(UnityPerMaterial)
            // 这是 SRP Batcher 兼容的必要条件
            // ============================================================
            CBUFFER_START(UnityPerMaterial)
                // Baker: x=duration, y=totalFrames, z=sampleRate.
                // w=loop is written for the common ABI but is not consumed
                // here; loop/clamp is handled by BakedParticlePlayback.C#.
#if !defined(WXPB_USE_PLAYBACK_CBUFFER) || !WXPB_USE_PLAYBACK_CBUFFER
                WXPB_DECLARE_META;

                // Baker: x=currentTime, z=noiseTime. y=speed is written for
                // the common ABI but this Shader derives the frame only from
                // currentTime and sampleRate, so y is intentionally unused.
                WXPB_DECLARE_TIME_PARAM; // x=time, y=speed, z=noiseTime, w=snapshotFrame

                // Baker: source NodeLocal/PrefabRootLocal particle positions
                // are transformed here. This does not exist in the source
                // Particle Alpha Blend shader.
                WXPB_DECLARE_OBJECT_TO_WORLD;
                WXPB_DECLARE_WORLD_REFERENCE_OBJECT_TO_WORLD;

                // Baker: camera-dependent Billboard reconstruction inputs.
                // These replace the source particle vertex orientation.
                WXPB_DECLARE_CAMERA_RIGHT;
                WXPB_DECLARE_CAMERA_UP;
                WXPB_DECLARE_CAMERA_POS;
#endif

                // Baker: RGBA32 fallback decode. RGBAHalf uses x=0 and leaves
                // this path inactive; the fallback values are not source
                // material parameters.
                WXPB_DECLARE_SCALE_BIAS;

                // Baker: x=batch global slot base, y=batch slot count.
                // These replace source ParticleSystem vertex-instance data.
#if !defined(WXPB_USE_PLAYBACK_CBUFFER) || !WXPB_USE_PLAYBACK_CBUFFER
                WXPB_DECLARE_BATCH_PARAMS;
                WXPB_DECLARE_PARTICLE_ORDER_PARAMS;
#endif

                // Shared material ABI only; source Multiply (Double) does not
                // consume this property in its fragment equation.
                float4 _TintColor;

                // Baker shared-material ABI only. Not consumed by this
                // dedicated Multiply (Double) fragment path.
                float4 _BaseColor;

                // Source texture transform slot. Playback sets identity
                // because Row 3 already contains source transform + Atlas remap.
                float4 _MainTex_ST;

                // Baker shared-material ABI only. Not consumed by this
                // dedicated Multiply (Double) fragment path.
                float4 _MaterialProfile;

                // Source soft-particle parameter; consumed only by the
                // SOFTPARTICLES_ON variant.
                float _InvFade;

                // Baker extension; consumed only by NOISE_ON.
                WXPB_DECLARE_NOISE_STRENGTH;

                // CBUFFER alignment padding. Intentionally unused by both
                // the source semantics and the Playback Shader logic.
                float3 _Padding;
                WXPB_DECLARE_ATLAS_PIXELS;
                WXPB_DECLARE_ATLAS_SAMPLING;
                WXPB_DECLARE_ATLAS_SIZE;
                WXPB_DECLARE_ATLAS_LOD;
                float4 _MainTex_TexelSize;
            CBUFFER_END
            #include "../../Includes/BakedAtlasSampling.hlsl"
            #if defined(WXPB_PARTICLE_ORDER)
                #include "../../Includes/BakedParticleExecutionOrder.hlsl"
            #endif

            // ============================================================
            // Structs
            // ============================================================
            struct appdata
            {
                // Float32x3 InputLayout:
                // xy = quad corner(-0.5..0.5), z = batch-local slot index.
                float3 topology : POSITION;
            };

            struct v2f
            {
                float4 pos      : SV_POSITION;
                nointerpolation half4 color : COLOR;
                float2 uv       : TEXCOORD0;
                float4 projPos  : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            // ============================================================
            // Helpers
            // ============================================================

            /// <summary>
            /// Step S-05 修复: 改用 LOAD_TEXTURE2D (texelFetch) 整数坐标采样
            /// 避免 iOS 13 Safari tex2Dlod + highp 崩溃，以及 Mali 精度误差
            /// </summary>
            float4 SamplePayload(WXPBPayloadAddress address, int row)
            {
                float4 s = WXPBLoadPayloadField(
                    WXPB_PROP_PAYLOAD, address, row);

                // Baker extension: only RGBA32 fallback uses this decode.
                // RGBAHalf production data returns the stored float directly.
                if (WXPB_PROP_SCALE_BIAS.x > 0.5)
                    s = s * WXPB_PROP_SCALE_BIAS.y + WXPB_PROP_SCALE_BIAS.z;
                return s;
            }

            // ============================================================
            // Vertex Shader
            // ============================================================
            v2f vert(appdata v)
            {
                // Baker extension: initialize all outputs because invalid
                // and invisible slots return early.
                v2f o = (v2f)0;

                // Baker extension: POSITION.z is a batch-local slot index;
                // the source shader receives a normal particle vertex instead.
                int localSlotIndex = (int)round(v.topology.z);
                int batchSlotCount = (int)round(WXPB_PROP_BATCH_PARAMS.y);
                if (localSlotIndex < 0 || localSlotIndex >= batchSlotCount)
                {
                    o.pos = float4(0, 0, -1, 0);
                    o.color = float4(0, 0, 0, 0);
                    o.uv = float2(0, 0);
                    return o;
                }

                float2 corner = v.topology.xy;

                // Baker extension: Playback supplies time; the shader selects
                // one complete SnapshotDirect frame without interpolation.
                int frameFloor = WXPBResolveBakedSnapshotFrameIndex(
                    WXPB_PROP_TIME_PARAM.w,
                    WXPB_PROP_META.y);
                #if defined(WXPB_PARTICLE_ORDER)
                    int slotIndex = WXPBResolveOrderSlot(
                        localSlotIndex, frameFloor, WXPB_PROP_BATCH_PARAMS,
                        WXPB_PROP_PARTICLE_ORDER_PARAMS);
                #else
                    int slotIndex = (int)round(WXPB_PROP_BATCH_PARAMS.x) + localSlotIndex;
                #endif
                if (slotIndex < 0)
                {
                    o.pos = float4(0, 0, 0, 0);
                    o.color = float4(0, 0, 0, 0);
                    o.uv = float2(0, 0);
                    return o;
                }
                WXPBPayloadAddress particleAddress;
                if (!WXPBResolvePayloadAddress(
                        frameFloor, slotIndex, particleAddress))
                {
                    o.pos = float4(0, 0, 0, 0);
                    o.color = float4(0, 0, 0, 0);
                    o.uv = float2(0, 0);
                    return o;
                }

                // Reject inactive slots before loading geometry/surface fields.
                float4 positionFlags = SamplePayload(particleAddress, WXPB_BAKED_ROW_POSITION_FLAGS);
                UNITY_BRANCH if (!WXPBIsVisibleParticlePayload(positionFlags))
                {
                    o.pos = float4(0, 0, -1, 0);
                    o.color = float4(0, 0, 0, 0);
                    o.uv = float2(0, 0);
                    return o;
                }

                float4 frameOrAxis = 0;
                UNITY_BRANCH if (WXPBUsesQuadFrameOrAxis(positionFlags))
                    frameOrAxis = SamplePayload(particleAddress, WXPB_BAKED_ROW_FRAME_OR_AXIS);

                WXPBDecodedParticlePayload particleData = WXPBDecodeParticlePayload(
                    positionFlags,
                    SamplePayload(
                        particleAddress,
                        WXPB_BAKED_ROW_SIZE_MODE_PARAMETERS),
                    SamplePayload(
                        particleAddress,
                        WXPB_BAKED_ROW_ROTATION),
                    SamplePayload(
                        particleAddress,
                        WXPB_BAKED_ROW_UV_RECT),
                    SamplePayload(
                        particleAddress,
                        WXPB_BAKED_ROW_COLOR),
                    SamplePayload(
                        particleAddress,
                        WXPB_BAKED_ROW_MOTION_ROLL),
                    SamplePayload(
                        particleAddress,
                        WXPB_BAKED_ROW_PIVOT),
                    frameOrAxis);

                int flags = particleData.flags;
                float3 position = particleData.position;
                float2 particleSize = particleData.size;
                int renderMode = particleData.renderMode;
                int renderAlignment = particleData.renderAlignment;
                float velocityScale = particleData.pathValue;


                float4 uvRect = particleData.uvRect;
                half4 particleColor = half4(particleData.color);
                float3 sampleVelocity = particleData.velocity;
                float lengthScale = particleData.lengthScale;
                float allowRoll = particleData.allowCameraRoll;
                float3 rendererPivot = particleData.pivot;

                // Baker extension: reconstruct Billboard-family geometry.
                // The source Shader used UnityObjectToClipPos on a source
                // particle vertex; this path rebuilds world position from
                // baked state and Playback camera/transform parameters.
                float4x4 objectToWorld = WXPB_PROP_RUNTIME_OBJECT_TO_WORLD;
                float3 worldPos = mul(objectToWorld, float4(position, 1.0)).xyz;

                float sinA;
                float cosA;
                WXPBDecodeParticlePayloadRoll(
                    particleData.rotation,
                    sinA,
                    cosA);

                float3 camRight = WXPB_PROP_CAMERA_RIGHT.xyz;
                float3 camUp = WXPB_PROP_CAMERA_UP.xyz;
                float3 right, up;

                // Renderer 端参数直接使用编码值，无回退
                bool allowCameraRoll = (allowRoll > 0.0);

                // Stretch geometry is resolved below by the shared head/tail rule.
                if (renderMode == WXPB_RENDER_MODE_STRETCH)
                {
                    right = allowCameraRoll ? (camRight * cosA - camUp * sinA) : camRight;
                    up = allowCameraRoll ? (camRight * sinA + camUp * cosA) : camUp;
                }
                // HorizontalBillboard: 粒子面朝上（平行于水平面）
                else if (renderMode == WXPB_RENDER_MODE_HORIZONTAL_BILLBOARD)
                {
                    WXPBResolveHorizontalBasis(renderAlignment, objectToWorld, sinA, cosA, right, up);
                }
                // VerticalBillboard: 相机水平轴、粒子 roll 与对角线尺寸
                else if (renderMode == WXPB_RENDER_MODE_VERTICAL_BILLBOARD)
                {
                    WXPBResolveVerticalBasis(camRight, sinA, cosA, right, up);
                }
                // Billboard (renderMode == WXPB_RENDER_MODE_BILLBOARD): decode the exact alignment
                // stored in Row 2 flags through the shared reconstruction SSOT.
                else
                {
                    WXPBResolveBillboardAlignmentBasis(
                        renderAlignment,
                        particleData.rotation,
                        particleData.sourceTotalVelocity,
                        particleData.sourceEulerDegrees,
                        particleData.sourceToNodeRotation,
                        worldPos,
                        camRight,
                        camUp,
                        WXPB_PROP_CAMERA_POS.xyz,
                        objectToWorld,
                        allowCameraRoll,
                        sinA,
                        cosA,
                        right,
                        up);
                }

                worldPos += WXPBResolveBillboardOffset(renderMode, renderAlignment, corner, particleSize,
                    right, up, rendererPivot, mul((float3x3)objectToWorld, sampleVelocity),
                    lengthScale, velocityScale, worldPos, WXPB_PROP_CAMERA_POS.xyz, camRight, camUp,
                    mul((float3x3)objectToWorld, particleData.nativeStretchAxis), particleData.hasNativeStretchAxis);

                // Baker extension: use URP's global VP matrix. _VPMatrix is
                // intentionally absent because Playback no longer uploads it.
                o.pos = mul(UNITY_MATRIX_VP, float4(worldPos, 1.0));
#if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                o.fogFactor = ComputeFogFactor(o.pos.z);
#else
                o.fogFactor = 0.0;
#endif
                o.projPos = ComputeScreenPos(o.pos);
                o.projPos.z = -TransformWorldToView(worldPos).z;
                o.color = particleColor;

                float2 cornerUV = corner + 0.5;
                float2 sourceUV =
                    cornerUV * _MainTex_ST.xy + _MainTex_ST.zw;
                o.uv = uvRect.xy + sourceUV * uvRect.zw;

                return o;
            }

            // ============================================================
            // Fragment Shader
            // ============================================================
            half4 frag(v2f i) : SV_Target
            {
                half4 texColor = WXPBSampleAtlas(i.uv);
                half4 particleColor = half4(i.color);

#ifdef SOFTPARTICLES_ON
                float sceneDepth = LinearEyeDepth(
                    SampleSceneDepth(i.projPos.xy / i.projPos.w));
                float softFade = saturate(
                    _InvFade * (sceneDepth - i.projPos.z));
                particleColor.a *= softFade;
#endif

                // Built-in Multiply (Double):
                //   rgb = texture.rgb * particleColor.rgb * 2;
                //   a   = texture.a * particleColor.a;
                //   col = lerp(0.5, col, col.a);
                half4 col;
                col.rgb = texColor.rgb * particleColor.rgb * 2.0h;
                col.a = texColor.a * particleColor.a;
                col = lerp(half4(0.5h, 0.5h, 0.5h, 0.5h), col, col.a);

                // Baker extension only: optional noise modifies the baked
                // result after the source Multiply (Double) color equation.
                col.rgb = WXPBApplyNoiseOverlay(col.rgb, i.uv, WXPB_PROP_TIME_PARAM.z, WXPB_PROP_NOISE_STRENGTH);

#if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                col.rgb = MixFogColor(
                    col.rgb,
                    half3(0.5h, 0.5h, 0.5h),
                    i.fogFactor);
#endif

                return col;
            }
            ENDHLSL
        }
    }

    FallBack Off
    CustomEditor "ParticleBaker.Editor.BakedParticleShaderGUI"
}
