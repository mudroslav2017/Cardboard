Shader "Cardboard/Workshop Fluid Sprite"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float2 samplePosition = input.uv * 2 - 1;
                float alpha = 1 - smoothstep(.60, 1, length(samplePosition));
                half glint = saturate(1 - length((samplePosition - float2(-.26, .23)) * 1.8)) * .74;
                return half4(lerp(input.color.rgb, half3(.88, .98, 1), glint), alpha * input.color.a);
            }
            ENDHLSL
        }
    }
}
