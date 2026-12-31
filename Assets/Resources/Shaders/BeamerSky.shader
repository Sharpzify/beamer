// Chunky sky: square tiles, a square sun and moon, and square stars at night.
Shader "Beamer/Sky"
{
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BeamerSky.hlsl"
            struct Input { float4 position : POSITION; };
            struct Middle { float4 clip : SV_POSITION; float3 way : TEXCOORD0; };
            Middle Vert(Input v) { Middle o; o.clip = TransformObjectToHClip(v.position.xyz); o.way = v.position.xyz; return o; }

            // Position on a square disc around a direction, -1 to 1 across it.
            float2 Disc(float3 d, float3 middle, float size)
            {
                float3 right = normalize(cross(float3(0, 1, 0), middle)), up = cross(middle, right);
                float ahead = dot(d, middle);
                return ahead <= 0 ? 9 : float2(dot(d, right), dot(d, up)) / (ahead * size);
            }

            half4 Frag(Middle i) : SV_Target
            {
                float3 d = normalize(i.way), id; float2 inside;
                float3 tile = SkyTile(d, 16, id, inside);
                float3 color = lerp(SkyBase(d), SkyBase(tile), d.y > -0.02 ? 0.55 : 0);
                color *= 1 + (SkyHash(id) - 0.5) * 0.035 * saturate(d.y * 5);

                float night = _SkyState.x * (1 - _SkyState.z);
                if (night > 0.01 && d.y > 0)
                {
                    float2 at; float3 star;
                    SkyTile(d, 64, star, at);
                    float luck = SkyHash(star);
                    float size = 0.07 + 0.13 * frac(luck * 371.7);
                    float on = step(0.972, luck) * step(max(abs(at.x), abs(at.y)), size);
                    float blink = 0.7 + 0.3 * sin(_SkyState.w * (1 + frac(luck * 91.3) * 3) + luck * 700);
                    color += on * blink * night * saturate(d.y * 5) * float3(0.85, 0.92, 1);
                }
                float clear = 1 - _SkyState.z * 0.92;
                float2 sun = abs(Disc(d, _SkySun.xyz, 0.062));
                float square = max(sun.x, sun.y);
                color = lerp(color, _SkySunColor.rgb * 1.15 + 0.12, step(square, 1) * clear * _SkySun.w);
                color += _SkySunColor.rgb * (step(square, 1.45) * 0.16 + step(square, 2.1) * 0.08) * step(1, square) * clear * _SkySun.w;
                float2 moon = Disc(d, _SkyMoon.xyz, 0.045);
                if (max(abs(moon.x), abs(moon.y)) < 1)
                {
                    float spot = SkyHash(float3(floor((moon + 1) * 3), 5));
                    color = lerp(color, float3(0.86, 0.9, 1) * (spot > 0.72 ? 0.74 : spot > 0.5 ? 0.88 : 1), saturate(_SkyState.x * 1.6) * clear);
                }
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
