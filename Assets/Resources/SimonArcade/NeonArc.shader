// Arc néon vectoriel (quadrants de la roue, anneaux, onde de choc).
// UV.x suit l'arc (0 -> 1), UV.y traverse l'épaisseur (halo intérieur, bande, halo extérieur).
// Rendu additif en HDR : les valeurs > 1 alimentent le bloom de NeonPostFX.
Shader "SimonArcade/NeonArc"
{
    Properties
    {
        [HDR] _Color ("Couleur", Color) = (0, 1, 1, 1)
        _Lit ("Allumage (0 = repos, 1 = allumé)", Range(0, 1)) = 0
        _Intensity ("Intensité HDR", Float) = 1
        _Fill ("Remplissage le long de l'arc", Range(0, 1)) = 1
        _Band ("Bande (v intérieur, v extérieur)", Vector) = (0.25, 0.75, 0, 0)
        _FillAlpha ("Opacité du remplissage au repos", Float) = 0.12
        _RimWidth ("Largeur du liseré", Float) = 0.12
        _EndSoft ("Adoucissement des extrémités", Float) = 0.015
        _Alpha ("Opacité globale", Float) = 1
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
                float4 _Color;
                float _Lit;
                float _Intensity;
                float _Fill;
                float4 _Band;
                float _FillAlpha;
                float _RimWidth;
                float _EndSoft;
                float _Alpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float u = i.uv.x;
                float v = i.uv.y;
                float inner = _Band.x;
                float outer = _Band.y;
                float bandWidth = max(outer - inner, 1e-4);

                // Anti-crénelage indépendant de la résolution
                float aaV = fwidth(v) * 1.2;
                float aaU = fwidth(u) * 1.2;

                float inside = smoothstep(inner - aaV, inner + aaV, v) * (1.0 - smoothstep(outer - aaV, outer + aaV, v));

                // Halo : décroissance hors de la bande
                float distOut = max(inner - v, v - outer);
                float padding = max(max(inner, 1.0 - outer), 1e-4);
                float halo = (1.0 - inside) * pow(saturate(1.0 - distOut / padding), 3.0);

                // Liseré : surbrillance près des deux bords de la bande
                float edgeDist = min(v - inner, outer - v) / bandWidth;
                float rim = inside * (1.0 - smoothstep(0.0, _RimWidth, edgeDist));

                // Remplissage : léger au repos, plein quand le quadrant est allumé
                float fill = inside * lerp(_FillAlpha, 0.9, _Lit);

                float ends = smoothstep(0.0, _EndSoft + aaU, u) * smoothstep(0.0, _EndSoft + aaU, 1.0 - u);
                float filled = 1.0 - smoothstep(_Fill - aaU, _Fill + aaU, u);

                float energy = fill
                             + rim * lerp(0.85, 1.4, _Lit)
                             + halo * lerp(0.18, 0.75, _Lit);

                float boost = _Intensity * (1.0 + _Lit * 1.8);
                float3 col = _Color.rgb * energy * boost * ends * filled * _Alpha;
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
