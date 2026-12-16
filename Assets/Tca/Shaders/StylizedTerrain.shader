Shader "Custom/URP/StylizedTerrain"
{
    Properties
    {
        _SandColor ("Sand Color", Color) = (0.86, 0.78, 0.56, 1)
        _WetSandColor ("Wet Sand Color", Color) = (0.68, 0.59, 0.41, 1)
        _GrassColorA ("Grass Primary", Color) = (0.24, 0.50, 0.18, 1)
        _GrassColorB ("Grass Secondary", Color) = (0.34, 0.58, 0.21, 1)
        _GrassMeadowColor ("Meadow Accent", Color) = (0.43, 0.62, 0.22, 1)
        _RockColor ("Rock Color", Color) = (0.44, 0.45, 0.47, 1)
        _DarkRockColor ("Dark Rock Color", Color) = (0.31, 0.32, 0.35, 1)
        _SnowColor ("High Peak Color", Color) = (0.85, 0.88, 0.90, 1)

        _WaterLevel ("Water Level (World Y)", Float) = 6.1
        _SandHeight ("Sand Height Above Water", Float) = 0.85
        _SandBlend ("Sand Blend", Float) = 0.65
        _RockSlopeStart ("Slope Rock Start (Normal Y)", Range(0.3, 0.95)) = 0.72
        _RockSlopeBlend ("Slope Rock Blend", Range(0.02, 0.3)) = 0.10
        _MountainHeight ("Mountain Rock Start (World Y)", Float) = 95.0
        _SnowHeight ("High Peak Start (World Y)", Float) = 120.0

        _NoiseScale ("Patch Noise Scale", Float) = 0.035
        _DetailScale ("Micro Detail Scale", Float) = 0.45
        _DetailStrength ("Micro Detail Strength", Range(0, 0.3)) = 0.08
        _Smoothness ("Smoothness", Range(0, 1)) = 0.12
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogCoord : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _SandColor;
                half4 _WetSandColor;
                half4 _GrassColorA;
                half4 _GrassColorB;
                half4 _GrassMeadowColor;
                half4 _RockColor;
                half4 _DarkRockColor;
                half4 _SnowColor;
                float _WaterLevel;
                float _SandHeight;
                float _SandBlend;
                float _RockSlopeStart;
                float _RockSlopeBlend;
                float _MountainHeight;
                float _SnowHeight;
                float _NoiseScale;
                float _DetailScale;
                float _DetailStrength;
                half _Smoothness;
            CBUFFER_END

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

            float Fbm(float2 p)
            {
                float v = 0.0;
                float amp = 0.5;
                for (int k = 0; k < 3; k++)
                {
                    v += amp * ValueNoise(p);
                    p = p * 2.03 + float2(17.1, 31.7);
                    amp *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;
                output.fogCoord = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 posWS = input.positionWS;
                float3 normalWS = normalize(input.normalWS);

                float macroNoise = Fbm(posWS.xz * _NoiseScale);
                float meadowNoise = Fbm(posWS.xz * (_NoiseScale * 0.55) + 41.3);
                float detailNoise = ValueNoise(posWS.xz * _DetailScale);

                // Subtle height jitter so biome bands look organic
                float heightJitter = (macroNoise - 0.5) * 1.4;
                float h = posWS.y + heightJitter;

                // Grass variation
                half3 grassCol = lerp(_GrassColorA.rgb, _GrassColorB.rgb, smoothstep(0.25, 0.75, macroNoise));
                grassCol = lerp(grassCol, _GrassMeadowColor.rgb, smoothstep(0.55, 0.85, meadowNoise) * 0.65);

                // Sand & wet shoreline
                float wetMask = 1.0 - smoothstep(_WaterLevel - 0.4, _WaterLevel + 0.7, h);
                half3 sandCol = lerp(_SandColor.rgb, _WetSandColor.rgb, wetMask);

                float sandEnd = _WaterLevel + _SandHeight;
                float grassMask = smoothstep(sandEnd - _SandBlend, sandEnd + _SandBlend, h);
                half3 albedo = lerp(sandCol, grassCol, grassMask);

                // Rock on steep slopes & high altitudes
                float slope = saturate(normalWS.y);
                float slopeRock = 1.0 - smoothstep(_RockSlopeStart - _RockSlopeBlend, _RockSlopeStart + _RockSlopeBlend, slope);
                float heightRock = smoothstep(_MountainHeight - 4.0, _MountainHeight + 8.0, h);
                float rockMask = saturate(max(slopeRock, heightRock));

                half3 rockCol = lerp(_DarkRockColor.rgb, _RockColor.rgb, smoothstep(0.25, 0.75, macroNoise));
                albedo = lerp(albedo, rockCol, rockMask);

                // High peak snow/light stone tint
                float snowMask = smoothstep(_SnowHeight - 3.0, _SnowHeight + 6.0, h) * smoothstep(0.55, 0.8, slope);
                albedo = lerp(albedo, _SnowColor.rgb, snowMask * 0.8);

                // Micro detail variation
                albedo *= 1.0 + (detailNoise - 0.5) * _DetailStrength;

                // URP Lighting
                InputData lightingInput = (InputData)0;
                lightingInput.positionWS = posWS;
                lightingInput.normalWS = normalWS;
                lightingInput.viewDirectionWS = GetWorldSpaceNormalizeViewDir(posWS);
                lightingInput.shadowCoord = TransformWorldToShadowCoord(posWS);
                lightingInput.fogCoord = input.fogCoord;
                lightingInput.bakedGI = SampleSH(normalWS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = saturate(albedo);
                surfaceData.alpha = 1.0;
                surfaceData.metallic = 0.0;
                surfaceData.smoothness = _Smoothness * (1.0 - rockMask * 0.5);
                surfaceData.normalTS = half3(0, 0, 1);
                surfaceData.occlusion = 1.0;

                half4 color = UniversalFragmentPBR(lightingInput, surfaceData);
                color.rgb = MixFog(color.rgb, input.fogCoord);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                output.positionCS = ApplyShadowClamping(positionCS);
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 position : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.position.xyz);
                return output;
            }

            half DepthOnlyFragment(Varyings input) : SV_TARGET
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}
