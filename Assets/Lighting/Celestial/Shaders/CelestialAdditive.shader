// Unlit soft additive sprite: beams, star bloom, dust. Straight alpha controls strength.
Shader "Celestial/Soft Additive"
{
    Properties
    {
        _MainTex("Sprite", 2D) = "white" {}
        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        // Screen blend: can never clip to white the way plain additive does
        Blend OneMinusDstColor One, Zero One
        Cull Off ZWrite Off
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float3 p:POSITION; float4 c:COLOR; float2 uv:TEXCOORD0; };
            struct V { float4 p:SV_POSITION; half4 c:COLOR; float2 uv:TEXCOORD0; };
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            half4 _Color; half4 _RendererColor;
            V vert(A i){ V o; o.p=TransformObjectToHClip(i.p); o.uv=i.uv; o.c=i.c*_Color*_RendererColor; return o; }
            half4 frag(V i):SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * i.c;
                // Sub-LSB dither hides gradient banding on the near-black backdrop
                half n = frac(52.9829189 * frac(dot(floor(i.p.xy), float2(0.06711056, 0.00583715)))) - 0.5;
                return half4(max(0, t.rgb * t.a + n * (1.5 / 255.0) * step(0.002, t.a)), 1);
            }
            ENDHLSL
        }
    }
    Fallback "Sprites/Default"
}
