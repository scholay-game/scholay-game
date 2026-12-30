// The sharp shadows on the floor (FloorShadow): an ellipse, or the actor's own picture laid down. One flat colour, a hard
// edge, and with _Comp NotEqual every pixel is darkened once, however many layers and actors lie over each other.
// Bit 32: 64 and 128 are the puddles' (GroundWarning, FloorDecal.Once), the low ones SpriteMask's.
Shader "Scholay/FloorShadow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Cut ("Least alpha that casts", Range(0, 1)) = .5
        _Comp ("stencil test", Float) = 6
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "CanUseSpriteAtlas"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            Stencil { Ref 32 ReadMask 32 WriteMask 32 Comp [_Comp] Pass Replace }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float _Cut;
                float _Comp;
            CBUFFER_END

            Varyings vert (Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(float3(i.positionOS.xy * unity_SpriteProps.xy, i.positionOS.z));   // flipX: see SpriteFlash
                o.color = i.color * unity_SpriteColor;
                o.uv = i.uv;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a - _Cut);
                return i.color;
            }
            ENDHLSL
        }
    }
}
