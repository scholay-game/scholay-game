Shader "Scholay/GroundWarning"
{
    // Painted floor marks (FloorDecal): the art is a top-down texture; this shader lays it on the floor in the room's
    // perspective. The quad's corners are moved onto the floor area (x / depth -> screen with the actors' depth rule),
    // and every pixel is mapped back to x / depth exactly, so the art never bends along the triangle seam.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite (unused, keeps SpriteRenderer happy)", 2D) = "white" {}
        [PerRendererData] _DecalTex ("Floor art", 2D) = "white" {}
        [PerRendererData] _Area ("x, depth, signed half width, half depth", Vector) = (0, 1, 1, 1)
        [PerRendererData] _Mark ("pattern, art aspect", Vector) = (0, 1, 0, 0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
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

            TEXTURE2D(_DecalTex); SAMPLER(sampler_DecalTex);
            float4 _Area, _Mark;
            float4 _FloorRule;   // FloorY, FrontStep, Shrink, MaxDepth (DepthBody)
            float4 _FloorLean;   // on, room centre x (PerspectiveFloor)

            struct Varyings { float4 clip : SV_POSITION; float2 world : TEXCOORD0; half4 tint : COLOR; };

            float Scale(float d) { return 1 - _FloorRule.z * d; }
            float ScreenY(float d) { return _FloorRule.x + _FloorRule.y * (d - .5 * _FloorRule.z * d * d); }
            float DepthAt(float y)
            {
                float o = (y - _FloorRule.x) / _FloorRule.y, disc = max(1 - 2 * _FloorRule.z * o, 0);
                return (1 - sqrt(disc)) / _FloorRule.z;
            }
            // Joint drift: how far the floor's line through the centre x has moved sideways at depth d.
            float Drift(float d) { return _FloorLean.x * (_Area.x - _FloorLean.y) * (Scale(d) - Scale(_Area.y)); }

            Varyings vert(float3 pos : POSITION, float2 uv : TEXCOORD0, half4 tint : COLOR)
            {
                Varyings o;
                // corner of the area, a little outside it so the curved depth steps never cut the art
                float2 corner = (uv * 2 - 1) * 1.08;
                float d = _Area.y + corner.y * _Area.w;
                float x = _Area.x + corner.x * abs(_Area.z) * Scale(d) / Scale(_Area.y) + Drift(d);
                float3 world = float3(x, ScreenY(d), 0);
                o.clip = TransformWorldToHClip(world);
                o.world = world.xy;
                o.tint = tint;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float d = DepthAt(i.world.y);
                float x = _Area.x + (i.world.x - _Area.x - Drift(d)) * Scale(_Area.y) / Scale(d);
                float halfWidth = abs(_Area.z), facing = sign(_Area.z);
                float2 uv = float2((x - _Area.x) / halfWidth * facing, (d - _Area.y) / _Area.w);
                clip(1 - max(abs(uv.x), abs(uv.y)));

                int pattern = (int)round(_Mark.x);
                bool round_ = pattern == 0 || pattern == 4 || pattern == 6;   // 5 aim line tiles like a band, 6 crescent is one picture
                float2 tc;
                if (round_) tc = uv * .5 + .5;
                else
                {
                    // bands repeat the art in floor units from their back end (the attacker's side)
                    float tile = 2 * _Area.w * _Mark.y;
                    tc = float2((uv.x + 1) * halfWidth / tile, uv.y * .5 + .5);
                }
                half4 art = SAMPLE_TEXTURE2D(_DecalTex, sampler_DecalTex, tc);
                float lum = dot(art.rgb, float3(.30, .59, .11));

                if (pattern == 4)   // player marker: tint only, steady
                {
                    float3 c = lerp(i.tint.rgb * (.25 + .95 * lum), float3(1, .98, .9), pow(lum, 4) * .45);
                    return half4(c, art.a * i.tint.a);
                }

                // Enemy warning: the tint alpha carries the windup clock (AttackFootprint.Draw).
                float active = step(.96, i.tint.a);
                float progress = saturate((i.tint.a - .36) / .54);
                float reach = round_ ? length(uv) : abs(uv.y);
                float charged = max(active, step(reach, .14 + .86 * progress));
                float3 c = i.tint.rgb * (.22 + 1.05 * lum) * (1 + .3 * charged);
                c = lerp(c, float3(1, .96, .83), pow(lum, 3) * (.25 + .5 * active));
                float wide = round_ ? 0 : smoothstep(2.5, 5, halfWidth);
                float alpha = art.a * lerp(.5, .92, progress) * lerp(.72, 1, charged) * lerp(1, .72, wide);
                alpha = lerp(alpha, art.a, active);
                return half4(c, alpha);
            }
            ENDHLSL
        }
    }
}
