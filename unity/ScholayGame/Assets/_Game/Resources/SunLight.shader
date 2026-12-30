// 第 6 章日影's light (SunPatch): as SkillFxAdditive, but inside the open doorway (_Hole: world x min, y min, x max, y max)
// only _InHole of it shows, so the depth behind the door keeps its dark.
Shader "Scholay/SunLight"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Intensity ("Intensity", Float) = 1.6
        _Hole ("Doorway (world)", Vector) = (0, 0, 0, 0)
        _InHole ("Light in the doorway", Float) = .2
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
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float2 world : TEXCOORD1; };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
                float4 _Hole;
                float _InHole;
            CBUFFER_END

            Varyings vert (Attributes i)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(float3(i.positionOS.xy * unity_SpriteProps.xy, i.positionOS.z));
                o.positionCS = TransformWorldToHClip(world);
                o.world = world.xy;
                o.color = i.color * unity_SpriteColor;
                o.uv = i.uv;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half3 light = c.rgb * c.a * i.color.rgb * i.color.a * _Intensity;
                float2 inside = step(_Hole.xy, i.world) * step(i.world, _Hole.zw);
                return half4(light * lerp(1, _InHole, inside.x * inside.y), 0);
            }
            ENDHLSL
        }
    }
}
