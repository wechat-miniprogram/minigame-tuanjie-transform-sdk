// Adapted for ParticleBaker from Unity URP 14.0.12, Shaders/Unlit.shader.

// Adapted from the official URP 14.0.12 Shader. Surface/Pass implementations remain in the URP package.
Shader "Universal Render Pipeline/_Baked_Unlit"
{
    Properties
    {
        [MainTexture] [NoScaleOffset] _BaseMap("Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1, 1, 1, 1)
        _Cutoff("AlphaCutout", Range(0.0, 1.0)) = 0.5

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

        // ObsoleteProperties
        // Source editor/obsolete/static-only declaration: [HideInInspector] _MainTex("BaseMap", 2D) = "white" {}
        // Source editor/obsolete/static-only declaration: [HideInInspector] _Color("Base Color", Color) = (0.5, 0.5, 0.5, 1)
        // Source editor/obsolete/static-only declaration: [HideInInspector] _SampleGI("SampleGI", float) = 0.0 // needed from bakedlit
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
        PackageRequirements
        {
            "com.unity.render-pipelines.universal": "14.0.12"
            "com.unity.render-pipelines.core": "14.0.12"
        }
        HLSLINCLUDE
        #define WXPB_USE_PLAYBACK_CBUFFER 1
        ENDHLSL

        Tags
        {
            "RenderType" = "Opaque"
            "IgnoreProjector" = "True"
            "UniversalMaterialType" = "Unlit"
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
            Name "Unlit"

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
            #pragma vertex WXPBUnlitPassVertex
            #pragma fragment WXPBUnlitPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ALPHAMODULATE_ON

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitForwardPass.hlsl"
            #include "../Includes/BakedUrpSurfaceVertex.hlsl"

            Varyings WXPBUnlitPassVertex(WXPBSurfaceAttributes input)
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
                #if defined(DEBUG_DISPLAY)
                source.normalOS = normal;
                source.tangentOS = tangent;
                #endif
                Varyings output = UnlitPassVertex(source);

                output.uv = uv; // Row3 already applied BaseMap ST.

                return output;
            }

            void WXPBUnlitPassFragment(Varyings input, out half4 color : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                    , out float4 renderingLayers : SV_Target1
                #endif
            )
            {
                UnlitPassFragment(input, color
                    #ifdef _WRITE_RENDERING_LAYERS
                        , renderingLayers
                    #endif
                );
            }

            ENDHLSL
        }

        // Fill GBuffer data to prevent "holes", just in case someone wants to reuse GBuffer for non-lighting effects.
        // Deferred lighting is stenciled out.
        Pass
        {
            Name "GBuffer"
            Tags
            {
                "LightMode" = "UniversalGBuffer"
            }

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #pragma target 4.5

            // Deferred Rendering Path does not support the OpenGL-based graphics API:
            // Desktop OpenGL, OpenGL ES 3.0, WebGL 2.0.
            #pragma exclude_renderers gles3 glcore

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBUnlitPassVertex
            #pragma fragment UnlitPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ALPHAMODULATE_ON

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitGBufferPass.hlsl"
            #include "../Includes/BakedUrpSurfaceVertex.hlsl"

            Varyings WXPBUnlitPassVertex(WXPBSurfaceAttributes input)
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
                Varyings output = UnlitPassVertex(source);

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
            #include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitInput.hlsl"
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

            HLSLPROGRAM
            #pragma multi_compile_local _ WXPB_PARTICLE_ORDER
            #pragma target 3.5

            // -------------------------------------
            // Shader Stages
            #pragma vertex WXPBDepthNormalsVertex
            #pragma fragment DepthNormalsFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ALPHATEST_ON

            // -------------------------------------
            // Universal Pipeline keywords
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT // forward-only variant
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            // DOTS is not the generated MeshRenderer topology.

            // -------------------------------------
            // Includes
            #include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitDepthNormalsPass.hlsl"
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
                Varyings output = DepthNormalsVertex(source);
                #if defined(_ALPHATEST_ON)
                output.uv = uv; // Row3 already applied BaseMap ST.
                #endif
                return output;
            }
            ENDHLSL
        }

        // This pass it not used during regular rendering, only for lightmap baking.
        // Meta/lightmap generation is not an input of dynamic particle topology.
    }
    CustomEditor "ParticleBaker.Editor.BakedUrpShaderGUI"


    Fallback Off
}
