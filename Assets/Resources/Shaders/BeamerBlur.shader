// Blurs a small copy of the picture for the frosted glass panels.
Shader "Beamer/Blur"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        half3 Tap(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb; }

        half4 Shrink(Varyings i) : SV_Target
        {
            float2 d = _BlitTexture_TexelSize.xy;
            half3 c = Tap(i.texcoord + d * float2(-1, -1)) + Tap(i.texcoord + d * float2(1, -1)) + Tap(i.texcoord + d * float2(-1, 1)) + Tap(i.texcoord + d * float2(1, 1));
            return half4(c * 0.25, 1);
        }

        half3 Tent(float2 uv, float size)
        {
            float2 d = _BlitTexture_TexelSize.xy * size;
            half3 c = Tap(uv) * 4;
            c += (Tap(uv + float2(d.x, 0)) + Tap(uv - float2(d.x, 0)) + Tap(uv + float2(0, d.y)) + Tap(uv - float2(0, d.y))) * 2;
            c += Tap(uv + d) + Tap(uv - d) + Tap(uv + float2(d.x, -d.y)) + Tap(uv + float2(-d.x, d.y));
            return c / 16;
        }

        half4 Soften(Varyings i) : SV_Target { return half4(Tent(i.texcoord, 1.5), 1); }

        // The last step also gives the glass its milky look.
        half4 Frost(Varyings i) : SV_Target
        {
            half3 c = Tent(i.texcoord, 1.0);
            half grey = dot(c, half3(0.3, 0.59, 0.11));
            return half4(max(0, lerp(grey.xxx, c, 1.15)) * 0.86 + 0.07, 1);
        }
        ENDHLSL

        Pass { Name "Shrink" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Shrink
            ENDHLSL }
        Pass { Name "Soften" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Soften
            ENDHLSL }
        Pass { Name "Frost" HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frost
            ENDHLSL }
    }
    Fallback Off
}
