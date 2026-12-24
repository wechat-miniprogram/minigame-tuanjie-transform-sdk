// Adapted for ParticleBaker from Unity URP 14.0.12, Shaders/Particles/ParticlesLit.shader.

// ------------------------------------------
// No shadows
Shader "Universal Render Pipeline/Particles/_Baked_Lit"
{
    Properties
    {
        [HideInInspector] _WXPBBaseAtlasArray("Base Map Atlas Array", 2DArray) = "" {} // WXPB-GENERATED:BaseAtlasArray:0
        [HideInInspector] _WXPBTrailAlphaFade("Local Trail alpha fade", Vector) = (0,0,0,0) // WXPB-GENERATED:TrailAlphaFade:0
        [HideInInspector] _WXPBTrailEnabled("Playback geometry input", Float) = 0 // WXPB-GENERATED:TrailEnabled:0
        [HideInInspector] _trail_payload("Trail payload", 2D) = "black" {} // WXPB-GENERATED:TrailPayload:0
        [HideInInspector] _WXPBNormalDirectionValid("Source Normal Direction Valid", Float) = 0 // WXPB-GENERATED:NormalDirectionValid:0
        [HideInInspector] _WXPBNormalDirection("Source Normal Direction", Float) = 1 // WXPB-GENERATED:NormalDirection:0
        [HideInInspector] _WXPBVertexNormalDisabled("Source Normal Stream Missing", Float) = 0 // WXPB-GENERATED:VertexNormalDisabled:0
        [HideInInspector] _WXPBApplyActiveColorSpace("Source Active Color Space", Float) = 0 // WXPB-GENERATED:ApplyActiveColorSpace:0

        // Saved VTF/UV-reference bindings; surface textures retain native samplers.
        [HideInInspector] _payload("Particle Payload", 2DArray) = "black" {} // WXPB-GENERATED:Payload:0
        [HideInInspector] _MainTex("Atlas UV Reference", 2D) = "white" {}
        [HideInInspector] _WXPBScaleBias("Baked Decode", Vector) = (0,1,0,0) // WXPB-GENERATED:ScaleBias:1
        [HideInInspector] _WXPBAtlasSampling("Source Atlas Sampling", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasSampling:0
        [HideInInspector] _WXPBAtlasLod("Source Atlas LOD", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasLod:0
        [HideInInspector] _WXPBEmissionAtlasLod("EmissionAtlasLod", Vector) = (0,0,0,0) // WXPB-GENERATED:EmissionAtlasLod:0
        [HideInInspector] _WXPBEmissionAtlasPixels("EmissionAtlasPixels", Vector) = (0,0,0,0) // WXPB-GENERATED:EmissionAtlasPixels:0
        [HideInInspector] _WXPBEmissionAtlasSampling("EmissionAtlasSampling", Vector) = (0,0,0,0) // WXPB-GENERATED:EmissionAtlasSampling:0
        [HideInInspector] _WXPBEmissionAtlasSize("EmissionAtlasSize", Vector) = (0,0,0,0) // WXPB-GENERATED:EmissionAtlasSize:0
        [HideInInspector] _WXPBMetallicAtlasLod("MetallicAtlasLod", Vector) = (0,0,0,0) // WXPB-GENERATED:MetallicAtlasLod:0
        [HideInInspector] _WXPBMetallicAtlasPixels("MetallicAtlasPixels", Vector) = (0,0,0,0) // WXPB-GENERATED:MetallicAtlasPixels:0
        [HideInInspector] _WXPBMetallicAtlasSampling("MetallicAtlasSampling", Vector) = (0,0,0,0) // WXPB-GENERATED:MetallicAtlasSampling:0
        [HideInInspector] _WXPBMetallicAtlasSize("MetallicAtlasSize", Vector) = (0,0,0,0) // WXPB-GENERATED:MetallicAtlasSize:0
        [HideInInspector] _WXPBNormalAtlasLod("NormalAtlasLod", Vector) = (0,0,0,0) // WXPB-GENERATED:NormalAtlasLod:0
        [HideInInspector] _WXPBNormalAtlasPage("NormalAtlasPage", 2D) = "white" {} // WXPB-GENERATED:NormalAtlasPage:0
        [HideInInspector] _WXPBNormalAtlasPixels("NormalAtlasPixels", Vector) = (0,0,0,0) // WXPB-GENERATED:NormalAtlasPixels:0
        [HideInInspector] _WXPBNormalAtlasSampling("NormalAtlasSampling", Vector) = (0,0,0,0) // WXPB-GENERATED:NormalAtlasSampling:0
        [HideInInspector] _WXPBNormalAtlasSize("NormalAtlasSize", Vector) = (0,0,0,0) // WXPB-GENERATED:NormalAtlasSize:0
        [HideInInspector] _WXPBAtlasPixels("Source Atlas Pixels", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasPixels:0
        [HideInInspector] _WXPBAtlasSize("Logical Atlas Size", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasSize:0
        [HideInInspector] _WXPBScreenSize("Source Screen Size Limits", Vector) = (-1,-1,0,0) // WXPB-GENERATED:ScreenSize:0
        [HideInInspector] _MaterialProfile("Material Profile", Float) = 8
        [HideInInspector] _WXPBVertexColorEnabled("Source Color Stream", Float) = 1 // WXPB-GENERATED:VertexColorEnabled:0
        [HideInInspector] _ColorMask("Color Mask", Float) = 15
        [MainTexture] [NoScaleOffset] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor]   _BaseColor("Base Color", Color) = (1,1,1,1)

        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        [NoScaleOffset] _MetallicGlossMap("Metallic Map", 2D) = "white" {}
        [Gamma] _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5

        _BumpScale("Scale", Float) = 1.0
        [NoScaleOffset] _BumpMap("Normal Map", 2D) = "bump" {}

        [HDR] _EmissionColor("Color", Color) = (0,0,0)
        [NoScaleOffset] _EmissionMap("Emission", 2D) = "white" {}
        // Source UI/legacy only: [ToggleUI] _ReceiveShadows("Receive Shadows", Float) = 1.0

        // -------------------------------------
        // Particle specific
        _SoftParticlesNearFadeDistance("Soft Particles Near Fade", Float) = 0.0
        _SoftParticlesFarFadeDistance("Soft Particles Far Fade", Float) = 1.0
        _CameraNearFadeDistance("Camera Near Fade", Float) = 1.0
        _CameraFarFadeDistance("Camera Far Fade", Float) = 2.0
        _DistortionBlend("Distortion Blend", Range(0.0, 1.0)) = 0.5
        _DistortionStrength("Distortion Strength", Float) = 1.0

        // -------------------------------------
        // Hidden properties - Generic
        [HideInInspector] _Surface("__surface", Float) = 0.0
        // Source UI/legacy only: _Blend("__mode", Float) = 0.0
        [HideInInspector] _Cull("__cull", Float) = 2.0
        // Source UI/legacy only: [ToggleUI] _AlphaClip("__clip", Float) = 0.0
        [HideInInspector] _BlendOp("__blendop", Float) = 0.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        // Source UI/legacy only: [HideInInspector] _BlendModePreserveSpecular("_BlendModePreserveSpecular", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0


        // Particle specific
        // Source UI/legacy only: _ColorMode("_ColorMode", Float) = 0.0
        [HideInInspector] _BaseColorAddSubDiff("_ColorMode", Vector) = (0,0,0,0)
        // Source UI/legacy only: [ToggleOff] _FlipbookBlending("__flipbookblending", Float) = 0.0
        [ToggleUI] _SoftParticlesEnabled("Soft Particles", Float) = 0.0
        [ToggleUI] _CameraFadingEnabled("Camera Fading", Float) = 0.0
        [ToggleUI] _DistortionEnabled("Distortion", Float) = 0.0
        [HideInInspector] _SoftParticleFadeParams("__softparticlefadeparams", Vector) = (0,0,0,0)
        [HideInInspector] _CameraFadeParams("__camerafadeparams", Vector) = (0,0,0,0)
        [HideInInspector] _DistortionStrengthScaled("Distortion Strength Scaled", Float) = 0.1

        // Editmode props
        // Source UI/legacy only: _QueueOffset("Queue offset", Float) = 0.0

        // ObsoleteProperties
        // Source UI/legacy only: [HideInInspector] _FlipbookMode("flipbook", Float) = 0
        // Source UI/legacy only: [HideInInspector] _Glossiness("gloss", Float) = 0
        // Source UI/legacy only: [HideInInspector] _Mode("mode", Float) = 0
        // Source UI/legacy only: [HideInInspector] _Color("color", Color) = (1,1,1,1)
    }

    HLSLINCLUDE
    // Shader-only rollout switch: 0 = uniform declarations, 1 = generated CBUFFER.
    // The pilot now defaults to the generated CBUFFER path.
    #define WXPB_USE_PLAYBACK_CBUFFER 1

    // All native particle passes receive the real Mesh input and VTF reconstruction.
    #define WXPB_URP_MESH_INPUT 1

    //Particle shaders rely on "write" to CB syntax which is not supported by DXC
    #pragma never_use_dxc

    ENDHLSL

    SubShader
    {
        // URP 12 exposes the passes used here; URP 14-only keywords/includes are version-gated below.
        PackageRequirements
        {
            "com.unity.render-pipelines.universal": "12.0.0"
            "com.unity.render-pipelines.core": "12.0.0"
        }
        Tags
        {
            "RenderType" = "Opaque"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "PerformanceChecks" = "False"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "DisableBatching" = "True"
            "WXPBMeshInputContract" = "MeshVtf"
        }


        // ------------------------------------------------------------------
        //  Forward pass.
        Pass
        {
            // Lightmode matches the ShaderPassName set in UniversalRenderPipeline.cs. SRPDefaultUnlit and passes with
            // no LightMode tag are also rendered by Universal Render Pipeline
            Name "ForwardLit"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            // -------------------------------------
            // Render State Commands
            BlendOp[_BlendOp]
            Blend[_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
            ZWrite[_ZWrite]
            Cull[_Cull]
            AlphaToMask[_AlphaToMask]
            ColorMask[_ColorMask]

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER WXPB_TRAIL_INPUT
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBParticlesLitVertex
            #pragma fragment WXPBParticlesLitFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP

            // -------------------------------------
            // Particle Keywords
            #pragma shader_feature_local _FLIPBOOKBLENDING_ON
            #pragma shader_feature_local _SOFTPARTICLES_ON
            #pragma shader_feature_local _FADING_ON
            #pragma shader_feature_local _DISTORTION_ON
            #pragma shader_feature_local_fragment _ _ALPHAPREMULTIPLY_ON _ALPHAMODULATE_ON
            #pragma shader_feature_local_fragment _ _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _COLOROVERLAY_ON _COLORCOLOR_ON _COLORADDSUBDIFF_ON

            // -------------------------------------
            // Universal Pipeline keywords
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            // URP 14 (Unity 2022.2+) adds foveated-rendering keyword pragmas; URP 12 has no such file.
            #if UNITY_VERSION >= 202220
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #endif

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ DEBUG_DISPLAY

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
            #define WXPB_PARTICLES_LIT_INPUT 1
            #include_with_pragmas "../../Includes/BakedParticleSurfaceAtlas.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesLitForwardPass.hlsl"
            #include "../../Includes/BakedUrpParticlesLitVertex.hlsl"

            VaryingsParticle WXPBParticlesLitVertex(WXPBParticlesLitAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                AttributesParticle source;
                float3 worldPosition;
                if (!WXPBFillParticlesLitAttributes(input, source, worldPosition))
                {
                    VaryingsParticle empty = (VaryingsParticle)0;
                    empty.clipPos = float4(0,0,-1,1);
                    return empty;
                }
                VaryingsParticle output=ParticlesLitVertex(source);
                output.clipPos=WXPBParticlesWorldClip(worldPosition,output.clipPos);
                return output;
            }

            half4 WXPBParticlesLitFragment(VaryingsParticle input) : SV_Target
            {
                return ParticlesLitFragment(input);
            }

            ENDHLSL
        }

        // ------------------------------------------------------------------
        //  GBuffer pass.
        Pass
        {
            // Lightmode matches the ShaderPassName set in UniversalRenderPipeline.cs. SRPDefaultUnlit and passes with
            // no LightMode tag are also rendered by Universal Render Pipeline
            Name "GBuffer"
            Tags
            {
                "LightMode" = "UniversalGBuffer"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite[_ZWrite]
            Cull[_Cull]

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER WXPB_TRAIL_INPUT
            #pragma target 4.5

            // Deferred Rendering Path does not support the OpenGL-based graphics API:
            // Desktop OpenGL, OpenGL ES 3.0, WebGL 2.0.
            #pragma exclude_renderers gles3 glcore

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBParticlesGBufferVertex
            #pragma fragment ParticlesGBufferFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF

            // -------------------------------------
            // Particle Keywords
            //#pragma shader_feature _ _ALPHAPREMULTIPLY_ON _ALPHAMODULATE_ON
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _COLOROVERLAY_ON _COLORCOLOR_ON _COLORADDSUBDIFF_ON
            #pragma shader_feature_local _FLIPBOOKBLENDING_ON
            //#pragma shader_feature _SOFTPARTICLES_ON
            //#pragma shader_feature _FADING_ON
            //#pragma shader_feature _DISTORTION_ON

            // -------------------------------------
            // Universal Pipeline keywords
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            //#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            //#pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_fragment _ _RENDER_PASS_ENABLED

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile_instancing

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
            #define WXPB_PARTICLES_LIT_INPUT 1
            #include_with_pragmas "../../Includes/BakedParticleSurfaceAtlas.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesLitGbufferPass.hlsl"
            #include "../../Includes/BakedUrpParticlesLitVertex.hlsl"

            VaryingsParticle WXPBParticlesGBufferVertex(WXPBParticlesLitAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                AttributesParticle source;
                float3 worldPosition;
                if (!WXPBFillParticlesLitAttributes(input, source, worldPosition))
                {
                    VaryingsParticle empty = (VaryingsParticle)0;
                    empty.clipPos = float4(0,0,-1,1);
                    return empty;
                }
                VaryingsParticle output=ParticlesGBufferVertex(source);
                output.clipPos=WXPBParticlesWorldClip(worldPosition,output.clipPos);
                return output;
            }

            ENDHLSL
        }

        // ------------------------------------------------------------------
        //  Depth Only pass.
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
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER WXPB_TRAIL_INPUT
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBParticlesDepthVertex
            #pragma fragment DepthOnlyFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ _ALPHATEST_ON
            #pragma shader_feature_local _ _FLIPBOOKBLENDING_ON
            #pragma shader_feature_local_fragment _ _COLOROVERLAY_ON _COLORCOLOR_ON _COLORADDSUBDIFF_ON

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_instancing

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
            #define WXPB_PARTICLES_LIT_INPUT 1
            #include_with_pragmas "../../Includes/BakedParticleSurfaceAtlas.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesDepthOnlyPass.hlsl"
            #include "../../Includes/BakedUrpParticlesLitVertex.hlsl"

            VaryingsDepthOnlyParticle WXPBParticlesDepthVertex(WXPBParticlesLitAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                AttributesDepthOnlyParticle source = (AttributesDepthOnlyParticle)0;
                UNITY_TRANSFER_INSTANCE_ID(input, source);
                float3 normal;
                float4 tangent;
                float2 uv;
                half4 color;
                float3 worldPosition;
                if (!WXPBReconstructParticlesLitVertex(input, source.vertex.xyz, normal, tangent, uv, color, worldPosition))
                {
                    VaryingsDepthOnlyParticle empty = (VaryingsDepthOnlyParticle)0;
                    empty.clipPos = float4(0,0,-1,1);
                    return empty;
                }
                source.vertex.w = 1;
                #if defined(_ALPHATEST_ON)
                    source.color = color;
                    source.texcoords.xy = uv;
                    #if defined(_FLIPBOOKBLENDING_ON)
                        source.texcoords.zw = uv;
                    #endif
                #endif
                VaryingsDepthOnlyParticle output=DepthOnlyVertex(source);
                output.clipPos=WXPBParticlesWorldClip(worldPosition,output.clipPos);
                return output;
            }

            ENDHLSL
        }
        // This pass is used when drawing to a _CameraNormalsTexture texture
        Pass
        {
            Name "DepthNormals"
            Tags
            {
                "LightMode" = "DepthNormals"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER WXPB_TRAIL_INPUT
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBParticlesDepthNormalsVertex
            #pragma fragment DepthNormalsFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ _NORMALMAP
            #pragma shader_feature_local _ _FLIPBOOKBLENDING_ON
            #pragma shader_feature_local _ _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _COLOROVERLAY_ON _COLORCOLOR_ON _COLORADDSUBDIFF_ON

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_instancing

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
            #define WXPB_PARTICLES_LIT_INPUT 1
            #include_with_pragmas "../../Includes/BakedParticleSurfaceAtlas.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesDepthNormalsPass.hlsl"
            #include "../../Includes/BakedUrpParticlesLitVertex.hlsl"

            VaryingsDepthNormalsParticle WXPBParticlesDepthNormalsVertex(WXPBParticlesLitAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                AttributesDepthNormalsParticle source = (AttributesDepthNormalsParticle)0;
                UNITY_TRANSFER_INSTANCE_ID(input, source);
                float2 uv;
                half4 color;
                float3 worldPosition;
                if (!WXPBReconstructParticlesLitVertex(input, source.vertex.xyz, source.normal, source.tangent, uv, color, worldPosition))
                {
                    VaryingsDepthNormalsParticle empty = (VaryingsDepthNormalsParticle)0;
                    empty.clipPos = float4(0,0,-1,1);
                    return empty;
                }
                source.vertex.w = 1;
                #if defined(_ALPHATEST_ON)
                    source.color = color;
                #endif
                #if defined(_ALPHATEST_ON) || defined(_NORMALMAP)
                    source.texcoords.xy = uv;
                    #if defined(_FLIPBOOKBLENDING_ON)
                        source.texcoords.zw = uv;
                    #endif
                #endif
                VaryingsDepthNormalsParticle output=DepthNormalsVertex(source);
                output.clipPos=WXPBParticlesWorldClip(worldPosition,output.clipPos);
                return output;
            }

            ENDHLSL
        }
        // ------------------------------------------------------------------
        //  Scene view outline pass.
        Pass
        {
            Name "SceneSelectionPass"
            Tags
            {
                "LightMode" = "SceneSelectionPass"
            }

            // -------------------------------------
            // Render State Commands
            BlendOp Add
            Blend One Zero
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER WXPB_TRAIL_INPUT
            #define PARTICLES_EDITOR_META_PASS
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBParticlesEditorVertex
            #pragma fragment fragParticleSceneHighlight

            // -------------------------------------
            // Particle Keywords
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local _FLIPBOOKBLENDING_ON

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_instancing

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
            #define WXPB_PARTICLES_LIT_INPUT 1
            #include_with_pragmas "../../Includes/BakedParticleSurfaceAtlas.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesEditorPass.hlsl"
            #include "../../Includes/BakedUrpParticlesLitVertex.hlsl"

            VaryingsParticle WXPBParticlesEditorVertex(WXPBParticlesLitAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                AttributesParticle source;
                float3 worldPosition;
                if (!WXPBFillParticlesLitAttributes(input, source, worldPosition))
                {
                    VaryingsParticle empty = (VaryingsParticle)0;
                    empty.clipPos = float4(0,0,-1,1);
                    return empty;
                }
                VaryingsParticle output=vertParticleEditor(source);
                output.clipPos=WXPBParticlesWorldClip(worldPosition,output.clipPos);
                return output;
            }


            ENDHLSL
        }

        // ------------------------------------------------------------------
        //  Scene picking buffer pass.
        Pass
        {
            Name "ScenePickingPass"
            Tags
            {
                "LightMode" = "Picking"
            }

            // -------------------------------------
            // Render State Commands
            BlendOp Add
            Blend One Zero
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER WXPB_TRAIL_INPUT
            #define PARTICLES_EDITOR_META_PASS
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBParticlesEditorVertex
            #pragma fragment fragParticleScenePicking

            // -------------------------------------
            // Particle Keywords
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local _FLIPBOOKBLENDING_ON

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_instancing

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
            #define WXPB_PARTICLES_LIT_INPUT 1
            #include_with_pragmas "../../Includes/BakedParticleSurfaceAtlas.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesEditorPass.hlsl"
            #include "../../Includes/BakedUrpParticlesLitVertex.hlsl"

            VaryingsParticle WXPBParticlesEditorVertex(WXPBParticlesLitAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                AttributesParticle source;
                float3 worldPosition;
                if (!WXPBFillParticlesLitAttributes(input, source, worldPosition))
                {
                    VaryingsParticle empty = (VaryingsParticle)0;
                    empty.clipPos = float4(0,0,-1,1);
                    return empty;
                }
                VaryingsParticle output=vertParticleEditor(source);
                output.clipPos=WXPBParticlesWorldClip(worldPosition,output.clipPos);
                return output;
            }


            ENDHLSL
        }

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

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER WXPB_TRAIL_INPUT

            // -------------------------------------
            // Shader Stages
            #pragma target 3.5
            #pragma vertex WXPBParticles2DVertex
            #pragma fragment WXPBParticles2DFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ALPHAPREMULTIPLY_ON

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
            #define WXPB_PARTICLES_LIT_INPUT 1
            #include_with_pragmas "../../Includes/BakedParticleSurfaceAtlas.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/Universal2D.hlsl"
            #include "../../Includes/BakedUrpParticlesLitVertex.hlsl"

            half4 WXPBParticles2DFragment(Varyings input) : SV_Target
            {
                #ifdef WXPB_PARTICLE_ATLAS
                    UNITY_SETUP_INSTANCE_ID(input);
                    half4 surface = WXPBBlendBase(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), input.uv, 0) * _BaseColor;
                    AlphaDiscard(surface.a, _Cutoff);
                    #ifdef _ALPHAPREMULTIPLY_ON
                        surface.rgb *= surface.a;
                    #endif
                    return surface;
                #else
                    return frag(input);
                #endif
            }

            Varyings WXPBParticles2DVertex(WXPBParticlesLitAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Attributes source = (Attributes)0;
                UNITY_TRANSFER_INSTANCE_ID(input, source);
                float3 normal;
                float4 tangent;
                float2 uv;
                half4 color;
                float3 worldPosition;
                if (!WXPBReconstructParticlesLitVertex(input, source.positionOS.xyz, normal, tangent, uv, color, worldPosition))
                {
                    Varyings empty = (Varyings)0;
                    empty.vertex = float4(0,0,-1,1);
                    return empty;
                }
                source.positionOS.w = 1;
                Varyings output = vert(source);
                output.vertex=WXPBParticlesWorldClip(worldPosition,output.vertex);
                output.uv = uv;
                return output;
            }

            ENDHLSL
        }
    }
    CustomEditor "ParticleBaker.Editor.BakedUrpShaderGUI"


    Fallback Off
}
