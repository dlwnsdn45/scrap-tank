Shader "ScrapTank/DustStorm"
{
    Properties
    {
        _DirtTex ("Original dirt cloud", 2D) = "white" {}
        _CloudTex ("Passing wind streak", 2D) = "white" {}
        _PlayerPosition ("Player world position", Vector) = (0,0,0,0)
        _ClearRadius ("Clear radius in metres", Float) = 6
        _Strength ("Alarm transition", Float) = 0
        _StormTime ("Paused gameplay clock", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_DirtTex); SAMPLER(sampler_DirtTex);
            TEXTURE2D(_CloudTex); SAMPLER(sampler_CloudTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _PlayerPosition;
                float _ClearRadius, _Strength, _StormTime;
            CBUFFER_END
            struct Varyings { float4 position : SV_POSITION; float2 world : TEXCOORD0; };
            Varyings Vert(float3 position : POSITION)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(position);
                output.position = TransformWorldToHClip(world);
                output.world = world.xy;
                return output;
            }
            float Hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }
            float Noise(float2 p)
            {
                float2 cell = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), f.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + 1), f.x), f.y);
            }
            half4 WindSheet(float2 flow, float laneHeight, float speed, float offset)
            {
                // Each narrow stream enters, crosses the screen, and leaves. Staggered
                // rows and different speeds break up repeated silhouettes.
                float row = floor((flow.y + offset) / laneHeight);
                float seed = Hash(float2(row, offset));
                float along = flow.x - _StormTime * speed * lerp(0.85, 1.15, seed);
                float2 uv = float2(frac(along / lerp(19.0, 29.0, seed) + seed),
                    frac((flow.y + offset) / laneHeight));
                return SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, uv);
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float distanceToCar = distance(input.world, _PlayerPosition.xy);
                half density = smoothstep(_ClearRadius, _ClearRadius + 3.0, distanceToCar);
                float2 flow = float2(dot(input.world, float2(0.98, 0.199)),
                    dot(input.world, float2(-0.199, 0.98)));
                flow.y += sin(flow.x * 0.18 - _StormTime * 0.7) * 0.25;
                half4 nearSheet = WindSheet(flow, 5.0, 6.0, 1.7);
                half4 farSheet = WindSheet(flow, 7.0, 3.8, 9.3);
                float2 advected = float2(flow.x - _StormTime * 4.8, flow.y);
                half turbulence = Noise(advected * float2(0.16, 0.65));
                half gust = saturate(nearSheet.a * 0.8 + farSheet.a * 0.65);
                // Keep the original dirt only as subtle fine grain, not a tiled cloud.
                half grain = SAMPLE_TEXTURE2D(_DirtTex, sampler_DirtTex, frac(advected / 3.1)).a;
                half3 sand = lerp(half3(0.55, 0.39, 0.23), half3(0.72, 0.56, 0.36), turbulence);
                sand = lerp(sand, nearSheet.rgb * half3(0.88, 0.80, 0.68), nearSheet.a * 0.32);
                sand += (grain - 0.5) * 0.025;
                // Moving gaps and gusts replace the solid, stationary curtain.
                half opacity = min(0.85, 0.30 + turbulence * 0.22 + gust * 0.42);
                return half4(sand, density * saturate(_Strength) * opacity);
            }
            ENDHLSL
        }
    }
}
