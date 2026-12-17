Shader "ParticleBaker/BakedMeshInstanced"
{
    Properties
    {

        [HideInInspector] _WXPBScaleBias("Baked Data Decode", Vector) = (0,1,0,0) // WXPB-GENERATED:ScaleBias:0
        [HideInInspector] _WXPBAtlasPixels("Source Atlas Pixels", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasPixels:0
        [HideInInspector] _WXPBAtlasSampling("Source Atlas Sampling", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasSampling:0
        [HideInInspector] _WXPBAtlasSize("Logical Atlas Size", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasSize:0
        [HideInInspector] _WXPBAtlasLod("Source Atlas LOD", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasLod:0
        [HideInInspector] _MainTex ("Main Atlas", 2D) = "white" {}
        [HideInInspector] [NoScaleOffset] _payload("Particle Payload", 2DArray) = "black" {} // WXPB-GENERATED:Payload:1
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        [HideInInspector] [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [HideInInspector] [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 1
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

        Blend [_SrcBlend] [_DstBlend]
        ZWrite Off
        Cull Back

        Pass
        {
            Name "BakedMeshInstanced"

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #include "Includes/WXPBShaderProperties.generated.hlsl"
            #pragma vertex vert
            #pragma shader_feature_local _ WXPB_PACKED_ATLAS
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing

            #include "Includes/BakedBuiltinCommon.hlsl"
            #include "Includes/BakedParticleData.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            WXPB_DECLARE_PAYLOAD_SAMPLER;
            #include "Includes/BakedParticleExecutionOrder.hlsl"
#if !defined(WXPB_USE_PLAYBACK_CBUFFER) || !WXPB_USE_PLAYBACK_CBUFFER
            WXPB_DECLARE_PARTICLE_ORDER_PARAMS;
#endif

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _BaseColor;
#if !defined(WXPB_USE_PLAYBACK_CBUFFER) || !WXPB_USE_PLAYBACK_CBUFFER
                WXPB_DECLARE_META;
                WXPB_DECLARE_TIME_PARAM;
                WXPB_DECLARE_OBJECT_TO_WORLD;
                WXPB_DECLARE_WORLD_REFERENCE_OBJECT_TO_WORLD;
#endif
                WXPB_DECLARE_SCALE_BIAS;
#if !defined(WXPB_USE_PLAYBACK_CBUFFER) || !WXPB_USE_PLAYBACK_CBUFFER
                WXPB_DECLARE_BATCH_PARAMS;
#endif
                WXPB_DECLARE_VTF_PARAMS;
                #if !defined(WXPB_MESH_SLOT_RANGE)
                    WXPB_DECLARE_MESH_INDEX;
#if !defined(WXPB_USE_PLAYBACK_CBUFFER) || !WXPB_USE_PLAYBACK_CBUFFER
                    WXPB_DECLARE_CAMERA_RIGHT;
                    WXPB_DECLARE_CAMERA_UP;
                    WXPB_DECLARE_CAMERA_FORWARD;
                    WXPB_DECLARE_CAMERA_POS;
#endif
                #endif
                WXPB_DECLARE_ATLAS_PIXELS;
                WXPB_DECLARE_ATLAS_SAMPLING;
                WXPB_DECLARE_ATLAS_SIZE;
                WXPB_DECLARE_ATLAS_LOD;
                float4 _MainTex_TexelSize;
            CBUFFER_END
            #include "Includes/BakedAtlasSampling.hlsl"

            // Only the original instanced fallback consumes these properties.
            #if UNITY_ANY_INSTANCING_ENABLED && !defined(WXPB_MESH_SLOT_RANGE)
            UNITY_INSTANCING_BUFFER_START(ParticleProps)
                WXPB_DECLARE_INSTANCE_COLOR_INSTANCED
                WXPB_DECLARE_INSTANCE_UV_RECT_INSTANCED
            UNITY_INSTANCING_BUFFER_END(ParticleProps)
            #endif

            struct appdata
            {
                float4 positionOS : POSITION;
                #if defined(WXPB_MESH_COMMON_INPUT)
                    WXPB_MESH_COMMON_ATTRIBUTES
                #else
                    float2 uv : TEXCOORD0;
                #endif
                uint instanceID : SV_InstanceID;
            };

            #if defined(WXPB_MESH_COMMON_INPUT)
            struct WXPBCommonMeshInput
            {
                float3 Position, BoundsSize;
                float2 Uv0;
            };
            bool WXPBReadCommonMesh(appdata input, int candidate, out WXPBCommonMeshInput meshInput)
            {
                meshInput = (WXPBCommonMeshInput)0;
                WXPB_SELECT_COMMON_MESH(candidate, input.positionOS.xyz)
                return true;
            }
            #endif

            struct v2f
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                nointerpolation half4 color : COLOR0;
            };

            float4 ApplyBakedScaleBias(float4 value)
            {
                if (WXPB_PROP_SCALE_BIAS.x > 0.5)
                    value = value * WXPB_PROP_SCALE_BIAS.y + WXPB_PROP_SCALE_BIAS.z;
                return value;
            }

            float4 SamplePayload(WXPBPayloadAddress address, int row)
            {
                return ApplyBakedScaleBias(WXPBLoadPayloadField(
                    WXPB_PROP_PAYLOAD, address, row));
            }

            float3 ObjectAxisScale(float4x4 objectToWorld)
            {
                return float3(
                    length(mul((float3x3)objectToWorld, float3(1.0, 0.0, 0.0))),
                    length(mul((float3x3)objectToWorld, float3(0.0, 1.0, 0.0))),
                    length(mul((float3x3)objectToWorld, float3(0.0, 0.0, 1.0))));
            }

            float3 BuildVelocityAlignedOffset(
                float3 offset,
                float3 velocityWS,
                float3 fallbackForward)
            {
                float velocityLengthSq = dot(velocityWS, velocityWS);
                float3 forward = velocityLengthSq > 1e-8
                    ? velocityWS * rsqrt(velocityLengthSq)
                    : normalize(fallbackForward);
                float3 upReference = abs(forward.y) < 0.999
                    ? float3(0.0, 1.0, 0.0)
                    : float3(1.0, 0.0, 0.0);
                float3 right = normalize(cross(upReference, forward));
                float3 up = normalize(cross(forward, right));
                return right * offset.x + up * offset.y + forward * offset.z;
            }

            v2f vert(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);

                v2f o;
                if (WXPB_PROP_VTF_PARAMS.x > 0.5)
                {
                    #if defined(WXPB_MESH_SLOT_RANGE)
                        #if UNITY_ANY_INSTANCING_ENABLED
                            int localSlotIndex = (int)unity_InstanceID;
                        #else
                            int localSlotIndex = -1;
                        #endif
                    #else
                        int localSlotIndex = (int)v.instanceID;
                    #endif
                    int frameIndex = WXPBResolveBakedSnapshotFrameIndex(
                        WXPB_PROP_TIME_PARAM.w, WXPB_PROP_META.y);
                    int slotIndex = WXPBResolveMeshExecutionSlot(localSlotIndex, frameIndex,
                        WXPB_PROP_BATCH_PARAMS, WXPB_PROP_PARTICLE_ORDER_PARAMS);
                    WXPBPayloadAddress particleAddress;
                    if (slotIndex < 0 || !WXPBResolvePayloadAddress(
                            frameIndex,
                            slotIndex,
                            particleAddress))
                    {
                        o.positionCS = float4(0, 0, -1, 0);
                        o.uv = float2(0, 0);
                        o.color = float4(0, 0, 0, 0);
                        return o;
                    }

                    float4 positionFlags = SamplePayload(particleAddress, WXPB_BAKED_ROW_POSITION_FLAGS);
                    UNITY_BRANCH if (!WXPBIsVisibleParticlePayload(positionFlags))
                    {
                        o.positionCS = float4(0, 0, -1, 0);
                        o.uv = float2(0, 0);
                        o.color = float4(0, 0, 0, 0);
                        return o;
                    }
                    WXPBDecodedParticlePayload particleData =
                        WXPBDecodeParticlePayloadCore(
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
                                WXPB_BAKED_ROW_MOTION_ROLL));
                    float4 observation = SamplePayload(
                        particleAddress, WXPB_BAKED_ROW_RENDERER_STATE);
                    int guard = (int)round(observation.z);
                    int candidate = (int)round(observation.x);
                    bool observationValid = (guard & WXPB_BAKED_VALID_SAMPLE) != 0 && observation.y >= 1;
                    #if defined(WXPB_MESH_SLOT_RANGE)
                    observationValid = observationValid && observation.x == candidate &&
                        observation.y == round(observation.y) && observation.y <= 16777215 &&
                        observation.z == guard &&
                        (guard == WXPB_BAKED_VALID_SAMPLE || guard == WXPB_BAKED_CONTINUOUS_SAMPLE);
                    #endif
                    #if defined(WXPB_MESH_COMMON_INPUT)
                    observationValid = observationValid && candidate >= 0 && candidate < WXPB_MESH_COMMON_CANDIDATES;
                    #elif defined(WXPB_MESH_SLOT_RANGE)
                    observationValid = observationValid && candidate == 0;
                    #else
                    observationValid = observationValid && candidate == (int)round(WXPB_PROP_MESH_INDEX);
                    #endif
                    if (observationValid && guard == WXPB_BAKED_CONTINUOUS_SAMPLE)
                    {
                        WXPBPayloadAddress previousAddress;
                        if (frameIndex == 0 || !WXPBResolvePayloadAddress(frameIndex - 1, slotIndex, previousAddress))
                            observationValid = false;
                        else
                        {
                            float4 previous = SamplePayload(
                                previousAddress, WXPB_BAKED_ROW_RENDERER_STATE);
                            observationValid = previous.y == observation.y && ((int)round(previous.z) & WXPB_BAKED_VALID_SAMPLE) != 0;
                            #if defined(WXPB_MESH_SLOT_RANGE)
                            observationValid = observationValid &&
                                (previous.z == WXPB_BAKED_VALID_SAMPLE || previous.z == WXPB_BAKED_CONTINUOUS_SAMPLE);
                            #endif
                        }
                    }
                    #if defined(WXPB_MESH_COMMON_INPUT)
                    WXPBCommonMeshInput meshInput = (WXPBCommonMeshInput)0;
                    if (observationValid) observationValid = WXPBReadCommonMesh(v, candidate, meshInput);
                    float3 meshPosition = meshInput.Position;
                    float2 meshUv = meshInput.Uv0;
                    float3 meshBoundsSize = meshInput.BoundsSize;
                    #else
                    float3 meshPosition = v.positionOS.xyz;
                    float2 meshUv = v.uv;
                    float3 meshBoundsSize = WXPB_PROP_VTF_PARAMS.yzw;
                    #endif
                    if (!observationValid ||
                        particleData.renderMode != WXPB_RENDER_MODE_MESH)
                    {
                        o.positionCS = float4(0, 0, -1, 0);
                        o.uv = float2(0, 0);
                        o.color = float4(0, 0, 0, 0);
                        return o;
                    }

                    float4 uvRect = particleData.uvRect;
                    half4 particleColor = half4(particleData.color);
                    float3 particleVelocity = particleData.velocity;
                    // Mesh interprets SizeModeParameters.z
                    // pathValue as size3D.z; Stretch interprets it as
                    // velocityScale. The physical row decode remains shared.
                    float3 particleScale = float3(
                        particleData.size,
                        particleData.pathValue);
                    float3 rotatedOffset = WXPBRotateByQuaternion(
                        (meshPosition + SamplePayload(particleAddress, WXPB_BAKED_ROW_PIVOT).xyz * float3(1,1,-1) * meshBoundsSize) * particleScale,
                        particleData.rotation);

                    int playbackInput = (int)round(WXPB_PROP_BATCH_PARAMS.w);
                    if ((playbackInput & (WXPB_BATCH_WORLD_REFERENCE_FLAG |
                            WXPB_BATCH_CURRENT_OBJECT_TO_WORLD_FLAG)) == 0)
                    {
                        o.positionCS = float4(0, 0, -1, 0);
                        o.uv = float2(0, 0);
                        o.color = float4(0, 0, 0, 0);
                        return o;
                    }
                    float4x4 objectToWorld = WXPB_PROP_RUNTIME_OBJECT_TO_WORLD;
                    float3 centerWS = mul(
                        objectToWorld,
                        float4(particleData.position, 1.0)).xyz;
                    int alignment = (int)round(WXPB_PROP_BATCH_PARAMS.z);
                    float3 alignedScale = ObjectAxisScale(objectToWorld);
                    #if defined(WXPB_MESH_SLOT_RANGE)
                    float3 viewRight = normalize(GetWorldToViewMatrix()[0].xyz);
                    float3 viewUp = normalize(GetWorldToViewMatrix()[1].xyz);
                    float3 viewForward = normalize(GetViewForwardDir());
                    float3 cameraPosition = GetCameraPositionWS();
                    #else
                    float3 viewRight = WXPB_PROP_CAMERA_RIGHT.xyz;
                    float3 viewUp = WXPB_PROP_CAMERA_UP.xyz;
                    float3 viewForward = WXPB_PROP_CAMERA_FORWARD.xyz;
                    float3 cameraPosition = WXPB_PROP_CAMERA_POS.xyz;
                    #endif
                    float3 offsetWS;
                    if (alignment == WXPB_RENDER_ALIGNMENT_VIEW)
                    {
                        // View: 轴向由相机决定，但局部模拟仍继承回放节点缩放。
                        rotatedOffset *= alignedScale;
                        offsetWS =
                            viewRight * rotatedOffset.x + viewUp * rotatedOffset.y + viewForward * rotatedOffset.z;
                    }
                    else if (alignment == WXPB_RENDER_ALIGNMENT_WORLD)
                    {
                        // World: 方向在世界轴中，不继承发射器旋转。
                        offsetWS = rotatedOffset;
                    }
                    else if (alignment == WXPB_RENDER_ALIGNMENT_LOCAL)
                    {
                        // Local: 方向、非均匀缩放和发射器矩阵一起变换。
                        offsetWS = mul((float3x3)objectToWorld, rotatedOffset);
                    }
                    else if (alignment == WXPB_RENDER_ALIGNMENT_FACING)
                    {
                        // Facing: 每个粒子朝向相机位置，同时保留回放缩放。
                        rotatedOffset *= alignedScale;
                        float3 facingForward = cameraPosition - centerWS;
                        float facingLengthSq = dot(facingForward, facingForward);
                        facingForward = facingLengthSq > 1e-8
                            ? facingForward * rsqrt(facingLengthSq)
                            : viewForward;
                        float3 facingRight = cross(
                            viewUp,
                            facingForward);
                        float rightLengthSq = dot(facingRight, facingRight);
                        facingRight = rightLengthSq > 1e-8
                            ? facingRight * rsqrt(rightLengthSq)
                            : viewRight;
                        float3 facingUp = normalize(cross(facingForward, facingRight));
                        offsetWS =
                            facingRight * rotatedOffset.x +
                            facingUp * rotatedOffset.y +
                            facingForward * rotatedOffset.z;
                    }
                    else if (alignment == WXPB_RENDER_ALIGNMENT_VELOCITY)
                    {
                        // Velocity: MotionRoll.xyz 是轨迹切向，局部模拟时先转到世界方向。
                        rotatedOffset *= alignedScale;
                        float3 velocityWS = mul((float3x3)objectToWorld, particleVelocity);
                        offsetWS = BuildVelocityAlignedOffset(
                            rotatedOffset,
                            velocityWS,
                            float3(0.0, 0.0, 1.0));
                    }
                    else
                    {
                        // 非法枚举不允许静默退化为 Local。
                        o.positionCS = float4(0, 0, -1, 0);
                        o.uv = float2(0, 0);
                        o.color = float4(0, 0, 0, 0);
                        return o;
                    }

                    o.positionCS = TransformWorldToHClip(centerWS + offsetWS);
                    float2 baseUv = TRANSFORM_TEX(meshUv, _MainTex);
                    o.uv = uvRect.xy + baseUv * uvRect.zw;
                    o.color = particleColor * _BaseColor;
                    return o;
                }

                #if UNITY_ANY_INSTANCING_ENABLED && !defined(WXPB_MESH_SLOT_RANGE)
                half4 instanceColor =
                    half4(UNITY_ACCESS_INSTANCED_PROP(ParticleProps, WXPB_PROP_INSTANCE_COLOR));
                float4 instanceUvRect =
                    UNITY_ACCESS_INSTANCED_PROP(ParticleProps, WXPB_PROP_INSTANCE_UV_RECT);

                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                float2 baseUv = TRANSFORM_TEX(v.uv, _MainTex);
                o.uv = instanceUvRect.xy + baseUv * instanceUvRect.zw;
                o.color = instanceColor * _BaseColor;
                #else
                o.positionCS = float4(0, 0, -1, 0);
                o.uv = 0;
                o.color = 0;
                #endif
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                half4 tex = WXPBSampleAtlas(i.uv);
                half4 col = tex * i.color;
                return col;
            }
            ENDHLSL
        }
    }
    CustomEditor "ParticleBaker.Editor.BakedParticleShaderGUI"
}
