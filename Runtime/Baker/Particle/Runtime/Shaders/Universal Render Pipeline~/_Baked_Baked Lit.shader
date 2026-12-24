// Adapted for ParticleBaker from Unity URP 14.0.12, Shaders/BakedLit.shader.

// Adapted from the official URP 14.0.12 Shader. Surface/Pass implementations remain in the URP package.
// _Baked_ is the playback prefix; Baked Lit is the native GI surface name, not a second bake.
Shader "Universal Render Pipeline/_Baked_Baked Lit"
{
    Properties
    {
        [MainTexture] [NoScaleOffset] _BaseMap("Texture", 2D) = "white" {}
        [MainColor]   _BaseColor("Color", Color) = (1, 1, 1, 1)
        _Cutoff("AlphaCutout", Range(0.0, 1.0)) = 0.5
        [NoScaleOffset] _BumpMap("Normal Map", 2D) = "bump" {}

        // BlendMode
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

        Tags
        {
            "RenderType" = "Opaque"
            "IgnoreProjector" = "True"
            "RenderPipeline" = "UniversalPipeline"
            "DisableBatching" = "True"
        }
        LOD 100

        // -------------------------------------
        // Render State Commands
        Blend [_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
        ZWrite [_ZWrite]
        Cull [_Cull]

        Pass
        {
            Name "BakedLit"
            Tags
            {
                "LightMode" = "UniversalForwardOnly"
            }

            // -------------------------------------
            // Render State Commands
            AlphaToMask[_AlphaToMask]

            BlendOp [_BlendOp]
            ColorMask [_ColorMask]
            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBBakedLitForwardPassVertex
            #pragma fragment WXPBBakedLitForwardPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ALPHAMODULATE_ON

            // -------------------------------------
            // Universal Pipeline keywords
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            // URP 14 (Unity 2022.2+) adds rendering-layer keyword pragmas; URP 12 has no such file.
            #if UNITY_VERSION >= 202220
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #endif

            // -------------------------------------
            // Unity defined keywords


            #pragma multi_compile_fog
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            // Lighting include is needed because of GI
            #include "Packages/com.unity.render-pipelines.universal/Shaders/BakedLitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/BakedLitForwardPass.hlsl"
            #include "../Includes/BakedUrpSurfaceVertex.hlsl"

            Varyings WXPBBakedLitForwardPassVertex(WXPBSurfaceAttributes input)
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
                Varyings output = BakedLitForwardPassVertex(source);

                output.uv0AndFogCoord.xy = uv; // Row3 already applied BaseMap ST.

                return output;
            }

            #if defined(UNIVERSAL_WRITE_RENDERING_LAYERS_PRAGMAS_INCLUDED)
            void WXPBBakedLitForwardPassFragment(Varyings input, out half4 color : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                    , out float4 renderingLayers : SV_Target1
                #endif
            )
            {
                BakedLitForwardPassFragment(input, color
                    #ifdef _WRITE_RENDERING_LAYERS
                        , renderingLayers
                    #endif
                );
            }
            #else
            // URP 12's BakedLitForwardPassFragment returns the target colour instead of using out parameters.
            half4 WXPBBakedLitForwardPassFragment(Varyings input) : SV_Target
            {
                return BakedLitForwardPassFragment(input);
            }
            #endif

            ENDHLSL
        }

        Pass
        {
            Tags
            {
                "LightMode" = "DepthOnly"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            ColorMask R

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

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/BakedLitInput.hlsl"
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

        // One DepthNormalsOnly entry for both Forward and Deferred normal prepasses.
        // Retain URP's first, Baked-Lit-specific implementation and its normal-map consumer;
        // omit the later same-name/same-LightMode generic geometry-normal pass.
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
            #pragma shader_feature_local _ _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON

            // -------------------------------------
            // Universal Pipeline keywords
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT // forward-only variant
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            // URP 14 (Unity 2022.2+) adds rendering-layer keyword pragmas; URP 12 has no such file.
            #if UNITY_VERSION >= 202220
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #endif

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/BakedLitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/BakedLitDepthNormalsPass.hlsl"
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
#if UNITY_VERSION >= 202220
                    empty.positionCS = float4(0,0,-1,1);
#else
                    // URP 12 names the Baked Lit DepthNormals SV_POSITION member 'vertex'.
                    empty.vertex = float4(0,0,-1,1);
#endif
                    return empty;
                }
                source.positionOS.w = 1;
                source.normalOS = normal;
                source.tangentOS = tangent;
                Varyings output = DepthNormalsVertex(source);

                output.uv = uv; // Row3 already applied BaseMap ST.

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
            #include "Packages/com.unity.render-pipelines.universal/Shaders/BakedLitInput.hlsl"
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
    CustomEditor "ParticleBaker.Editor.BakedUrpShaderGUI"


    Fallback Off
}
