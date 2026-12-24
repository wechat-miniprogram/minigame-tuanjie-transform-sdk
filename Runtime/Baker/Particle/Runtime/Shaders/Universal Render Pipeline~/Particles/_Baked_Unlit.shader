// Adapted for ParticleBaker from Unity URP 14.0.12, Shaders/Particles/ParticlesUnlit.shader.

// Adapted from the official URP 14.0.12 Shader. Surface/Pass implementations remain in the URP package.
Shader "Universal Render Pipeline/Particles/_Baked_Unlit"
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
        [HideInInspector] _MaterialProfile("Material Profile", Float) = 3

        [MainTexture] [NoScaleOffset] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        [NoScaleOffset] _BumpMap("Normal Map", 2D) = "bump" {}
        [HDR] _EmissionColor("Color", Color) = (0,0,0)
        [NoScaleOffset] _EmissionMap("Emission", 2D) = "white" {}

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
        // Source editor/obsolete/static-only declaration: _Blend("__mode", Float) = 0.0
        [HideInInspector] _Cull("__cull", Float) = 2.0
        // Source editor/obsolete/static-only declaration: [ToggleUI] _AlphaClip("__clip", Float) = 0.0
        [HideInInspector] _BlendOp("__blendop", Float) = 0.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0

        // Particle specific
        // Source editor/obsolete/static-only declaration: _ColorMode("_ColorMode", Float) = 0.0
        [HideInInspector] _BaseColorAddSubDiff("_ColorMode", Vector) = (0,0,0,0)
        // Source editor/obsolete/static-only declaration: [ToggleOff] _FlipbookBlending("__flipbookblending", Float) = 0.0
        [ToggleUI] _SoftParticlesEnabled("Soft Particles", Float) = 0.0
        [ToggleUI] _CameraFadingEnabled("Camera Fading", Float) = 0.0
        [ToggleUI] _DistortionEnabled("Distortion", Float) = 0.0
        [HideInInspector] _SoftParticleFadeParams("__softparticlefadeparams", Vector) = (0,0,0,0)
        [HideInInspector] _CameraFadeParams("__camerafadeparams", Vector) = (0,0,0,0)
        [HideInInspector] _DistortionStrengthScaled("Distortion Strength Scaled", Float) = 0.1

        // Editmode props
        // Source editor/obsolete/static-only declaration: _QueueOffset("Queue offset", Float) = 0.0

        // ObsoleteProperties
        // Source editor/obsolete/static-only declaration: [HideInInspector] _FlipbookMode("flipbook", Float) = 0
        // Source editor/obsolete/static-only declaration: [HideInInspector] _Mode("mode", Float) = 0
        // Source editor/obsolete/static-only declaration: [HideInInspector] _Color("color", Color) = (1,1,1,1)
        // Bake-owned bindings. Source surface maps remain independent of Atlas.
        [HideInInspector] _payload("Particle Payload", 2DArray) = "black" {} // WXPB-GENERATED:Payload:0
        [HideInInspector] _MainTex("Atlas UV Reference", 2D) = "white" {}
        [HideInInspector] _WXPBScaleBias("Baked Decode", Vector) = (0,1,0,0) // WXPB-GENERATED:ScaleBias:1
        [HideInInspector] _WXPBAtlasSampling("Source Atlas Sampling", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasSampling:0
        [HideInInspector] _WXPBAtlasLod("Source Atlas LOD", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasLod:0
        [HideInInspector] _WXPBEmissionAtlasLod("EmissionAtlasLod", Vector) = (0,0,0,0) // WXPB-GENERATED:EmissionAtlasLod:0
        [HideInInspector] _WXPBEmissionAtlasPixels("EmissionAtlasPixels", Vector) = (0,0,0,0) // WXPB-GENERATED:EmissionAtlasPixels:0
        [HideInInspector] _WXPBEmissionAtlasSampling("EmissionAtlasSampling", Vector) = (0,0,0,0) // WXPB-GENERATED:EmissionAtlasSampling:0
        [HideInInspector] _WXPBEmissionAtlasSize("EmissionAtlasSize", Vector) = (0,0,0,0) // WXPB-GENERATED:EmissionAtlasSize:0
        [HideInInspector] _WXPBNormalAtlasLod("NormalAtlasLod", Vector) = (0,0,0,0) // WXPB-GENERATED:NormalAtlasLod:0
        [HideInInspector] _WXPBNormalAtlasPage("NormalAtlasPage", 2D) = "white" {} // WXPB-GENERATED:NormalAtlasPage:0
        [HideInInspector] _WXPBNormalAtlasPixels("NormalAtlasPixels", Vector) = (0,0,0,0) // WXPB-GENERATED:NormalAtlasPixels:0
        [HideInInspector] _WXPBNormalAtlasSampling("NormalAtlasSampling", Vector) = (0,0,0,0) // WXPB-GENERATED:NormalAtlasSampling:0
        [HideInInspector] _WXPBNormalAtlasSize("NormalAtlasSize", Vector) = (0,0,0,0) // WXPB-GENERATED:NormalAtlasSize:0
        [HideInInspector] _WXPBAtlasPixels("Source Atlas Pixels", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasPixels:0
        [HideInInspector] _WXPBAtlasSize("Logical Atlas Size", Vector) = (0,0,0,0) // WXPB-GENERATED:AtlasSize:0
        [HideInInspector] _WXPBScreenSize("Source Screen Size Limits", Vector) = (-1,-1,0,0) // WXPB-GENERATED:ScreenSize:0
        // Source textures use their own samplers, not Atlas filtering.
        // Old simplified-fragment aliases are not native URP surface inputs.
        // _TintColor("Legacy Particle Tint", Color) = (0.5,0.5,0.5,0.5)
        // _InvFade("Legacy Soft Particles Factor", Range(0.01,3)) = 1
        // [HideInInspector] _MaterialProfile("Material Profile", Float) = 0
        // [HideInInspector] _WXPBAtlasSampling("Source Atlas Sampling", Vector) = (0,0,0,0)
        // [HideInInspector] _WXPBAtlasLod("Source Atlas LOD", Vector) = (0,0,0,0)

        [HideInInspector] _ColorMask("Color Mask", Float) = 15
        [HideInInspector] _WXPBVertexColorEnabled("Source Color Stream", Float) = 1 // WXPB-GENERATED:VertexColorEnabled:0
        _NoiseTex("Noise Texture", 2D) = "white" {} // WXPB-GENERATED:NoiseTex:0
        _NoiseStrength("Noise Strength", Range(0,1)) = 0 // WXPB-GENERATED:NoiseStrength:1

    }

    HLSLINCLUDE
    // Shader-only rollout switch: 0 = uniform declarations, 1 = generated CBUFFER.
    // The pilot now defaults to the generated CBUFFER path.
    #define WXPB_USE_PLAYBACK_CBUFFER 1

    // This adapter also accepts the existing MeshRendererInternal vertex input.
    #define WXPB_URP_MESH_INPUT 1

    //Particle shaders rely on "write" to CB syntax which is not supported by DXC
    #pragma never_use_dxc

    ENDHLSL

    SubShader
    {
        // URP 12 introduced the particle DepthOnly and DepthNormals passes used below.
        // The upstream Shader version in the header is not the package requirement.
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
            "DisableBatching" = "True"
            "WXPBMeshInputContract" = "MeshVtf"
        }

        // ------------------------------------------------------------------
        //  Forward pass.
        Pass
        {
            Name "ForwardLit"

            // -------------------------------------
            // Render State Commands
            BlendOp[_BlendOp]
            Blend[_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
            ZWrite[_ZWrite]
            Cull[_Cull]
            AlphaToMask[_AlphaToMask]

            ColorMask [_ColorMask]
            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER WXPB_TRAIL_INPUT
            #include "../../Includes/WXPBShaderProperties.generated.hlsl"
            #pragma shader_feature_local _ NOISE_ON

            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBParticlesLitVertex
            #pragma fragment WXPBParticlesLitFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _EMISSION

            // -------------------------------------
            // Particle Keywords
            #pragma shader_feature_local _FLIPBOOKBLENDING_ON
            #pragma shader_feature_local _SOFTPARTICLES_ON
            #pragma shader_feature_local _FADING_ON
            #pragma shader_feature_local _DISTORTION_ON
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _ _ALPHAPREMULTIPLY_ON _ALPHAMODULATE_ON
            #pragma shader_feature_local_fragment _ _COLOROVERLAY_ON _COLORCOLOR_ON _COLORADDSUBDIFF_ON

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            // DOTS is not the generated MeshRenderer topology.

            // Native particle procedural instancing is not VTF topology.

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
            #include_with_pragmas "../../Includes/BakedParticleSurfaceAtlas.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesUnlitForwardPass.hlsl"

            #include "../../Includes/BakedUrpParticlesLitVertex.hlsl"
            #include "../../Includes/BakedNoise.hlsl"
            WXPB_DECLARE_NOISE_STRENGTH;

            VaryingsParticle WXPBParticlesLitVertex(WXPBParticlesLitAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                AttributesParticle source;
                if (!WXPBFillParticlesLitAttributes(input, source))
                {
                    VaryingsParticle empty = (VaryingsParticle)0;
                    empty.clipPos = float4(0,0,-1,1);
                    return empty;
                }
                return vertParticleUnlit(source);
            }

            half4 WXPBParticlesLitFragment(VaryingsParticle input) : SV_Target
            {
                half4 color = fragParticleUnlit(input);
                #if defined(NOISE_ON)
                    float2 atlasUV = (input.texcoord * WXPB_PROP_ATLAS_PIXELS.zw + WXPB_PROP_ATLAS_PIXELS.xy) / WXPB_PROP_ATLAS_SIZE.xy;
                    half3 overlay = WXPBApplyNoiseOverlay(half3(0,0,0), atlasUV, WXPB_PROP_TIME_PARAM.z, WXPB_PROP_NOISE_STRENGTH);
                    #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                        // Preserve the existing overlay-before-fog behavior.
                        overlay *= ComputeFogIntensity(InitializeInputDataFog(float4(input.positionWS.xyz, 1), input.positionWS.w));
                    #endif
                    color.rgb += overlay;
                #endif
                return color;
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
            #include "../../Includes/WXPBShaderProperties.generated.hlsl"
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
            // Native particle procedural instancing is not VTF topology.
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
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
                if (!WXPBReconstructParticlesLitVertex(input, source.vertex.xyz, normal, tangent, uv, color))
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
                return DepthOnlyVertex(source);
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
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER WXPB_TRAIL_INPUT
            #include "../../Includes/WXPBShaderProperties.generated.hlsl"
            #pragma exclude_renderers gles3 glcore
            #pragma target 4.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBParticlesDepthNormalsVertex
            #pragma fragment DepthNormalsFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ _NORMALMAP
            #pragma shader_feature_local _ _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _COLOROVERLAY_ON _COLORCOLOR_ON _COLORADDSUBDIFF_ON

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT // forward-only variant

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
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
                if (!WXPBReconstructParticlesLitVertex(input, source.vertex.xyz, source.normal, source.tangent, uv, color))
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
                return DepthNormalsVertex(source);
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
            #include "../../Includes/WXPBShaderProperties.generated.hlsl"
            #define PARTICLES_EDITOR_META_PASS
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
            // Native particle procedural instancing is not VTF topology.
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
            #include_with_pragmas "../../Includes/BakedParticleSurfaceAtlas.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesEditorPass.hlsl"

            #include "../../Includes/BakedUrpParticlesLitVertex.hlsl"

            VaryingsParticle WXPBParticlesEditorVertex(WXPBParticlesLitAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                AttributesParticle source;
                if (!WXPBFillParticlesLitAttributes(input, source))
                {
                    VaryingsParticle empty = (VaryingsParticle)0;
                    empty.clipPos = float4(0,0,-1,1);
                    return empty;
                }
                return vertParticleEditor(source);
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
            #include "../../Includes/WXPBShaderProperties.generated.hlsl"
            #define PARTICLES_EDITOR_META_PASS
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
            // Native particle procedural instancing is not VTF topology.
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #pragma shader_feature_local_fragment WXPB_PARTICLE_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_PACKED_ATLAS
            #pragma shader_feature_local_fragment _ WXPB_BASE_ATLAS_ARRAY
            #include_with_pragmas "../../Includes/BakedParticleSurfaceAtlas.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Particles/ParticlesEditorPass.hlsl"

            #include "../../Includes/BakedUrpParticlesLitVertex.hlsl"

            VaryingsParticle WXPBParticlesEditorVertex(WXPBParticlesLitAttributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                AttributesParticle source;
                if (!WXPBFillParticlesLitAttributes(input, source))
                {
                    VaryingsParticle empty = (VaryingsParticle)0;
                    empty.clipPos = float4(0,0,-1,1);
                    return empty;
                }
                return vertParticleEditor(source);
            }
            ENDHLSL
        }
    }
    CustomEditor "ParticleBaker.Editor.BakedUrpShaderGUI"


    Fallback Off
}
