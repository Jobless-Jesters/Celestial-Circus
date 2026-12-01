// Lit sprite for cloth and decorations. Reads the fold shading already painted in the art and turns it
// into relief that faces whichever light is nearby, and lets painted gold/silver catch that light.
// No normal maps or changes to the source textures.
Shader "Celestial/Lit Fabric"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _FoldStrength("Fold Relief", Range(0,4)) = 1.6
        _FoldWidth("Fold Width (uv)", Range(0.001,0.03)) = 0.010
        _MetalStrength("Metal Catchlight", Range(0,2)) = 0.6
        _MetalColor("Metal Tint", Color) = (1,0.85,0.55,1)
        _SilverAmount("Silver Instead Of Gold", Range(0,1)) = 0
        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip("Flip", Vector) = (1,1,1,1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off ZWrite Off
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile USE_SHAPE_LIGHT_TYPE_0 __
            #pragma multi_compile USE_SHAPE_LIGHT_TYPE_1 __
            #pragma multi_compile USE_SHAPE_LIGHT_TYPE_2 __
            #pragma multi_compile USE_SHAPE_LIGHT_TYPE_3 __
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            struct A { float3 p:POSITION; float4 c:COLOR; float2 uv:TEXCOORD0; };
            struct V { float4 p:SV_POSITION; half4 c:COLOR; float2 uv:TEXCOORD0; half2 lightingUV:TEXCOORD1; };
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/LightingUtility.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);
            half4 _Color; half4 _RendererColor; half4 _MetalColor;
            half _FoldStrength, _MetalStrength, _SilverAmount; float _FoldWidth;
            #if USE_SHAPE_LIGHT_TYPE_0
            SHAPE_LIGHT(0)
            #endif
            #if USE_SHAPE_LIGHT_TYPE_1
            SHAPE_LIGHT(1)
            #endif
            #if USE_SHAPE_LIGHT_TYPE_2
            SHAPE_LIGHT(2)
            #endif
            #if USE_SHAPE_LIGHT_TYPE_3
            SHAPE_LIGHT(3)
            #endif
            V vert(A i){ V o; o.p=TransformObjectToHClip(i.p); o.uv=i.uv; o.c=i.c*_Color*_RendererColor; o.lightingUV=half2(ComputeScreenPos(o.p/o.p.w).xy); return o; }
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            // Cloth shade without the gold motifs, so a painted star is not mistaken for a fold
            // x = shade, y = 1 only where this really is cloth
            half2 ClothShade(float2 uv)
            {
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                half motif = smoothstep(0.0, 0.08, t.g - t.b) + smoothstep(0.30, 0.45, min(t.r, min(t.g, t.b)));
                return half2(min(t.r + t.b, 1.0) * 0.5, step(0.9, t.a) * saturate(1 - motif));
            }
            half4 frag(V i):SV_Target
            {
                half4 main = i.c * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, i.uv);
                half3 light = 1; half2 toward = 0;
                #if USE_SHAPE_LIGHT_TYPE_0
                light = SAMPLE_TEXTURE2D(_ShapeLightTexture0, sampler_ShapeLightTexture0, i.lightingUV).rgb;
                half e = 0.012;
                half l0 = dot(light, 0.333);
                toward.x = dot(SAMPLE_TEXTURE2D(_ShapeLightTexture0, sampler_ShapeLightTexture0, i.lightingUV + half2(e,0)).rgb, 0.333) - l0;
                toward.y = dot(SAMPLE_TEXTURE2D(_ShapeLightTexture0, sampler_ShapeLightTexture0, i.lightingUV + half2(0,e)).rgb, 0.333) - l0;
                #endif
                half2 slope;
                half2 l = ClothShade(i.uv - float2(_FoldWidth,0)), r = ClothShade(i.uv + float2(_FoldWidth,0));
                half2 d0 = ClothShade(i.uv - float2(0,_FoldWidth)), u = ClothShade(i.uv + float2(0,_FoldWidth));
                slope = half2(l.x - r.x, (d0.x - u.x) * 0.5) * half2(l.y * r.y, d0.y * u.y);
                half relief = dot(slope, toward) * 40 * _FoldStrength;
                half motif = smoothstep(0.02, 0.12, main.g - main.b); // keep painted stars and suns flat
                main.rgb *= 1 + clamp(relief, -0.45, 0.75) * (1 - motif);

                SurfaceData2D s; InputData2D d;
                InitializeSurfaceData(main.rgb, main.a, mask, s);
                InitializeInputData(i.uv, i.lightingUV, d);
                half4 o = CombinedShapeLightShared(s, d);

                // Painted gold (green above blue) or, for silver themes, the pale highlights
                half gold = smoothstep(0.06, 0.28, main.g - main.b);
                half silver = smoothstep(0.55, 0.9, min(main.r, min(main.g, main.b)));
                half metal = lerp(gold, max(gold, silver), _SilverAmount);
                half3 catchlight = min(max(0, light - 0.5), 0.9);       // only where a lamp reaches, not ambient
                o.rgb += metal * _MetalStrength * catchlight * _MetalColor.rgb * main.rgb;
                return o;
            }
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/2D/Sprite-Lit-Default"
}
