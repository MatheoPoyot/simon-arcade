// Fond néon : noir profond, lueur centrale, grille de points discrète qui pulse
// et onde circulaire déclenchée à chaque note (NeonBackground.Pulse).
Shader "SimonArcade/NeonBackground"
{
    Properties
    {
        _BaseColor ("Fond", Color) = (0.008, 0.01, 0.025, 1)
        _GlowColor ("Lueur centrale", Color) = (0.03, 0.06, 0.16, 1)
        _DotColor ("Points de grille", Color) = (0.25, 0.5, 1, 1)
        _GridSize ("Taille de grille (unités)", Float) = 0.6
        _DotRadius ("Rayon des points", Float) = 0.035
        _PulseColor ("Couleur d'impulsion", Color) = (0, 1, 1, 1)
        _Pulse ("Impulsion (0..1)", Float) = 0
        _RippleRadius ("Rayon de l'onde", Float) = 0
        _RippleAlpha ("Opacité de l'onde", Float) = 0
        _Center ("Centre (monde)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Background" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _GlowColor;
                float4 _DotColor;
                float _GridSize;
                float _DotRadius;
                float4 _PulseColor;
                float _Pulse;
                float _RippleRadius;
                float _RippleAlpha;
                float4 _Center;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 worldPos : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.worldPos = world.xy;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.worldPos - _Center.xy;
                float r = length(p);

                // Lueur bleu nuit derrière la roue
                float glow = exp(-r * r * 0.045);
                float3 col = lerp(_BaseColor.rgb, _GlowColor.rgb, glow);

                // Grille de points, plus visible près du centre
                float2 cell = frac(i.worldPos / _GridSize) - 0.5;
                float d = length(cell) * _GridSize;
                float aa = fwidth(d) * 1.5;
                float dotMask = 1.0 - smoothstep(_DotRadius - aa, _DotRadius + aa, d);
                float dotFade = saturate(1.0 - r / 9.0);
                col += _DotColor.rgb * dotMask * dotFade * (0.07 + _Pulse * 0.35);

                // Onde circulaire qui traverse la grille
                float ring = exp(-pow((r - _RippleRadius) * 3.0, 2.0)) * _RippleAlpha;
                col += _PulseColor.rgb * ring * (0.12 + dotMask * 0.8);

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
