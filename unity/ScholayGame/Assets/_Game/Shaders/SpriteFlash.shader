// Sprite that can be blended to a flat color (hit flash). Works with the URP 2D renderer.
// Actors share the room's light without the URP 2D lit path (which would darken them as much as the paint): ActorLighting
// sets a global ambient tint and up to 8 nearby lamps, and _ActorAmbient.a says how much of it they take (0 = unlit, as before).
Shader "Scholay/SpriteFlash"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Flash ("Flash", Range(0, 1)) = 0
        _FlashColor ("Flash Color", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "CanUseSpriteAtlas" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #include "RoomSpill.hlsl"

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float2 positionWS : TEXCOORD1; float2 local : TEXCOORD2; };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float _Flash;
                float4 _FlashColor;
            CBUFFER_END
            // globals from ActorLighting
            float4 _ActorAmbient;        // rgb: room light, a: how much of the room light actors take
            float _ActorDesat;           // pull towards grey, scaled by _ActorAmbient.a
            float _ActorLightCount;
            float4 _ActorLightPos[8];    // xy world position, z radius, w intensity
            float4 _ActorLightCol[8];

            float4 _ActorLightFootprint[8], _ActorLightOcclusion[8];

            Varyings vert (Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.positionWS = TransformObjectToWorld(i.positionOS.xyz).xy;
                o.local = o.positionWS - TransformObjectToWorld(float3(0,0,0)).xy;
                o.color = i.color;
                o.uv = i.uv;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * i.color;
                float k = _ActorAmbient.a;
                if (k > 0)
                {
                    float3 light = lerp(float3(1, 1, 1), _ActorAmbient.rgb, k);
                    int n = (int)_ActorLightCount;
                    for (int j = 0; j < 8; j++)
                    {
                        if (j >= n) break;
                        float4 l = _ActorLightPos[j];
                        float f = saturate(1 - distance(i.positionWS, l.xy) / l.z);
                        float gain = f * f;
                        if (_ActorLightOcclusion[j].w > 0)
                        {
                            float reflected = RoomSpillWeight(i.positionWS, l.xy, _ActorLightFootprint[j], _ActorLightOcclusion[j]);
                            float side = clamp((l.x - i.positionWS.x) * i.local.x, -0.35, 0.35);
                            float face = saturate(0.52 + i.local.y * 0.28 + side);
                            gain += reflected * face;
                        }
                        light += _ActorLightCol[j].rgb * (gain * l.w * k);
                    }
                    half grey = dot(c.rgb, half3(0.299, 0.587, 0.114));
                    c.rgb = lerp(c.rgb, grey.xxx, _ActorDesat * k) * light;
                }
                c.rgb = lerp(c.rgb, _FlashColor.rgb, _Flash);
                return c;
            }
            ENDHLSL
        }
    }
}
