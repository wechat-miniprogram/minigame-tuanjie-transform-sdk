// Adapted for ParticleBaker from Unity URP 14.0.12, Shaders/ComplexLit.shader.

// Adapted from the official URP 14.0.12 Shader. Surface/Pass implementations remain in the URP package.
// Complex Lit is superset of Lit, but provides
// advanced material properties and is always forward rendered.
// It also has higher hardware and shader model requirements.
Shader "Universal Render Pipeline/_Baked_Complex Lit"
{
    Properties
    {
        // Specular vs Metallic workflow
        // Source editor/obsolete/static-only declaration: _WorkflowMode("WorkflowMode", Float) = 1.0

        [MainTexture] [NoScaleOffset] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)

        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5
        // Source editor/obsolete/static-only declaration: _SmoothnessTextureChannel("Smoothness texture channel", Float) = 0

        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        [NoScaleOffset] _MetallicGlossMap("Metallic", 2D) = "white" {}

        _SpecColor("Specular", Color) = (0.2, 0.2, 0.2)
        [NoScaleOffset] _SpecGlossMap("Specular", 2D) = "white" {}

        // Source editor/obsolete/static-only declaration: [ToggleOff] _SpecularHighlights("Specular Highlights", Float) = 1.0
        // Source editor/obsolete/static-only declaration: [ToggleOff] _EnvironmentReflections("Environment Reflections", Float) = 1.0

        _BumpScale("Scale", Float) = 1.0
        [NoScaleOffset] _BumpMap("Normal Map", 2D) = "bump" {}

        _Parallax("Scale", Range(0.005, 0.08)) = 0.005
        [NoScaleOffset] _ParallaxMap("Height Map", 2D) = "black" {}

        _OcclusionStrength("Strength", Range(0.0, 1.0)) = 1.0
        [NoScaleOffset] _OcclusionMap("Occlusion", 2D) = "white" {}

        [HDR] _EmissionColor("Color", Color) = (0,0,0)
        [NoScaleOffset] _EmissionMap("Emission", 2D) = "white" {}

        [NoScaleOffset] _DetailMask("Detail Mask", 2D) = "white" {}
        _DetailAlbedoMapScale("Scale", Range(0.0, 2.0)) = 1.0
        _DetailAlbedoMap("Detail Albedo x2", 2D) = "linearGrey" {}
        _DetailNormalMapScale("Scale", Range(0.0, 2.0)) = 1.0
        [NoScaleOffset] [Normal] _DetailNormalMap("Normal Map", 2D) = "bump" {}

        // Source editor/obsolete/static-only declaration: [ToggleUI] _ClearCoat("Clear Coat", Float) = 0.0
        [NoScaleOffset] _ClearCoatMap("Clear Coat Map", 2D) = "white" {}
        _ClearCoatMask("Clear Coat Mask", Range(0.0, 1.0)) = 0.0
        _ClearCoatSmoothness("Clear Coat Smoothness", Range(0.0, 1.0)) = 1.0

        // Blending state
        [HideInInspector] _Surface("__surface", Float) = 0.0
        // Source editor/obsolete/static-only declaration: _Blend("__mode", Float) = 0.0
        [HideInInspector] _Cull("__cull", Float) = 2.0
        // Source editor/obsolete/static-only declaration: [ToggleUI] _AlphaClip("__clip", Float) = 0.0
        [HideInInspector] _BlendOp("__blendop", Float) = 0.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        // Source editor/obsolete/static-only declaration: [HideInInspector] _BlendModePreserveSpecular("_BlendModePreserveSpecular", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0

        // Source editor/obsolete/static-only declaration: [ToggleUI] _ReceiveShadows("Receive Shadows", Float) = 1.0
        // Editmode props
        // Source editor/obsolete/static-only declaration: _QueueOffset("Queue offset", Float) = 0.0

        // Source editor/obsolete/static-only declaration: [HideInInspector][NoScaleOffset]unity_Lightmaps("unity_Lightmaps", 2DArray) = "" {}
        // Source editor/obsolete/static-only declaration: [HideInInspector][NoScaleOffset]unity_LightmapsInd("unity_LightmapsInd", 2DArray) = "" {}
        // Source editor/obsolete/static-only declaration: [HideInInspector][NoScaleOffset]unity_ShadowMasks("unity_ShadowMasks", 2DArray) = "" {}
        // Bake-owned bindings. Source surface maps remain independent of Atlas.
        [HideInInspector] _payload("Particle Payload", 2DArray) = "black" {} // WXPB-GENERATED:Payload:0
        [HideInInspector] _MainTex("Atlas UV Reference", 2D) = "white" {}
        [HideInInspector] _WXPBScaleBias("Baked Decode", Vector) = (0,1,0,0) // WXPB-GENERATED:ScaleBias:1
        [HideInInspector] _WXPBAtlasPixels("Source Atlas Pixels", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasPixels:0
        [HideInInspector] _WXPBAtlasSize("Logical Atlas Size", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasSize:0
        [HideInInspector] _WXPBScreenSize("Source Screen Size Limits", Vector) = (-1,-1,0,0) // WXPB-GENERATED:ScreenSize:0
        // Source textures use their own samplers, not Atlas filtering.
        // [HideInInspector] _WXPBAtlasSampling("Source Atlas Sampling", Vector) = (0,0,0,0)
        // [HideInInspector] _WXPBAtlasLod("Source Atlas LOD", Vector) = (0,0,0,0)

        [HideInInspector] _ColorMask("Color Mask", Float) = 15



    }

    SubShader
    {
        // URP 12 exposes the passes used here; URP 14-only keywords/includes are version-gated below.
        PackageRequirements
        {
            "com.unity.render-pipelines.universal": "12.0.0"
            "com.unity.render-pipelines.core": "12.0.0"
        }
        HLSLINCLUDE
        #define WXPB_USE_PLAYBACK_CBUFFER 1
        ENDHLSL

        // Universal Pipeline tag is required. If Universal render pipeline is not set in the graphics settings
        // this Subshader will fail. One can add a subshader below or fallback to Standard built-in to make this
        // material work with both Universal Render Pipeline and Builtin Unity Pipeline
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "DisableBatching" = "True"
            "UniversalMaterialType" = "ComplexLit"
            "IgnoreProjector" = "True"
        }
        LOD 300

        // ------------------------------------------------------------------
        // Forward only pass.
        // Acts also as an opaque forward fallback for deferred rendering.
        Pass
        {
            // Lightmode matches the ShaderPassName set in UniversalRenderPipeline.cs. SRPDefaultUnlit and passes with
            // no LightMode tag are also rendered by Universal Render Pipeline
            Name "ForwardLit"
            Tags
            {
                "LightMode" = "UniversalForwardOnly"
            }

            // -------------------------------------
            // Render State Commands
            Blend[_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
            ZWrite[_ZWrite]
            Cull[_Cull]
            AlphaToMask[_AlphaToMask]

            BlendOp [_BlendOp]
            ColorMask [_ColorMask]
            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBLitPassVertex
            #pragma fragment WXPBLitPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _ALPHAPREMULTIPLY_ON _ALPHAMODULATE_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #pragma shader_feature_local_fragment _ _CLEARCOAT _CLEARCOATMAP
            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local_fragment _ENVIRONMENTREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SPECULAR_SETUP

            // -------------------------------------
            // Universal Pipeline keywords
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            // URP 14 (Unity 2022.2+) adds foveated-rendering keyword pragmas; URP 12 has no such file.
            #if UNITY_VERSION >= 202220
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #endif
            // URP 14 (Unity 2022.2+) adds rendering-layer keyword pragmas; URP 12 has no such file.
            #if UNITY_VERSION >= 202220
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #endif


            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK



            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ DEBUG_DISPLAY

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            #include "../Includes/BakedUrpSurfaceVertex.hlsl"

            Varyings WXPBLitPassVertex(WXPBSurfaceAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Attributes source = (Attributes)0;
                UNITY_TRANSFER_INSTANCE_ID(input, source);
                float3 normal;
                float4 tangent;
                float2 uv;
                half4 unusedParticleColor;
                if (!WXPBReconstructUrpSurfaceVertex(input.topology, source.positionOS.xyz,
                    normal, tangent, uv, unusedParticleColor))
                {
                    Varyings empty = (Varyings)0;
                    empty.positionCS = float4(0,0,-1,1);
                    return empty;
                }
                source.positionOS.w = 1;
                source.normalOS = normal;
                source.tangentOS = tangent;
                Varyings output = LitPassVertex(source);

                output.uv = uv; // Row3 already applied BaseMap ST.

                return output;
            }

            #if defined(UNIVERSAL_WRITE_RENDERING_LAYERS_PRAGMAS_INCLUDED)
            void WXPBLitPassFragment(Varyings input, out half4 color : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                    , out float4 renderingLayers : SV_Target1
                #endif
            )
            {
                LitPassFragment(input, color
                    #ifdef _WRITE_RENDERING_LAYERS
                        , renderingLayers
                    #endif
                );
            }
            #else
            // URP 12's LitPassFragment returns the target colour instead of using out parameters.
            half4 WXPBLitPassFragment(Varyings input) : SV_Target
            {
                return LitPassFragment(input);
            }
            #endif

            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags
            {
                "LightMode" = "ShadowCaster"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull[_Cull]

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBShadowPassVertex
            #pragma fragment ShadowPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE

            // This is used during shadow map generation to differentiate between directional and punctual light shadows, as they use different formulas to apply Normal Bias
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            #include "../Includes/BakedUrpSurfaceVertex.hlsl"

            Varyings WXPBShadowPassVertex(WXPBSurfaceAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Attributes source = (Attributes)0;
                UNITY_TRANSFER_INSTANCE_ID(input, source);
                float3 normal;
                float4 tangent;
                float2 uv;
                half4 unusedParticleColor;
                if (!WXPBReconstructUrpSurfaceVertex(input.topology, source.positionOS.xyz,
                    normal, tangent, uv, unusedParticleColor))
                {
                    Varyings empty = (Varyings)0;
                    empty.positionCS = float4(0,0,-1,1);
                    return empty;
                }
                source.positionOS.w = 1;
                source.normalOS = normal;
                Varyings output = ShadowPassVertex(source);
                #if defined(_ALPHATEST_ON)
                output.uv = uv; // Row3 already applied BaseMap ST.
                #endif
                return output;
            }
            ENDHLSL
        }

        Pass
        {
            // Lightmode matches the ShaderPassName set in UniversalRenderPipeline.cs. SRPDefaultUnlit and passes with
            // no LightMode tag are also rendered by Universal Render Pipeline
            //
            // Fill GBuffer data to prevent "holes", just in case someone wants to reuse GBuffer data.
            // Deferred lighting is stenciled out for ComplexLit and rendered as forward.
            Name "GBuffer"
            Tags
            {
                "LightMode" = "UniversalGBuffer"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite[_ZWrite]
            ZTest LEqual
            Cull[_Cull]

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #pragma target 4.5

            // Deferred Rendering Path does not support the OpenGL-based graphics API:
            // Desktop OpenGL, OpenGL ES 3.0, WebGL 2.0.
            #pragma exclude_renderers gles3 glcore

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBLitGBufferPassVertex
            #pragma fragment LitGBufferPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            //#pragma shader_feature_local_fragment _ALPHAPREMULTIPLY_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED

            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local_fragment _ENVIRONMENTREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SPECULAR_SETUP
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF

            // -------------------------------------
            // Universal Pipeline keywords
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            //#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            //#pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _RENDER_PASS_ENABLED
            // URP 14 (Unity 2022.2+) adds rendering-layer keyword pragmas; URP 12 has no such file.
            #if UNITY_VERSION >= 202220
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #endif

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK



            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitGBufferPass.hlsl"
            #include "../Includes/BakedUrpSurfaceVertex.hlsl"

            Varyings WXPBLitGBufferPassVertex(WXPBSurfaceAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Attributes source = (Attributes)0;
                UNITY_TRANSFER_INSTANCE_ID(input, source);
                float3 normal;
                float4 tangent;
                float2 uv;
                half4 unusedParticleColor;
                if (!WXPBReconstructUrpSurfaceVertex(input.topology, source.positionOS.xyz,
                    normal, tangent, uv, unusedParticleColor))
                {
                    Varyings empty = (Varyings)0;
                    empty.positionCS = float4(0,0,-1,1);
                    return empty;
                }
                source.positionOS.w = 1;
                source.normalOS = normal;
                source.tangentOS = tangent;
                Varyings output = LitGBufferPassVertex(source);

                output.uv = uv; // Row3 already applied BaseMap ST.

                return output;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags
            {
                "LightMode" = "DepthOnly"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBDepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            #include "../Includes/BakedUrpSurfaceVertex.hlsl"

            Varyings WXPBDepthOnlyVertex(WXPBSurfaceAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Attributes source = (Attributes)0;
                UNITY_TRANSFER_INSTANCE_ID(input, source);
                float3 normal;
                float4 tangent;
                float2 uv;
                half4 unusedParticleColor;
                if (!WXPBReconstructUrpSurfaceVertex(input.topology, source.position.xyz,
                    normal, tangent, uv, unusedParticleColor))
                {
                    Varyings empty = (Varyings)0;
                    empty.positionCS = float4(0,0,-1,1);
                    return empty;
                }
                source.position.w = 1;

                Varyings output = DepthOnlyVertex(source);
                #if defined(_ALPHATEST_ON)
                output.uv = uv; // Row3 already applied BaseMap ST.
                #endif
                return output;
            }
            ENDHLSL
        }

        // This pass is used when drawing to a _CameraNormalsTexture texture with the forward renderer or the depthNormal prepass with the deferred renderer.
        Pass
        {
            Name "DepthNormalsOnly"
            Tags
            {
                "LightMode" = "DepthNormalsOnly"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBDepthNormalsVertex
            #pragma fragment DepthNormalsFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A

            // -------------------------------------
            // Universal Pipeline keywords
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT // forward-only variant
            // URP 14 (Unity 2022.2+) adds rendering-layer keyword pragmas; URP 12 has no such file.
            #if UNITY_VERSION >= 202220
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #endif

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            #include "../Includes/BakedUrpSurfaceVertex.hlsl"

            Varyings WXPBDepthNormalsVertex(WXPBSurfaceAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Attributes source = (Attributes)0;
                UNITY_TRANSFER_INSTANCE_ID(input, source);
                float3 normal;
                float4 tangent;
                float2 uv;
                half4 unusedParticleColor;
                if (!WXPBReconstructUrpSurfaceVertex(input.topology, source.positionOS.xyz,
                    normal, tangent, uv, unusedParticleColor))
                {
                    Varyings empty = (Varyings)0;
                    empty.positionCS = float4(0,0,-1,1);
                    return empty;
                }
                source.positionOS.w = 1;
                source.normal = normal;
                source.tangentOS = tangent;
                source.texcoord = uv; // URP 12's DepthNormalsVertex builds output.uv from texcoord.
                Varyings output = DepthNormalsVertex(source);
                #if UNITY_VERSION < 202220 || defined(REQUIRES_UV_INTERPOLATOR)
                output.uv = uv; // Row3 already applied BaseMap ST; do not apply it twice.
                #endif
                return output;
            }
            ENDHLSL
        }

        // This pass it not used during regular rendering, only for lightmap baking.
        // Meta/lightmap generation is not an input of dynamic particle topology.

        Pass
        {
            Name "Universal2D"
            Tags
            {
                "LightMode" = "Universal2D"
            }

            // -------------------------------------
            // Render State Commands
            Blend[_SrcBlend][_DstBlend]
            ZWrite[_ZWrite]
            Cull[_Cull]

            BlendOp [_BlendOp]
            ColorMask [_ColorMask]
            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBVert
            #pragma fragment WXPBFrag

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ALPHAPREMULTIPLY_ON

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/Universal2D.hlsl"
            #include "../Includes/BakedUrpSurfaceVertex.hlsl"

            Varyings WXPBVert(WXPBSurfaceAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Attributes source = (Attributes)0;
                UNITY_TRANSFER_INSTANCE_ID(input, source);
                float3 normal;
                float4 tangent;
                float2 uv;
                half4 unusedParticleColor;
                if (!WXPBReconstructUrpSurfaceVertex(input.topology, source.positionOS.xyz,
                    normal, tangent, uv, unusedParticleColor))
                {
                    Varyings empty = (Varyings)0;
                    empty.vertex = float4(0,0,-1,1);
                    return empty;
                }
                source.positionOS.w = 1;

                Varyings output = vert(source);

                output.uv = uv; // Row3 already applied BaseMap ST.

                return output;
            }

            half4 WXPBFrag(Varyings input) : SV_Target
            {
                return frag(input);
            }

            ENDHLSL
        }
    }

    //////////////////////////////////////////////////////
    CustomEditor "ParticleBaker.Editor.BakedUrpShaderGUI"


    Fallback Off
}
