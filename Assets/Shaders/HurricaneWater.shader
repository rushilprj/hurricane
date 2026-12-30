Shader "Hurricane/Water"
{
    Properties
    {
        [Header(Water Colors)]
        _ShallowColor ("Shallow Color", Color) = (0.08, 0.44, 0.52, 0.78)
        _DeepColor ("Deep Color", Color) = (0.02, 0.14, 0.22, 0.94)
        _FoamColor ("Foam Color", Color) = (0.90, 0.95, 0.98, 1.0)

        [Header(Dual Normal Waves)]
        _NormalMapA ("Wave Normal Map A", 2D) = "bump" {}
        _NormalMapB ("Wave Normal Map B", 2D) = "bump" {}
        _NormalStrength ("Normal Strength", Range(0.0, 2.0)) = 0.65
        _WaveScaleA ("Wave Scale A", Float) = 0.08
        _WaveScaleB ("Wave Scale B", Float) = 0.14
        _WaveSpeedA ("Wave Speed A (XY)", Vector) = (0.03, 0.02, 0, 0)
        _WaveSpeedB ("Wave Speed B (XY)", Vector) = (-0.025, 0.035, 0, 0)

        [Header(Reflection and Fresnel)]
        _FresnelPower ("Fresnel Power", Range(0.5, 8.0)) = 3.5
        _ReflectionDistortion ("Reflection Distortion", Range(0.0, 0.25)) = 0.045
        _PlanarReflectionStrength ("Planar Reflection Strength", Range(0.0, 1.5)) = 0.92
        _UsePlanarReflection ("Use Planar Reflection", Range(0.0, 1.0)) = 1.0

        [Header(Depth and Foam)]
        _DepthFadeDistance ("Depth Fade Distance", Range(0.1, 20.0)) = 3.5
        _FoamDistance ("Shoreline Foam Distance", Range(0.05, 5.0)) = 0.85
        _FoamScale ("Foam Noise Scale", Float) = 0.6

        [Header(Specular)]
        _SpecularPower ("Specular Power", Range(8.0, 512.0)) = 180.0
        _SpecularIntensity ("Specular Intensity", Range(0.0, 4.0)) = 1.4
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            Name "HurricaneWaterPass"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_NormalMapA);
            SAMPLER(sampler_NormalMapA);
            TEXTURE2D(_NormalMapB);
            SAMPLER(sampler_NormalMapB);

            // Global planar reflection resources set by PlanarReflectionController
            TEXTURE2D(_PlanarReflectionTex);
            SAMPLER(sampler_PlanarReflectionTex);
            float4x4 _PlanarReflectionMatrix;

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                float4 _NormalMapA_ST;
                float4 _NormalMapB_ST;
                float _NormalStrength;
                float _WaveScaleA;
                float _WaveScaleB;
                float4 _WaveSpeedA;
                float4 _WaveSpeedB;
                float _FresnelPower;
                float _ReflectionDistortion;
                float _PlanarReflectionStrength;
                float _UsePlanarReflection;
                float _DepthFadeDistance;
                float _FoamDistance;
                float _FoamScale;
                float _SpecularPower;
                float _SpecularIntensity;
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
                float  fogFactor  : TEXCOORD2;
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

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                // Subtle vertex ripple
                float ripple = sin(posWS.x * 0.45 + _Time.y * 1.6) * cos(posWS.z * 0.40 + _Time.y * 1.3) * 0.03;
                posWS.y += ripple;

                output.positionWS = posWS;
                output.positionCS = TransformWorldToHClip(posWS);
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 posWS = input.positionWS;
                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 0.0001);

                // Dual animated tangent-space normals
                float2 uvA = posWS.xz * _WaveScaleA + _WaveSpeedA.xy * _Time.y;
                float2 uvB = posWS.xz * _WaveScaleB + _WaveSpeedB.xy * _Time.y;

                half3 nA = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMapA, sampler_NormalMapA, uvA), _NormalStrength);
                half3 nB = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMapB, sampler_NormalMapB, uvB), _NormalStrength);

                // Convert tangent-space wave normals to world space (flat Y-up water plane)
                half3 N = normalize(half3(nA.x + nB.x, 1.0, nA.y + nB.y));
                float3 V = normalize(GetWorldSpaceViewDir(posWS));

                // Depth & shoreline foam
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float surfaceEyeDepth = input.screenPos.w;
                float waterDepth = max(0.0, sceneEyeDepth - surfaceEyeDepth);
                float depthT = saturate(waterDepth / max(_DepthFadeDistance, 0.01));

                half4 waterTint = lerp(_ShallowColor, _DeepColor, depthT);

                // Shoreline foam
                float foamNoise = ValueNoise(posWS.xz * _FoamScale + float2(_Time.y * 0.35, -_Time.y * 0.25));
                float shoreMask = 1.0 - smoothstep(0.0, max(_FoamDistance, 0.05), waterDepth);
                float foam = saturate(shoreMask * (0.55 + 0.65 * foamNoise));

                // Fresnel
                float NdotV = saturate(dot(N, V));
                float fresnel = pow(1.0 - NdotV, _FresnelPower);
                fresnel = saturate(0.08 + 0.92 * fresnel);

                // Environment skybox reflection
                float3 reflectDir = reflect(-V, N);
                half3 envReflect = GlossyEnvironmentReflection(reflectDir, 0.06, 1.0);

                // Planar reflection sampling
                half3 reflColor = envReflect;
                if (_UsePlanarReflection > 0.01)
                {
                    float4 reflClip = mul(_PlanarReflectionMatrix, float4(posWS, 1.0));
                    float2 reflUV = reflClip.xy / max(reflClip.w, 0.0001) * 0.5 + 0.5;
                    reflUV += N.xz * _ReflectionDistortion;
                    reflUV = saturate(reflUV);
                    half3 planarCol = SAMPLE_TEXTURE2D(_PlanarReflectionTex, sampler_PlanarReflectionTex, reflUV).rgb;
                    reflColor = lerp(envReflect, planarCol * _PlanarReflectionStrength, _UsePlanarReflection);
                }

                // Sun specular highlight
                Light mainLight = GetMainLight();
                float3 L = normalize(mainLight.direction);
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(N, H)), _SpecularPower) * _SpecularIntensity;
                half3 specColor = mainLight.color * spec;

                half3 surfaceCol = lerp(waterTint.rgb, reflColor, fresnel) + specColor;
                surfaceCol = lerp(surfaceCol, _FoamColor.rgb, foam);
                surfaceCol = MixFog(surfaceCol, input.fogFactor);

                half alpha = saturate(lerp(waterTint.a, 0.96, fresnel * 0.6 + foam));
                return half4(surfaceCol, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
