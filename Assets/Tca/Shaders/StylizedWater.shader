Shader "Custom/URP/StylizedWater"
{
    Properties
    {
        _ShallowColor ("Shallow Water Color", Color) = (0.16, 0.72, 0.76, 0.48)
        _DeepColor ("Deep Water Color", Color) = (0.04, 0.32, 0.58, 0.90)
        _FoamColor ("Shoreline Foam Color", Color) = (0.94, 0.98, 1.0, 0.68)
        _DepthMax ("Depth Gradient Distance", Float) = 7.0
        _EdgeFade ("Shoreline Edge Fade", Float) = 1.1
        _FoamDistance ("Foam Distance", Float) = 0.45
        _FoamCutoff ("Foam Noise Cutoff", Range(0.1, 0.9)) = 0.45
        _WaveSpeed ("Wave Speed", Float) = 0.55
        _WaveHeight ("Wave Height", Float) = 0.0
        _WaveFrequency ("Wave Frequency", Float) = 0.25
        _RippleScale ("Ripple Scale", Float) = 0.28
        _Smoothness ("Water Smoothness", Range(0.1, 1.0)) = 0.85
        _FresnelPower ("Fresnel Power", Range(1.0, 8.0)) = 4.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "WaterForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                float fogCoord : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                float _DepthMax;
                float _EdgeFade;
                float _FoamDistance;
                float _FoamCutoff;
                float _WaveSpeed;
                float _WaveHeight;
                float _WaveFrequency;
                float _RippleScale;
                half _Smoothness;
                float _FresnelPower;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);

                float t = _Time.y * _WaveSpeed;
                float wave1 = sin(posWS.x * _WaveFrequency + t);
                float wave2 = cos(posWS.z * (_WaveFrequency * 0.83) + t * 1.17);
                posWS.y += (wave1 + wave2) * 0.5 * _WaveHeight;

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.fogCoord = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 posWS = input.positionWS;
                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 1e-5);

                // Scene depth vs water surface depth
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float surfaceEyeDepth = input.screenPos.w;
                float hasDepth = step(0.0001, rawDepth);
                float waterDepth = hasDepth > 0.5 ? max(0.0, sceneEyeDepth - surfaceEyeDepth) : _DepthMax;

                float depthFactor = saturate(waterDepth / max(_DepthMax, 0.01));
                half4 waterColor = lerp(_ShallowColor, _DeepColor, depthFactor);

                // Dual-scrolling procedural ripple normal
                float t = _Time.y * _WaveSpeed * 0.45;
                float2 uvA = posWS.xz * _RippleScale + float2(t, t * 0.7);
                float2 uvB = posWS.xz * (_RippleScale * 1.37) + float2(-t * 0.8, t * 0.5);

                float nA = ValueNoise(uvA);
                float nB = ValueNoise(uvB);
                float eps = 0.15;
                float dx = (ValueNoise(uvA + float2(eps, 0)) - nA) + (ValueNoise(uvB + float2(eps, 0)) - nB);
                float dz = (ValueNoise(uvA + float2(0, eps)) - nA) + (ValueNoise(uvB + float2(0, eps)) - nB);

                float3 normalWS = normalize(float3(-dx * 0.22, 1.0, -dz * 0.22));
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(posWS);

                // Lighting & sun specular (preserve saturated water tint)
                Light mainLight = GetMainLight();
                float NdotL = saturate(dot(normalWS, mainLight.direction));
                float3 halfVec = normalize(mainLight.direction + viewDirWS);
                float specPower = exp2(6.0 * _Smoothness + 2.0);
                float spec = pow(saturate(dot(normalWS, halfVec)), specPower) * _Smoothness;

                float fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), _FresnelPower);
                half3 skyTint = half3(0.45, 0.74, 0.92);

                half3 litColor = waterColor.rgb * (0.76 + 0.30 * NdotL * mainLight.color);
                litColor = lerp(litColor, skyTint, fresnel * 0.28);
                litColor += mainLight.color * spec * 0.70;

                // Soft shoreline fade so the water blends seamlessly into wet sand
                float edgeFade = hasDepth > 0.5 ? smoothstep(0.0, max(_EdgeFade, 0.05), waterDepth) : 1.0;

                // Soft anti-aliased shoreline foam
                float foamNoise = ValueNoise(posWS.xz * 0.85 + float2(t * 0.8, -t * 0.5));
                float wavePulse = sin(waterDepth * 7.0 - _Time.y * 2.0) * 0.08;
                float shoreMask = (1.0 - saturate((waterDepth + wavePulse) / max(_FoamDistance, 0.01))) * hasDepth;
                float foamVal = shoreMask + (foamNoise - 0.5) * 0.35;
                float foam = smoothstep(_FoamCutoff - 0.12, _FoamCutoff + 0.12, foamVal) * smoothstep(0.0, 0.08, waterDepth) * saturate(shoreMask * 1.4);

                half3 finalRGB = lerp(litColor, _FoamColor.rgb, foam * _FoamColor.a);
                half baseAlpha = waterColor.a * edgeFade;
                half finalAlpha = saturate(max(baseAlpha, foam * _FoamColor.a * 0.85));
                finalRGB = MixFog(finalRGB, input.fogCoord);

                return half4(finalRGB, finalAlpha);
            }
            ENDHLSL
        }
    }
}
