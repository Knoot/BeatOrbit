Shader "BeatOrbit/AudioReactive"
{
    Properties
    {
        _AudioIntensity ("Audio intensity", Range(0, 2)) = 1
        [HideInInspector] _OrbitCenterWS ("Orbit center", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        // Beat Saber's bloom uses the destination alpha channel.
        ColorMask RGB

        Pass
        {
            CGPROGRAM
            #pragma target 4.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON
            #include "UnityCG.cginc"

            // BSAudioLink publishes this as a global texture.
            Texture2D<float4> _AudioTexture;
            float _AudioIntensity;
            float4 _OrbitCenterWS;

            struct Attributes
            {
                float4 position : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 color : COLOR;
                float meterFill : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float3 SpectrumBin(int bin)
            {
                // AudioLink stores 240 logarithmic bins across two rows of 128 texels.
                return max(0, _AudioTexture.Load(int3(bin % 128, 4 + bin / 128, 0)).rgb);
            }

            float3 SpectrumBand(int band)
            {
                int center = (int)round(lerp(41, 228, band / 15.0));
                return (SpectrumBin(center - 5) + 2 * SpectrumBin(center) + SpectrumBin(center + 5)) * 0.25;
            }

            float SpectrumAmplitude(float fraction)
            {
                float bin = lerp(41, 228, saturate(fraction));
                int first = (int)floor(bin);
                float amplitude = lerp(SpectrumBin(first).g, SpectrumBin(first + 1).g, frac(bin));
                return 4 * amplitude / (1 + 4 * amplitude);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_OUTPUT(Varyings, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 position = mul(unity_ObjectToWorld, input.position).xyz;
                float3 color = input.color.rgb;
                output.meterFill = 1;
                if (input.uv.x >= 7 && input.uv.x <= 8)
                {
                    uint width, height;
                    _AudioTexture.GetDimensions(width, height);
                    float fill = 0;
                    if (width >= 128 && height >= 16)
                        fill = saturate(SpectrumAmplitude(input.uv.x - 7) * _AudioIntensity);
                    position += (position - _OrbitCenterWS.xyz) * input.uv.y * (fill - 1);
                }
                else if (input.uv.x >= 3)
                {
                    uint width, height;
                    _AudioTexture.GetDimensions(width, height);
                    float fill = 0;
                    if (width >= 128 && height >= 16)
                    {
                        if (input.uv.x >= 16)
                        {
                            fill = SpectrumAmplitude(input.uv.x - 16);
                        }
                        else
                        {
                            fill = saturate(_AudioTexture.Load(int3(0, (int)input.uv.x - 3, 0)).r);
                        }
                    }
                    output.meterFill = fill - input.uv.y - 0.00001;
                }
                else if (abs(input.uv.x) >= 1)
                {
                    uint width, height;
                    _AudioTexture.GetDimensions(width, height);
                    if (width >= 128 && height >= 16)
                    {
                        // Broad, fixed angular bands keep neighboring vertices moving together.
                        float band = 15 * saturate(abs(input.uv.x) - 1);
                        int first = (int)floor(band);
                        float blend = smoothstep(0, 1, frac(band));
                        float3 spectrum = lerp(SpectrumBand(first), SpectrumBand(min(first + 1, 15)), blend);
                        float amplitude = spectrum.g;
                        float pulse = 4 * amplitude / (1 + 4 * amplitude);
                        float displacement = clamp((pulse - 0.5) * 1.65 * _AudioIntensity, -0.72, 0.65);
                        // The center and vertex are both in world space, even with Canvas batching.
                        // The fraction converts the world radius to the displacement in local HUD units.
                        position += (position - _OrbitCenterWS.xyz) * input.uv.y * displacement;
                        if (input.uv.x > 0)
                        {
                            float3 accent = float3(1, 0.55, 0.23);
                            color = lerp(color, accent, pulse * 0.12 * _AudioIntensity)
                                * lerp(1, lerp(0.36, 0.86, pulse), saturate(_AudioIntensity));
                        }
                    }
                }
                output.position = UnityWorldToClipPos(position);
                output.color = float4(color, input.color.a);
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                clip(input.meterFill);
                return input.color;
            }
            ENDCG
        }
    }
}
