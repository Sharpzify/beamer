// Clouds out of big blocks, all in one mesh. Every block knows how cloudy it must be before it shows up, and the whole
// field wraps around the player, so it never ends. Far away the blocks take on the colour of the sky behind them.
Shader "Beamer/Cloud"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+400" "RenderType" = "Opaque" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BeamerSky.hlsl"
            float4 _CloudState; // cover, wind x, wind z, height
            float4 _CloudLit, _CloudShade;
            #define FIELD 1584.0
            struct Input { float4 corner : POSITION; float3 normal : NORMAL; float4 block : TEXCOORD0; }; // block: x, z, needed cover, own height
            struct Middle { float4 clip : SV_POSITION; float3 way : TEXCOORD0; float3 color : TEXCOORD1; };

            Middle Vert(Input v)
            {
                Middle o;
                float2 middle = v.block.xy + _CloudState.yz - _WorldSpaceCameraPos.xz;
                middle = (frac(middle / FIELD + 0.5) - 0.5) * FIELD;
                float grown = saturate((_CloudState.x - v.block.z) * 7);
                float3 size = float3(grown > 0 ? 1 : 0, grown * (0.45 + 1.1 * saturate(_CloudState.x - v.block.z) * 2), grown > 0 ? 1 : 0);
                size.xz *= saturate(grown * 3);
                float3 way = float3(middle.x, 0, middle.y) + v.corner.xyz * size;
                way.y += _CloudState.w + v.block.w - _WorldSpaceCameraPos.y;
                o.way = way;
                o.clip = TransformWorldToHClip(way + _WorldSpaceCameraPos);
                float lit = saturate(dot(v.normal, _SkySun.w > 0.5 ? _SkySun.xyz : _SkyMoon.xyz) * 0.5 + 0.5);
                // The underside is darkest, thick clouds are darker still.
                float dark = v.normal.y < -0.5 ? 0.25 + 0.35 * saturate((_CloudState.x - v.block.z) * 1.4) : 0;
                o.color = lerp(_CloudShade.rgb, _CloudLit.rgb, saturate(lit - dark + (v.corner.y > 0 ? 0.12 : -0.05)));
                return o;
            }

            half4 Frag(Middle i) : SV_Target
            {
                float far = length(i.way.xz);
                float3 sky = SkyBase(normalize(i.way));
                return half4(lerp(i.color, sky, smoothstep(330, 730, far)), 1);
            }
            ENDHLSL
        }
    }
}
