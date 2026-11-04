// Particule néon : point lumineux procédural (aucune texture), additif, couleur multipliée en HDR.
Shader "SimonArcade/NeonParticle"
{
    Properties
    {
        _Intensity ("Intensité HDR", Float) = 3
        _Core ("Taille du coeur", Range(0.01, 1)) = 0.18
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
                float _Core;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.color = input.color;
                o.uv = input.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float d = length(i.uv - 0.5) * 2.0;
                float core = 1.0 - smoothstep(0.0, _Core, d);
                float glow = pow(saturate(1.0 - d), 2.5) * 0.6;
                float energy = (core + glow) * i.color.a;
                return half4(i.color.rgb * energy * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
}
