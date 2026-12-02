Shader "Scholay/BackhopEcho"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Ring ("Cancel ring", Float) = 0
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
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;
            CBUFFER_START(UnityPerMaterial)
                float _Ring;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 ivory = half3(1, .95, .78);
                half3 gold = half3(1, .49, .055);
                if (_Ring > .5)
                {
                    float2 p = i.uv * 2 - 1;
                    float radius = length(p);
                    float angle = atan2(p.y, p.x);
                    float width = .016 + .043 * pow(.5 + .5 * cos(2 * angle + .8), 2);
                    float edge = abs(radius - .86);
                    float aa = max(fwidth(radius), .002);
                    float rim = 1 - smoothstep(width, width + aa, edge);
                    float glow = (1 - smoothstep(0, width * 2.8 + aa, edge)) * .34;
                    return half4(lerp(gold, ivory, 1 - smoothstep(0, width, edge)),
                                 i.color.a * max(rim, glow));
                }

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float2 d = _MainTex_TexelSize.xy * 2;
                half neighbor = min(
                    min(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(d.x, 0)).a,
                        SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv - float2(d.x, 0)).a),
                    min(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(0, d.y)).a,
                        SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv - float2(0, d.y)).a));
                // Preserve the attack's shapes on dark and light backgrounds. Even Buck's
                // dark shirt and fur have a lit interior distinguishable from the real actor.
                half value = sqrt(saturate(dot(tex.rgb, half3(.299, .587, .114))));
                half3 ink = lerp(half3(.37, .09, .035), gold, saturate(value * 2.4));
                ink = lerp(ink, ivory, saturate((value - .28) * 2));
                return half4(lerp(ink, ivory, saturate((tex.a - neighbor) * 2)), tex.a * i.color.a);
            }
            ENDHLSL
        }
    }
}
