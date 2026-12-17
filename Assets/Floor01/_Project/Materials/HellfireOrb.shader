Shader "Hellfire/Ember Orb"
{
    Properties
    {
        [HDR] _BaseColor ("Ember", Color) = (1, 0.35, 0.05, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }

        Pass
        {
            Name "EmberOrb"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionOS = input.positionOS.xyz;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = input.positionOS * 2.0;
                float time = _Time.y * 3.0;
                float warp = sin(p.y * 9.0 + time) + sin(p.x * 6.0 - time * 0.7);
                float currents = sin(p.z * 11.0 + p.y * 5.0 + warp + time);
                half veins = smoothstep(0.48, 0.98, currents);

                half facing = saturate(dot(normalize(input.normalWS), GetWorldSpaceNormalizeViewDir(input.positionWS)));
                half rim = (1.0h - facing) * (1.0h - facing);
                half3 coal = _BaseColor.rgb * half3(0.22h, 0.10h, 0.16h);
                half3 ember = _BaseColor.rgb * half3(2.0h, 1.5h, 0.8h);
                half3 color = lerp(coal, ember, 0.24h + veins * 0.76h);
                color += rim * half3(1.4h, 0.32h, 0.04h);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
