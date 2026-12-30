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
        [PerRendererData] _Mark ("pattern, art aspect, fade out", Vector) = (0, 1, 0, 0)
        _Bit ("stencil bit (puddles: each pixel once)", Float) = 0
        _Comp ("stencil test", Float) = 8
        _Pass ("stencil write", Float) = 0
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
            Stencil { Ref [_Bit] ReadMask [_Bit] WriteMask [_Bit] Comp [_Comp] Pass [_Pass] }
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
                bool round_ = pattern == 0 || pattern == 4 || pattern >= 6;   // 5 aim line tiles like a band, 6 crescent and 7+ zones are one picture
                float2 tc;
                if (pattern == 13)
                {   // 咒之蛹's net: three pictures one above the other, slack, drawn in, pulled tight, in turn as the clock runs
                    float t = saturate((i.tint.a - .36) / .54);
                    float state = t < .45 ? 0 : t < .8 ? 1 : 2;
                    tc = float2(uv.x * .5 + .5, (uv.y * .498 + .5 + 2 - state) / 3);
                    half4 cloth = SAMPLE_TEXTURE2D_LOD(_DecalTex, sampler_DecalTex, tc, 0);
                    float3 c = lerp(cloth.rgb * .6, cloth.rgb * i.tint.rgb * .72, .12 + .2 * t);   // dusty cloth, a little violet soaking in; its own colours, no light
                    return half4(c, cloth.a * lerp(smoothstep(0, .12, t) * .8, .95, t) * (1 - _Mark.z));
                }
                if (pattern == 14)
                {   // 狄罚's wheel: the tint's green says which pair of its six sectors is safe, its blue how far it has come in.
                    // The others redden from the hub outward as the clock runs: paint heating up, no light of its own
                    half4 w = SAMPLE_TEXTURE2D_LOD(_DecalTex, sampler_DecalTex, uv * .5 + .5, 0);
                    int pair = (int)floor(frac(atan2(uv.x, uv.y) / 6.2831853 + 1.0 / 12) * 6) % 3;
                    float lit = pair == (int)round((i.tint.g - .1) / .4) ? 0 : 1;
                    float t = saturate((i.tint.a - .36) / .54), on = step(.96, i.tint.a), wl = dot(w.rgb, float3(.30, .59, .11));
                    float heat = lit * max(on, 1 - smoothstep(t * 1.15 - .18, t * 1.15 + .04, length(uv)));
                    float3 paint = w.rgb * lerp(.42, .72, 1 - lit);
                    paint = lerp(paint, float3(.80, .12, .045) * (.2 + 1.25 * wl) * lerp(.85, 1.25, on), heat * .9);
                    return half4(paint, w.a * .93 * i.tint.b * (1 - _Mark.z));
                }
                if (pattern == 15 || pattern == 16)
                {   // 电鳗电池's puddles. The tint's red says which of four shapes. 16: the damp floor round one, under all of them.
                    int shape = clamp((int)round((i.tint.r - .1) / .25), 0, 3);
                    float2 at = uv * .49 + .5, cell = float2(shape % 2, shape / 2);
                    if (pattern == 16)
                    {
                        half4 damp = SAMPLE_TEXTURE2D_LOD(_DecalTex, sampler_DecalTex, float2((at.x + cell.x) / 2, (at.y + 1 - cell.y) / 2), 0);
                        clip(damp.a - .04);
                        return half4(damp.rgb, damp.a * i.tint.a * (1 - _Mark.z));
                    }
                    // 15, the water: still, thin current crawling out over it as the clock runs, thick when it is live. Four shapes and
                    // the two currents in one sheet; the current jumps about, mirrored another way a dozen times a second
                    float t = saturate((i.tint.a - .36) / .54), on = step(.96, i.tint.a);
                    float slow = sin(_Time.y * 1.1 + at.y * 17 + _Area.x) * .004;   // the reflections waver, the outline stays
                    half4 w = SAMPLE_TEXTURE2D_LOD(_DecalTex, sampler_DecalTex, float2((at.x + cell.x) / 2, (at.y + 2 - cell.y) / 3), 0);
                    clip(w.a - .3);
                    half4 moved = SAMPLE_TEXTURE2D_LOD(_DecalTex, sampler_DecalTex, float2((clamp(at.x + slow, .01, .99) + cell.x) / 2, (at.y + 2 - cell.y) / 3), 0);
                    w.rgb = moved.a > .3 ? moved.rgb : w.rgb;
                    float beat = floor(_Time.y * lerp(9, 16, t)) + floor(_Area.x * 3.1 + _Area.y * 7.7);
                    float2 way = float2(frac(sin(beat * 12.99) * 437.5) < .5 ? -1 : 1, frac(sin(beat * 78.23) * 237.1) < .5 ? -1 : 1);
                    float2 av = uv * way * .49 + .5;
                    half4 thin = SAMPLE_TEXTURE2D_LOD(_DecalTex, sampler_DecalTex, float2(av.x / 2, av.y / 3), 0);
                    half4 thick = SAMPLE_TEXTURE2D_LOD(_DecalTex, sampler_DecalTex, float2((av.x + 1) / 2, av.y / 3), 0);
                    float out_ = smoothstep(.02, .12, t) * (1 - smoothstep(.25 + t, .4 + t, length(uv))) * (.35 + .65 * t);
                    float4 arc = lerp(float4(thin.rgb * .85, thin.a * out_), float4(thick.rgb * .95, thick.a), on);
                    float3 c = lerp(w.rgb * lerp(1, 1.35, max(t * .6, on)), arc.rgb, arc.a);
                    return half4(c, max(w.a, arc.a) * (1 - _Mark.z));
                }
                if (pattern == 17)
                {   // 讲解员机甲's beam where it lies on the floor: a projector's strip of light, as deep as it hits. The tint's alpha is
                    // how bright: dim and flickering while it only shows where, 1 when it hurts. Its scan lines slip now and then
                    float on = step(.96, i.tint.a), jump = floor(_Time.y * 11), tile = 2 * _Area.w * _Mark.y;
                    float row = floor((uv.y * .5 + .5) * 9), slip = step(.86, frac(sin(jump * 7.13 + row * 31.7) * 911.3)) * .06;
                    tc = float2(((uv.x + 1) * halfWidth) / (tile * 1.9) + jump * .037 + slip, uv.y * .497 + .5);
                    half4 b = SAMPLE_TEXTURE2D_LOD(_DecalTex, sampler_DecalTex, tc, 0);
                    b.a *= .82 + .18 * sin(x * .83 + _Time.y * 2.3) * sin(x * .37 - _Time.y);   // no two stretches of it as bright
                    float ends = smoothstep(0, .7, (1 - abs(uv.x)) * halfWidth);
                    return half4(b.rgb * lerp(.8, 1.12, on), b.a * ends * i.tint.a * (1 - _Mark.z));
                }
                if (pattern == 18)
                {   // dust and plaster sifting down where something heavy is on its way: specks first, then the whole patch, as wide as it
                    // hits. Its own colours, turned another way at each place (the tint's red says how far)
                    float t = saturate((i.tint.a - .36) / .54), a = i.tint.r * 6.2831853, s = sin(a), c = cos(a);
                    float2 at = float2(uv.x * c - uv.y * s, uv.x * s + uv.y * c);
                    // the art is one patch of 1.3: a larger place repeats its rim round it and its middle inside, never blown up
                    float many = max(1, round(halfWidth / 1.5)), rim = 1 - (1 - length(at)) * max(1, halfWidth / 1.5), turn = atan2(at.y, at.x) * many;
                    float2 speck = floor(at * 34 * many), inner = float2(frac(sin(dot(speck, float2(41.3, 289.1))) * 15731.7), frac(sin(dot(speck, float2(97.7, 57.3))) * 28411.3)) * .7 - .35, take = many < 1.5 ? at : rim > .5 ? float2(cos(turn), sin(turn)) * rim : inner;
                    half4 w = SAMPLE_TEXTURE2D_LOD(_DecalTex, sampler_DecalTex, take * .5 + .5, 0);
                    float2 cell = floor(at * 16 * many); float grain = frac(sin(dot(cell, float2(12.9898, 78.233))) * 43758.5453);
                    float shown = step(grain, t * 1.7 + .06) * smoothstep(0, .1, t);
                    return half4(w.rgb * .78, w.a * shown * lerp(.62, .92, t) * step(length(uv), 1) * (1 - _Mark.z));
                }
                if (pattern == 19)
                {   // 誓约圣像's light on a line: flakes of it catch one after another as the clock runs, all of them when it burns.
                    // Ochre, on the floor, no light of its own
                    float t = saturate((i.tint.a - .36) / .54), on = step(.96, i.tint.a), tile = 2 * _Area.w * _Mark.y;
                    float along = (uv.x + 1) * halfWidth;
                    half4 b = SAMPLE_TEXTURE2D_LOD(_DecalTex, sampler_DecalTex, float2(along / tile + _Area.y * .37, uv.y * .497 + .5), 0);
                    b.rgb = lerp(b.rgb, dot(b.rgb, float3(.30, .59, .11)) * float3(1.12, 1.0, .74), .4);
                    float2 cell = float2(floor(along / .55 + floor(uv.y * 2) * .37), floor(uv.y * 2)); float grain = frac(sin(dot(cell, float2(12.9898, 78.233)) + _Area.y) * 43758.5453);
                    float lit = max(on, smoothstep(grain * .8, grain * .8 + .12, t)), waver = .92 + .08 * sin(_Time.y * 9 + grain * 40);
                    float ends = smoothstep(0, .5, (1 - abs(uv.x)) * halfWidth);
                    return half4(b.rgb * lerp(lerp(.42, .7, lit), 1.02, on) * waver, b.a * ends * lerp(lerp(.16, .7, lit) * smoothstep(0, .1, t), .88, on) * (1 - _Mark.z));
                }
                if (pattern == 20)
                {   // 食梦貘's haze on a line: it comes in from its end of the line and drifts the way the wave will go
                    float t = saturate((i.tint.a - .36) / .54), on = step(.96, i.tint.a), tile = 2 * _Area.w * _Mark.y, along = (uv.x + 1) * halfWidth;
                    half4 b = SAMPLE_TEXTURE2D_LOD(_DecalTex, sampler_DecalTex, float2((along - _Time.y * .55) / tile + _Area.y * .37, (uv.y + .05 * sin(along * 1.3 + _Time.y * 1.9)) * .49 + .5), 0);
                    float come = max(on, 1 - smoothstep(t * 1.5 - .35, t * 1.5, along / (2 * halfWidth))), ends = smoothstep(0, .6, (1 - abs(uv.x)) * halfWidth);
                    return half4(b.rgb * lerp(.62, .95, max(on, t)), b.a * ends * come * lerp(.5, .86, max(on, t)) * (1 - _Mark.z));
                }
                if (round_) tc = uv * .5 + .5;
                else
                {
                    // bands repeat the art in floor units from their back end (the attacker's side)
                    float tile = 2 * _Area.w * _Mark.y;
                    tc = float2((uv.x + 1) * halfWidth / tile, uv.y * .5 + .5);
                }
                half4 art = SAMPLE_TEXTURE2D(_DecalTex, sampler_DecalTex, tc);
                float lum = dot(art.rgb, float3(.30, .59, .11));

                if (pattern == 4 || pattern >= 7)   // player marker and friendly marks (doors, prints under things, lines):
                {                                     // paint on the floor, matte, steady (the lead, list 5: no highlight, no glow)
                    float k = pattern == 9 ? .45 + .55 * lum : .25 + .95 * lum;
                    return half4(i.tint.rgb * k, art.a * i.tint.a);
                }

                // Enemy warning, a red print on the floor (the lead, 12-19: 地面贴图, edges fading): the tint alpha carries
                // the windup clock (AttackFootprint.Draw). It thickens from the middle outward on a soft front, is solid on
                // the strike, every edge melts into the floor, and it never glows. _Mark.z: fading out (FloorDecal.Ghost).
                float active = step(.96, i.tint.a);
                float p = saturate((i.tint.a - .36) / .54);
                float r = round_ ? length(uv) : abs(uv.y);
                float front = .12 + p;
                float filled = max(active, 1 - smoothstep(front - .22, front + .08, r));
                float edge = 1 - smoothstep(.72, 1, round_ ? length(uv) : max(abs(uv.x), abs(uv.y)));
                float3 m = i.tint.rgb * (.38 + .38 * lum);   // darker than the tint: paint, not light
                float a = art.a * edge * lerp(.14, lerp(.45, .68, p), filled);
                a = lerp(a * smoothstep(0, .18, p), art.a * edge * .78, active) * (1 - _Mark.z);   // eases in at the start
                return half4(m, a);
            }
            ENDHLSL
        }
    }
}
