#ifndef CARDBOARD_DAMAGE_LIT_INPUT_INCLUDED
#define CARDBOARD_DAMAGE_LIT_INPUT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInput.hlsl"

#if defined(_CARDBOARD_DAMAGE)
    TEXTURE2D(_GearHoleMask);
    SAMPLER(sampler_GearHoleMask);
#endif

#if defined(_CARDBOARD_CREASES)
    TEXTURE2D(_CardboardCreaseMask);
    SAMPLER(sampler_CardboardCreaseMask);
#endif

#if defined(_CARDBOARD_DAMAGE) || defined(_CARDBOARD_CREASES)
    half4 CardboardSampleAlbedoAlpha(float2 uv, TEXTURE2D_PARAM(albedoMap, albedoSampler), float4 albedoST)
    {
        // A hit is in mesh UVs, regardless of the scale and offset of a facial expression.
        float2 maskUV = (uv - albedoST.zw) / albedoST.xy;
#if defined(_CARDBOARD_DAMAGE)
        clip(0.5h - SAMPLE_TEXTURE2D(_GearHoleMask, sampler_GearHoleMask, maskUV).r);
#endif
        half4 color = SampleAlbedoAlpha(uv, TEXTURE2D_ARGS(albedoMap, albedoSampler));
#if defined(_CARDBOARD_CREASES)
        half2 fold = SAMPLE_TEXTURE2D(_CardboardCreaseMask, sampler_CardboardCreaseMask, maskUV).rg;
        color.rgb = lerp(color.rgb * (1.0h - fold.r * 0.53h), half3(0.86h, 0.72h, 0.54h), fold.g * 0.54h);
#endif
        return color;
    }

    #define SampleAlbedoAlpha(uv, textureAndSampler) CardboardSampleAlbedoAlpha(uv, textureAndSampler, _BaseMap_ST)
#endif

#include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"

// URP auxiliary passes only interpolate albedo UVs for alpha-tested materials.
// Define this after reading SurfaceInput so its base-alpha test still uses the original material keyword.
#if defined(CARDBOARD_DAMAGE_AUXILIARY_PASS) && defined(_CARDBOARD_DAMAGE) && !defined(_ALPHATEST_ON)
    #define _ALPHATEST_ON 1
#endif

#endif
