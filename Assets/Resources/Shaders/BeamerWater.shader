// Lakes and rivers out of flat triangles. Three looks: plain (stands still), flowing (solid) and realistic (see-through, with reflections).
// All of them react to the car: rings, a wake and foam.
Shader "Beamer/Water"
{
    Properties
    {
        _Deep ("Deep", Color) = (0.09, 0.33, 0.47, 1)
        _Shallow ("Shallow", Color) = (0.27, 0.62, 0.72, 1)
        _Foam ("Foam", Color) = (0.9, 0.97, 1, 1)
        [HideInInspector] _Src ("Src", Float) = 1
        [HideInInspector] _Dst ("Dst", Float) = 0
        [HideInInspector] _Depth ("Depth", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" "RenderType" = "Opaque" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst]
            ZWrite [_Depth]
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _FLOWING _REALISTIC
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Deep, _Shallow, _Foam;
                float _Src, _Dst, _Depth;
            CBUFFER_END
            float4 _SkyHorizon, _SkyZenith;
            float4 _BeamerSkyLight; // light from the sky, set by WorldMood
            float _BeamerClock;
            float4 _BeamerCar;  // position, and how much it stirs the water
            float4 _BeamerWake; // velocity x, z, speed
            #define RINGS 10
            float4 _BeamerRings[RINGS]; // x, z, start, strength
            float _BeamerRingCount;

            struct Input { float4 position : POSITION; float4 data : TEXCOORD0; };
            struct Middle { float4 clip : SV_POSITION; float3 world : TEXCOORD0; float3 data : TEXCOORD1; float fog : TEXCOORD2; };

            Middle Vert(Input v)
            {
                Middle o;
                float3 world = TransformObjectToWorld(v.position.xyz);
                #if defined(_REALISTIC)
                world.y += v.data.y * (0.05 * sin(world.x * 0.31 + _BeamerClock * 1.3) + 0.04 * sin(world.z * 0.37 - _BeamerClock * 1.05));
                #endif
                o.world = world;
                o.clip = TransformWorldToHClip(world);
                o.data = float3(v.data.x, v.data.zw);
                o.fog = ComputeFogFactor(o.clip.z);
                return o;
            }

            float Hash(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x * 7.13); }

            // The surface is made of flat triangles, like everything else in the game. This is the height of one corner.
            #define FACET 1.35
            float Height(float2 corner, float t)
            {
                float own = Hash(corner) * 6.2832;
                float2 p = corner * FACET;
                return 0.1 * sin(p.x * 0.55 + p.y * 0.21 + t * 1.25) + 0.08 * sin(p.y * 0.71 - p.x * 0.33 - t * 1.6) + 0.25 * sin(own + t * 1.2);
            }

            half4 Frag(Middle i) : SV_Target
            {
                float depth = i.data.x;
                half3 light = _MainLightColor.rgb * saturate(_MainLightPosition.y) + _BeamerSkyLight.rgb;

                #if defined(_FLOWING) || defined(_REALISTIC)
                float t = _BeamerClock;
                #else
                float t = 2.0;
                #endif
                // Which triangle is this? Square cells, cut in two along the diagonal.
                float2 drift = i.data.yz * t, g = (i.world.xz - drift) / FACET, cell = floor(g), f = g - cell;
                bool upper = f.y > f.x;
                float2 second = upper ? float2(0, 1) : float2(1, 0);
                float h0 = Height(cell, t), h1 = Height(cell + second, t), h2 = Height(cell + 1, t);
                float2 slope = (upper ? float2(h2 - h1, h1 - h0) : float2(h1 - h0, h2 - h1)) / FACET;
                float tall = (h0 + h1 + h2) / 3.0, dice = Hash(cell * 2.0 + (upper ? 7.0 : 0.0));
                float2 middle = (cell + (second + 1.0) / 3.0) * FACET + drift; // of the triangle, on the map
                float close = distance(i.world, _WorldSpaceCameraPos), near = saturate(1.0 - close / 190.0);

                // Everything the car does to the water moves whole triangles.
                float push = 0, churn = 0;
                float2 away = middle - _BeamerCar.xz;
                float far = length(away);
                [branch] if (_BeamerRingCount > 0.5 && far < 60.0)
                {
                    [loop] for (int n = 0; n < RINGS; n++)
                    {
                        float4 ring = _BeamerRings[n];
                        float age = _BeamerClock - ring.z;
                        if (ring.w <= 0.0 || age > 3.2) continue;
                        float2 out_ = middle - ring.xy;
                        float r = length(out_), front = 1.0 + age * 5.2, bump = (r - front) / 1.5;
                        float wave = exp(-bump * bump) * ring.w * saturate(1.0 - age / 3.2) * saturate(age * 6.0);
                        slope -= out_ / max(r, 0.1) * wave * bump * 0.9;
                        push += wave;
                    }
                    float2 heading = _BeamerWake.xy / max(_BeamerWake.z, 0.5);
                    float behind = -dot(away, heading), across = abs(dot(away, float2(-heading.y, heading.x)));
                    // Two arms of foam that open up behind the car, and a stirred patch right around it.
                    float arm = 1.0 - saturate(abs(across - 0.9 - behind * 0.3) / (0.7 + behind * 0.06));
                    churn = (arm * step(-0.5, behind) * exp(-max(behind, 0.0) * 0.17) + 0.5 * exp(-far * 0.7)) * _BeamerCar.w * saturate(_BeamerWake.z / 8.0);
                    churn *= step(abs(i.world.y - _BeamerCar.y), 4.0);
                }

                half deep = saturate(depth * 0.8);
                half3 color = lerp(_Shallow.rgb, _Deep.rgb, floor(deep * 5.0 + dice * 0.9) / 5.0);
                float3 normal = normalize(float3(-slope.x, 1, -slope.y));
                half shade = dot(normal.xz, normalize(_MainLightPosition.xz + 0.001));
                color *= 1.0 + (shade * 0.85 + tall * 0.3 + (dice - 0.5) * 0.1) * (0.35 + 0.65 * near);
                color *= light;
                color += half3(0.16, 0.2, 0.2) * saturate(push * 0.7);

                // Foam comes in whole triangles as well.
                float rough = (dice - 0.5) * 0.24;
                half foam = step(depth + rough + tall * 0.12, 0.13) * 0.75;
                foam = max(foam, step(0.45 + dice * 0.75, churn) * 0.7);
                foam = max(foam, step(0.72 + dice * 0.5, push) * 0.45);
                half alpha = 1;

                #if defined(_REALISTIC)
                float3 view = normalize(_WorldSpaceCameraPos - i.world);
                half fresnel = 0.04 + 0.96 * pow(1.0 - saturate(dot(normal, view)), 4.0);
                // The sky, brighter towards the horizon.
                float3 mirror = reflect(-view, normal);
                half3 sky = lerp(_SkyHorizon.rgb, _SkyZenith.rgb, saturate(mirror.y * 1.8));
                color = lerp(color, sky, saturate(fresnel) * 0.5);
                // Now and then a whole triangle flashes in the sun.
                half glint = smoothstep(0.982, 0.997, dot(normal, normalize(view + _MainLightPosition.xyz)));
                color += _MainLightColor.rgb * glint * 0.4 * near;
                alpha = saturate(max(max(0.62 + depth * 0.45, fresnel), foam));
                alpha *= smoothstep(0.0, 0.05, depth);
                #endif
                color = lerp(color, _Foam.rgb * light * 0.85, foam);

                color = MixFog(color, i.fog);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
