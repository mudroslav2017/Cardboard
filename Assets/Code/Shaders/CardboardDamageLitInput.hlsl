#ifndef CARDBOARD_DAMAGE_LIT_INPUT_INCLUDED
#define CARDBOARD_DAMAGE_LIT_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"

#if defined(_CARDBOARD_DAMAGE)
    TEXTURE2D(_GearHoleMask);
    SAMPLER(sampler_GearHoleMask);

    half4 CardboardSampleAlbedoAlpha(float2 uv, TEXTURE2D_PARAM(albedoMap, albedoSampler), float4 albedoST)
    {
        // A hit is in mesh UVs, regardless of the scale and offset of a facial expression.
        float2 maskUV = (uv - albedoST.zw) / albedoST.xy;
        clip(0.5h - SAMPLE_TEXTURE2D(_GearHoleMask, sampler_GearHoleMask, maskUV).r);
        return SampleAlbedoAlpha(uv, TEXTURE2D_ARGS(albedoMap, albedoSampler));
    }

    #define SampleAlbedoAlpha(uv, textureAndSampler) CardboardSampleAlbedoAlpha(uv, textureAndSampler, _BaseMap_ST)
#endif

#include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"

// URP auxiliary passes only interpolate albedo UVs for alpha-tested materials.
// Define this after reading SurfaceInput so its base-alpha test still uses the original material keyword.
#if defined(CARDBOARD_DAMAGE_AUXILIARY_PASS) && defined(_CARDBOARD_DAMAGE) && !defined(_ALPHATEST_ON)
    #define _ALPHATEST_ON
#endif

#endif
