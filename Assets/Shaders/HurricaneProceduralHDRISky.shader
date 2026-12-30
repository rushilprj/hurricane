Shader "Hurricane/ProceduralHDRISky"
{
    Properties
    {
        [Header(Sun)]
        _SunDir ("Sun Direction", Vector) = (0.3, 0.7, 0.6, 0)
        _SunColor ("Sun Color", Color) = (1.0, 0.94, 0.84, 1)
        _SunSize ("Sun Disc Size", Range(0.002, 0.15)) = 0.025
        _SunIntensity ("Sun Intensity", Range(0, 15)) = 4.5
        _CoronaIntensity ("Sun Corona Intensity", Range(0, 5)) = 1.2

        [Header(Atmosphere Rayleigh and Mie)]
        _ZenithColor ("Zenith Color", Color) = (0.12, 0.34, 0.72, 1)
        _HorizonColor ("Horizon Color", Color) = (0.58, 0.76, 0.92, 1)
        _GroundColor ("Ground Color", Color) = (0.16, 0.17, 0.19, 1)
        _RayleighStrength ("Rayleigh Strength", Range(0, 3)) = 1.0
        _MieStrength ("Mie Strength", Range(0, 3)) = 0.65
        _MieAnisotropy ("Mie Anisotropy", Range(0.1, 0.98)) = 0.78
        _AtmosphereThickness ("Atmosphere Thickness", Range(0.2, 4)) = 1.1
        _Exposure ("HDR Exposure", Range(0.1, 4)) = 1.1

        [Header(Procedural FBM Clouds)]
        _CloudCoverage ("Cloud Coverage", Range(0, 1)) = 0.42
        _CloudDensity ("Cloud Density", Range(0, 2)) = 0.85
        _CloudSoftness ("Cloud Softness", Range(0.02, 0.6)) = 0.22
        _CloudScale ("Cloud Scale", Range(0.5, 10)) = 2.4
        _CloudSpeed ("Cloud Wind Speed", Range(-2, 2)) = 0.035
        _CloudColor ("Cloud Lit Color", Color) = (1.0, 0.98, 0.95, 1)
        _CloudShadowColor ("Cloud Shadow Color", Color) = (0.42, 0.48, 0.58, 1)

        [Header(Weather and Storm)]
        _Overcast ("Overcast Factor", Range(0, 1)) = 0.0
        _LightningFlash ("Lightning Flash", Range(0, 4)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            Name "HurricaneProceduralHDRISky"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _SunDir;
                half4 _SunColor;
                float _SunSize;
                float _SunIntensity;
                float _CoronaIntensity;

                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                float _RayleighStrength;
                float _MieStrength;
                float _MieAnisotropy;
                float _AtmosphereThickness;
                float _Exposure;

                float _CloudCoverage;
                float _CloudDensity;
                float _CloudSoftness;
                float _CloudScale;
                float _CloudSpeed;
                half4 _CloudColor;
                half4 _CloudShadowColor;

                float _Overcast;
                float _LightningFlash;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 viewDirOS  : TEXCOORD0;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise2D(float2 p)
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

            float CloudFbm(float2 p)
            {
                float sum = 0.0;
                float amp = 0.5;
                float2x2 rot = float2x2(0.80, -0.60, 0.60, 0.80);

                [unroll]
                for (int i = 0; i < 4; i++)
                {
                    sum += amp * ValueNoise2D(p);
                    p = mul(rot, p) * 2.03 + float2(17.1, 31.7);
                    amp *= 0.5;
                }
                return sum;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.viewDirOS = input.positionOS.xyz;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 dir = normalize(input.viewDirOS);
                float3 sunDir = normalize(_SunDir.xyz);

                float y = dir.y;
                float upMask = saturate(y);
                float horizonFactor = pow(1.0 - upMask, 2.2 / max(_AtmosphereThickness, 0.1));

                // Rayleigh sky gradient
                half3 skyColor = lerp(_ZenithColor.rgb, _HorizonColor.rgb, horizonFactor) * _RayleighStrength;

                // Mie forward scattering (Henyey-Greenstein)
                float cosTheta = dot(dir, sunDir);
                float g = clamp(_MieAnisotropy, 0.05, 0.98);
                float g2 = g * g;
                float miePhase = (1.0 - g2) / (4.0 * 3.14159265 * pow(max(0.0005, 1.0 + g2 - 2.0 * g * cosTheta), 1.5));
                float horizonDamp = smoothstep(-0.15, 0.25, y);
                half3 mieScatter = _SunColor.rgb * (miePhase * _MieStrength * 0.18 * horizonDamp);

                // Sun disc + corona
                float sunAngleDist = acos(clamp(cosTheta, -1.0, 1.0));
                float sunDisc = 1.0 - smoothstep(_SunSize * 0.65, _SunSize, sunAngleDist);
                float sunCorona = exp(-sunAngleDist / max(_SunSize * 4.5, 0.01)) * _CoronaIntensity;
                float sunVisibility = (1.0 - _Overcast * 0.85) * smoothstep(-0.04, 0.06, sunDir.y) * smoothstep(-0.05, 0.08, y);
                half3 sunContribution = _SunColor.rgb * (sunDisc * _SunIntensity + sunCorona) * sunVisibility;

                // Combine sky + scattering + sun
                half3 finalSky = skyColor + mieScatter + sunContribution;

                // Procedural FBM clouds on upper hemisphere
                if (y > 0.001 && _CloudDensity > 0.001 && _CloudCoverage > 0.001)
                {
                    float2 cloudUV = dir.xz / (y + 0.14) * _CloudScale;
                    cloudUV += float2(_Time.y * _CloudSpeed, _Time.y * _CloudSpeed * 0.42);

                    float baseNoise = CloudFbm(cloudUV);
                    float detailNoise = ValueNoise2D(cloudUV * 3.7 - float2(_Time.y * _CloudSpeed * 1.4, 0.0));
                    float cloudSample = baseNoise * 0.82 + detailNoise * 0.18;

                    float threshold = 1.0 - _CloudCoverage;
                    float cloudAlpha = smoothstep(threshold - _CloudSoftness, threshold + _CloudSoftness, cloudSample);
                    cloudAlpha *= saturate(_CloudDensity) * smoothstep(0.0, 0.16, y);

                    // Cloud self-shadowing + sun silver lining
                    float lightSample = saturate((cloudSample - threshold) / max(_CloudSoftness, 0.01));
                    float silverLining = pow(saturate(cosTheta), 6.0) * (1.0 - _Overcast * 0.8) * 0.65;
                    half3 cloudCol = lerp(_CloudShadowColor.rgb, _CloudColor.rgb, saturate(lightSample * 0.75 + 0.25));
                    cloudCol += _SunColor.rgb * silverLining;

                    // Storm lightning illumination inside clouds
                    cloudCol += half3(0.75, 0.85, 1.0) * (_LightningFlash * (0.4 + 0.6 * lightSample));

                    finalSky = lerp(finalSky, cloudCol, saturate(cloudAlpha));
                }

                // Ground hemisphere blend
                if (y < 0.0)
                {
                    float groundT = saturate(-y * 4.5);
                    finalSky = lerp(_HorizonColor.rgb * _RayleighStrength, _GroundColor.rgb, groundT);
                }

                // Global lightning sky flash
                finalSky += half3(0.65, 0.78, 1.0) * (_LightningFlash * 0.28);

                finalSky *= _Exposure;
                return half4(finalSky, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
