Shader "Custom/URP/StylizedGrass"
{
    Properties
    {
        _BottomColor ("Base Color", Color) = (0.20, 0.44, 0.15, 1)
        _TipColor ("Tip Color", Color) = (0.44, 0.70, 0.22, 1)
        _WindSpeed ("Wind Speed", Float) = 2.0
        _WindStrength ("Wind Strength", Float) = 0.22
        _FadeStart ("Fade Start Distance", Float) = 82.0
        _FadeEnd ("Fade End Distance", Float) = 112.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Cull Off

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float fogCoord : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BottomColor;
                half4 _TipColor;
                float _WindSpeed;
                float _WindStrength;
                float _FadeStart;
                float _FadeEnd;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);

                float distToCam = distance(posWS.xz, _WorldSpaceCameraPos.xz);
                float distScale = 1.0 - smoothstep(_FadeStart, _FadeEnd, distToCam);
                float3 localPos = input.positionOS.xyz;
                localPos.y *= distScale;
                posWS = TransformObjectToWorld(localPos);

                float swayPhase = _Time.y * _WindSpeed + posWS.x * 0.38 + posWS.z * 0.29;
                float sway = (sin(swayPhase) + 0.45 * cos(swayPhase * 1.7)) * _WindStrength * (input.uv.y * input.uv.y) * distScale;
                posWS.x += sway;
                posWS.z += sway * 0.6;

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.uv = input.uv;
                output.fogCoord = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float patch = Hash21(floor(input.positionWS.xz * 0.25));
                half3 baseCol = _BottomColor.rgb;
                half3 tipCol = _TipColor.rgb * lerp(0.9, 1.12, patch);
                half3 albedo = lerp(baseCol, tipCol, saturate(input.uv.y));

                Light mainLight = GetMainLight();
                float wrapNdotL = saturate(dot(float3(0, 1, 0), mainLight.direction) * 0.5 + 0.5);
                half3 ambient = SampleSH(half3(0, 1, 0));

                half3 color = albedo * (ambient * 0.65 + mainLight.color * (0.45 + 0.55 * wrapNdotL));
                color = MixFog(color, input.fogCoord);
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
