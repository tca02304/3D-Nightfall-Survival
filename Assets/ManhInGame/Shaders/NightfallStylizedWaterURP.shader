Shader "Nightfall/URP/StylizedLakeWater"
{
    Properties
    {
        _ShallowColor ("Shallow Water Color", Color) = (0.18, 0.72, 0.74, 0.76)
        _DeepColor ("Deep Water Color", Color) = (0.04, 0.24, 0.36, 0.94)
        _FoamColor ("Shore Foam Color", Color) = (0.90, 0.96, 0.98, 0.88)
        _SpecularColor ("Sun Specular Color", Color) = (1.0, 0.97, 0.88, 1.0)
        _DepthMaxDistance ("Depth Color Distance", Range(0.5, 12.0)) = 3.6
        _FoamDistance ("Shore Foam Distance", Range(0.05, 2.5)) = 0.65
        _FoamNoiseScale ("Foam Noise Scale", Range(0.5, 12.0)) = 2.6
        _WaveSpeed ("Wave Speed", Range(0.05, 3.0)) = 0.75
        _WaveScale ("Wave Scale", Range(0.05, 2.0)) = 0.38
        _WaveHeight ("Vertex Wave Height", Range(0.0, 0.25)) = 0.055
        _NormalStrength ("Surface Ripple Strength", Range(0.0, 1.0)) = 0.35
        _FresnelPower ("Fresnel Power", Range(0.5, 8.0)) = 3.2
        _Smoothness ("Specular Sharpness", Range(8.0, 256.0)) = 96.0
        _MinAlpha ("Minimum Opacity", Range(0.2, 0.95)) = 0.68
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                half4 _SpecularColor;
                float _DepthMaxDistance;
                float _FoamDistance;
                float _FoamNoiseScale;
                float _WaveSpeed;
                float _WaveScale;
                float _WaveHeight;
                float _NormalStrength;
                float _FresnelPower;
                float _Smoothness;
                float _MinAlpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
                float  edgeMask   : TEXCOORD4;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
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

            float FbmWater(float2 p)
            {
                float v = 0.0;
                v += 0.55 * ValueNoise(p);
                v += 0.30 * ValueNoise(p * 2.13 + float2(13.7, 7.1));
                v += 0.15 * ValueNoise(p * 4.27 + float2(-5.3, 19.4));
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);

                // Smooth organic lake surface ripples (attenuated near outer rim to prevent shore seams).
                float t = _Time.y * _WaveSpeed;
                float2 wp = posWS.xz * _WaveScale;
                float w1 = sin(wp.x * 1.4 + t * 1.3 + cos(wp.y * 0.9 - t * 0.8));
                float w2 = cos(wp.y * 1.7 - t * 1.1 + sin(wp.x * 1.1 + t * 0.6));
                float2 centeredUv = (IN.uv - 0.5) * 2.0;
                float radialDist = length(centeredUv);
                float edgeAtten = saturate(1.0 - smoothstep(0.78, 1.0, radialDist));

                posWS.y += (w1 * 0.55 + w2 * 0.45) * _WaveHeight * edgeAtten;

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.screenPos = ComputeScreenPos(OUT.positionCS);
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                OUT.edgeMask = radialDist;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y * _WaveSpeed;
                float2 worldXZ = IN.positionWS.xz;

                // Dual scrolling procedural wave normals for shimmering surface detail.
                float2 uvA = worldXZ * (_WaveScale * 1.25) + float2(t * 0.18, t * 0.12);
                float2 uvB = worldXZ * (_WaveScale * 2.05) + float2(-t * 0.14, t * 0.21);
                float hC = FbmWater(uvA) * 0.6 + FbmWater(uvB) * 0.4;
                float hX = FbmWater(uvA + float2(0.08, 0.0)) * 0.6 + FbmWater(uvB + float2(0.08, 0.0)) * 0.4;
                float hZ = FbmWater(uvA + float2(0.0, 0.08)) * 0.6 + FbmWater(uvB + float2(0.0, 0.08)) * 0.4;

                float3 normalWS = normalize(float3(
                    (hC - hX) * 6.5 * _NormalStrength,
                    1.0,
                    (hC - hZ) * 6.5 * _NormalStrength
                ));

                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float ndotv = saturate(dot(normalWS, viewDirWS));
                float fresnel = pow(1.0 - ndotv, _FresnelPower);

                // Scene depth calculation (graceful fallback if depth texture is off on low quality presets).
                float2 screenUV = IN.screenPos.xy / max(0.0001, IN.screenPos.w);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float surfaceEyeDepth = IN.screenPos.w;
                float waterDepth = sceneEyeDepth - surfaceEyeDepth;

                // Detect valid depth sample; fall back to smooth radial basin depth when unavailable.
                bool hasValidDepth = (rawDepth > 0.00001 && rawDepth < 0.99999 && waterDepth >= 0.0 && waterDepth < 80.0);
                float fallbackDepth = saturate(1.0 - IN.edgeMask) * _DepthMaxDistance;
                float effectiveDepth = hasValidDepth ? waterDepth : fallbackDepth;

                float depthFactor = saturate(effectiveDepth / max(0.05, _DepthMaxDistance));
                half4 waterCol = lerp(_ShallowColor, _DeepColor, smoothstep(0.0, 1.0, depthFactor));

                // Subtle underwater caustic shimmer in shallower water.
                float caustic = smoothstep(0.55, 0.88, hC) * (1.0 - depthFactor * 0.75) * 0.14;
                waterCol.rgb += half3(0.22, 0.48, 0.52) * caustic;

                // Main directional light diffuse + crisp specular sparkle + ambient sky bounce.
                Light mainLight = GetMainLight();
                float3 lightDir = normalize(mainLight.direction);
                float ndotl = saturate(dot(normalWS, lightDir) * 0.5 + 0.5);
                float3 halfVec = normalize(lightDir + viewDirWS);
                float spec = pow(saturate(dot(normalWS, halfVec)), _Smoothness) * 0.85;

                half3 ambient = SampleSH(normalWS);
                half3 skyTint = lerp(ambient, half3(0.45, 0.68, 0.82) * max(0.25, mainLight.color.r + 0.25), 0.35);

                half3 litColor = waterCol.rgb * (ambient * 0.55 + mainLight.color * (0.45 + 0.55 * ndotl));
                litColor = lerp(litColor, skyTint, fresnel * 0.52);
                litColor += _SpecularColor.rgb * mainLight.color * spec;

                // Soft organic shoreline foam where water meets terrain.
                float foamNoise = FbmWater(worldXZ * _FoamNoiseScale + float2(t * 0.12, -t * 0.09));
                float shoreMask = 1.0 - saturate(effectiveDepth / max(0.05, _FoamDistance));
                float foamRibbon = smoothstep(0.32, 0.68, shoreMask + (foamNoise - 0.45) * 0.55) * shoreMask;
                litColor = lerp(litColor, _FoamColor.rgb * (ambient * 0.5 + mainLight.color * 0.65), foamRibbon * _FoamColor.a);

                float alpha = saturate(max(_MinAlpha, waterCol.a));
                alpha = saturate(lerp(alpha, 0.96, fresnel * 0.45 + foamRibbon * 0.35));
                // Gentle alpha feather right at the very edge of the water mesh so borders never look harsh.
                alpha *= saturate(1.0 - smoothstep(0.95, 1.0, IN.edgeMask));

                litColor = MixFog(litColor, IN.fogFactor);
                return half4(litColor, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
