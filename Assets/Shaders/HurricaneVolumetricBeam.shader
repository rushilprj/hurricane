Shader "Hurricane/VolumetricBeam"
{
    Properties
    {
        [HDR] _Color ("Beam Color", Color) = (1.0, 0.92, 0.72, 0.45)
        _Intensity ("Intensity", Range(0.0, 5.0)) = 0.65
        _FresnelPower ("Fresnel Edge Power", Range(0.2, 8.0)) = 2.2
        _DepthFade ("Soft Depth Fade", Range(0.05, 10.0)) = 1.5
        _CameraFade ("Camera Near Fade", Range(0.1, 20.0)) = 2.5
        _TopFade ("Top Tip Fade", Range(0.01, 0.95)) = 0.15
        _BottomFade ("Bottom Base Fade", Range(0.01, 0.95)) = 0.35
        _NoiseScale ("Shimmer Noise Scale", Range(0.5, 24.0)) = 5.0
        _NoiseSpeed ("Shimmer Speed", Range(0.0, 5.0)) = 0.55
        _NoiseStrength ("Shimmer Strength", Range(0.0, 1.0)) = 0.35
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
            Name "VolumetricBeam"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity;
                float _FresnelPower;
                float _DepthFade;
                float _CameraFade;
                float _TopFade;
                float _BottomFade;
                float _NoiseScale;
                float _NoiseSpeed;
                float _NoiseStrength;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise2D(float2 uv)
            {
                float2 i = floor(uv);
                float2 f = frac(uv);
                f = f * f * (3.0 - 2.0 * f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;
                output.uv = input.uv;
                output.screenPos = ComputeScreenPos(posInputs.positionCS);

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 viewDirWS = normalize(GetWorldSpaceViewDir(input.positionWS));
                float3 normalWS = normalize(input.normalWS);
                float ndotv = abs(dot(normalWS, viewDirWS));
                float fresnel = pow(saturate(ndotv), _FresnelPower);

                // Soft scene depth intersection fade
                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 0.0001);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float beamEyeDepth = input.screenPos.w;
                float depthFade = saturate((sceneEyeDepth - beamEyeDepth) / max(_DepthFade, 0.01));

                // Cone height fade (uv.y = 1 at tip, 0 at base)
                float topFade = smoothstep(1.0, 1.0 - saturate(_TopFade), input.uv.y);
                float bottomFade = smoothstep(0.0, saturate(_BottomFade), input.uv.y);

                // Camera near fade
                float camDist = length(_WorldSpaceCameraPos.xyz - input.positionWS);
                float camFade = saturate(camDist / max(_CameraFade, 0.05));

                // Procedural noise shimmer
                float2 noiseUV = float2(input.uv.x * _NoiseScale, input.uv.y * (_NoiseScale * 0.5) - _Time.y * _NoiseSpeed);
                float n1 = ValueNoise2D(noiseUV);
                float n2 = ValueNoise2D(noiseUV * 2.17 + float2(3.1, _Time.y * _NoiseSpeed * 0.45));
                float noiseVal = n1 * 0.65 + n2 * 0.35;
                float shimmer = lerp(1.0, 0.5 + 0.5 * noiseVal, _NoiseStrength);

                float alpha = saturate(_Color.a * _Intensity * fresnel * depthFade * topFade * bottomFade * camFade * shimmer);
                return half4(_Color.rgb, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
