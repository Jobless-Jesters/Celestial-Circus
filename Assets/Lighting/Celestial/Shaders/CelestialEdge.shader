// Top-edge rim. Responds to the same 2D lights as the surface it sits on, so it brightens
// near the player and the stars instead of glowing on its own.
Shader "Celestial/Lit Edge"
{
    Properties
    {
        _MainTex("Unused", 2D) = "white" {}
        _Floor("Unlit Floor", Range(0,1)) = 0.25
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha One, Zero One
        Cull Off ZWrite Off
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile USE_SHAPE_LIGHT_TYPE_0 __
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/LightingUtility.hlsl"
            #if USE_SHAPE_LIGHT_TYPE_0
            SHAPE_LIGHT(0)
            #endif
            struct A { float3 p:POSITION; float4 c:COLOR; };
            struct V { float4 p:SV_POSITION; half4 c:COLOR; half2 l:TEXCOORD0; };
            half _Floor;
            V vert(A i){ V o; o.p=TransformObjectToHClip(i.p); o.c=i.c; o.l=half2(ComputeScreenPos(o.p/o.p.w).xy); return o; }
            half4 frag(V i):SV_Target
            {
                half3 light = 1;
                #if USE_SHAPE_LIGHT_TYPE_0
                light = SAMPLE_TEXTURE2D(_ShapeLightTexture0, sampler_ShapeLightTexture0, i.l).rgb;
                light = light / (1 + 0.35 * light); // soft shoulder: never blows out under the spotlight
                #endif
                return half4(i.c.rgb * max(light, _Floor), i.c.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
