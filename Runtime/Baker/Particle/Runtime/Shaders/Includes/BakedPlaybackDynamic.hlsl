#ifndef WXPB_BAKED_PLAYBACK_DYNAMIC_INCLUDED
#define WXPB_BAKED_PLAYBACK_DYNAMIC_INCLUDED

#include "WXPBShaderProperties.generated.hlsl"

// Unity owns allocation/upload; the independent C# layout owns the declaration.
// Keep the generated aliases above for existing consumers and non-pilot shaders.
#include "../../ShaderContracts/WXPBPlaybackDynamic.cs.hlsl"

#endif
