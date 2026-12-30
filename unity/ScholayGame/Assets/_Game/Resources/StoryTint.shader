// The light of a story scene (StoryTheatre): what is on the screen times the sheet's colour, under the HUD.
Shader "Scholay/StoryTint"
{
    Properties { [PerRendererData] _MainTex ("Colours", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend DstColor Zero, Zero One
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct V { float4 at : POSITION; float4 tint : COLOR; float2 uv : TEXCOORD0; };
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct F { float4 at : SV_POSITION; half4 tint : COLOR; float2 uv : TEXCOORD0; };
            // the renderer's colour comes by the vertices or by unity_SpriteColor, whichever way the platform batches
            F vert (V v) { F o; o.at = TransformObjectToHClip(v.at.xyz); o.tint = v.tint * unity_SpriteColor; o.uv = v.uv; return o; }
            half4 frag (F i) : SV_Target { return half4(i.tint.rgb * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb, 1); }
            ENDHLSL
        }
    }
}
