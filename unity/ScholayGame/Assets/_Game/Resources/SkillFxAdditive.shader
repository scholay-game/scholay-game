// Glowing skill effect layers (lava, fire, sparks): ADDED to the scene as light instead of painted over it, so the
// dark room shows through and the glow reads as light. _Intensity above 1 pushes the brightest parts over the bloom
// threshold (SceneAmbience's bloom starts at 1). The renderer's colour tints the layer, its alpha fades it.
// The SRP batcher leaves the vertices white and unflipped and hands over the renderer's colour and flip as
// unity_SpriteColor and unity_SpriteProps; without it (a renderer with a property block) these are 1 and the vertices
// carry both. So both are always multiplied in, as in URP's own sprite shaders.
Shader "Scholay/SkillFxAdditive"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Intensity ("Intensity", Float) = 1.6
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "CanUseSpriteAtlas" = "True" }
        Blend One One
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
            CBUFFER_END

            Varyings vert (Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(float3(i.positionOS.xy * unity_SpriteProps.xy, i.positionOS.z));
                o.color = i.color * unity_SpriteColor;
                o.uv = i.uv;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half3 light = c.rgb * c.a * i.color.rgb * i.color.a * _Intensity;
                return half4(light, 0);
            }
            ENDHLSL
        }
    }
}
