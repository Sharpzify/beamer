// A sheet of water running over the frosted glass of the map.
Shader "Beamer/Flow"
{
    Properties { _MainTex ("Picture", 2D) = "black" {} }
    SubShader
    {
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Clock;

            float Hash(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x * 7.13); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }
            float Height(float2 p)
            {
                float2 bend = float2(Noise(p * 0.8 + _Clock * 0.10), Noise(p * 0.8 + 17.0 - _Clock * 0.08));
                p += bend * 1.7;
                return Noise(p + float2(_Clock * 0.16, _Clock * 0.07)) * 0.65 + Noise(p * 2.1 - float2(_Clock * 0.11, 0)) * 0.35;
            }

            fixed4 Frag(v2f_img i) : SV_Target
            {
                float2 p = i.uv * float2(6.4, 3.6);
                float h = Height(p), e = 0.05;
                float2 slope = float2(Height(p + float2(e, 0)) - h, Height(p + float2(0, e)) - h) / e;
                fixed3 c = tex2D(_MainTex, i.uv + slope * 0.022).rgb;
                c = lerp(c, fixed3(0.16, 0.42, 0.58), 0.22);
                float light = dot(normalize(float3(-slope, 1.1)), normalize(float3(-0.45, 0.6, 0.7)));
                c *= 0.78 + light * 0.34;
                float edge = 1.0 - abs(h * 2.0 - 1.0);
                c += fixed3(0.35, 0.72, 0.85) * smoothstep(0.93, 1.0, edge) * 0.13;
                return fixed4(c, 1);
            }
            ENDCG
        }
        // The unknown parts of the map: the same dark grey everywhere, with a hint of water moving in it.
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Cover
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Mask;

            fixed4 Cover(v2f_img i) : SV_Target
            {
                fixed3 water = tex2D(_MainTex, i.uv * 0.8 + 0.1).rgb;
                fixed grey = dot(water, fixed3(0.3, 0.59, 0.11));
                fixed4 fog = tex2D(_Mask, i.uv);
                return fixed4(fog.rgb * (0.82 + 0.75 * grey) + water * fixed3(0.05, 0.07, 0.09), fog.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
