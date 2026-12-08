Shader "Scholay/RoomSpill"
{
    Properties { [PerRendererData] _MainTex ("Sprite", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        // Modulate the painted surface: black outlines stay black and tiles keep their surface detail.
        Blend DstColor One
        ColorMask RGB
        Cull Off
        ZWrite Off
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Shaders/RoomSpill.hlsl"
            float4 _SpillSource, _SpillFootprint, _SpillOcclusion, _SpillColor;
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            struct Varyings { float4 clip : SV_POSITION; float2 world : TEXCOORD0; float2 uv : TEXCOORD1; half4 tint : COLOR; };
            Varyings vert(float3 position : POSITION, float2 uv : TEXCOORD0, half4 tint : COLOR)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(world);
                o.world = world.xy;
                o.uv = uv;
                o.tint = tint;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                if (_SpillOcclusion.w <= 0)
                    return half4(i.tint.rgb * i.tint.a * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a, 0);
                float w = RoomSpillWeight(i.world, _SpillSource.xy, _SpillFootprint, _SpillOcclusion);
                return half4(_SpillColor.rgb * w, 0);
            }
            ENDHLSL
        }
    }
}
