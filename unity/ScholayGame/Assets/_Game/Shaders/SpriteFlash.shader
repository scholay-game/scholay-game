// Sprite that can be blended to a flat color (hit flash). Works with the URP 2D renderer.
// Actors share the room's light without the URP 2D lit path (which would darken them as much as the paint): ActorLighting
// sets a global ambient tint and up to 12 nearby lamps; _ActorAmbient.a is the lamps' share (0 = no room light at all).
// The flash is laid over the lit colour, so hit and wind-up flashes keep their full strength.
Shader "Scholay/SpriteFlash"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Flash ("Flash", Range(0, 1)) = 0
        _FlashColor ("Flash Color", Color) = (1, 1, 1, 1)
        // set for each sprite by LayeredCharacterView.Shade or RoomStand; left at 0 the sprite has neither foot shade nor rim
        _Body ("Feet world y, 1 / height, rim, brighter rim", Vector) = (0, 0, 0, 0)
        _UvRect ("Frame in the sheet", Vector) = (0, 0, 1, 1)
        _FlashPart ("Flash only the gold: around x, y, radius (0 = all of it); on", Vector) = (0, 0, 0, 0)
        _Puppet ("Redrawn in the puppets' yellow paper and red", Float) = 0
        _Glow ("Pixels that shine: least saturation, red, green; on", Vector) = (0, 0, 0, 0)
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
                float4 _FlashPart;       // w: only the gold pixels flash, z > 0: and of those only the ones this near to world xy (GoldFlash)
                float4 _Body;            // x: world y of the actor's feet, y: 1 / its height, z: 1 = this layer catches the rim, w: its rim is this much brighter
                float4 _UvRect;          // this frame's place in its sheet: what lies outside belongs to another frame
                float _Puppet;           // 1: 热烈's puppets, one colour map over the drawing's light and dark (ActorLighting.PuppetMaterial)
                float4 _Glow;            // which pixels are fire or lamps (RoomStand): the room does not dim them
            CBUFFER_END
            // globals from ActorLighting
            float4 _ActorAmbient;        // rgb: room light, a: the share of the lamps' light the actors take
            float _ActorDesat;           // pull towards grey
            float _ActorFoot;            // how much darker the feet are than the waist
            float4 _ActorRim;            // colour of the line along the upper edges
            float _ActorCap;             // the brightest (luma, linear) the room's own lamps can make an actor
            float _ActorLightCount;
            float4 _ActorLightPos[12];    // xy world position, z radius, w intensity
            float4 _ActorLightCol[12];    // rgb, w: 1 = a combat flash, not capped

            float4 _ActorLightFootprint[12], _ActorLightOcclusion[12];

            Varyings vert (Attributes i)
            {
                Varyings o;
                // SpriteRenderer.flipX and .color: a sprite without a property block of its own (SRP batcher) leaves both to the
                // shader; one that has a block comes mirrored and coloured already, and these two are 1 there
                float3 at = float3(i.positionOS.xy * unity_SpriteProps.xy, i.positionOS.z);
                o.positionCS = TransformObjectToHClip(at);
                o.positionWS = TransformObjectToWorld(at).xy;
                o.local = o.positionWS - TransformObjectToWorld(float3(0,0,0)).xy;
                o.color = i.color * unity_SpriteColor;
                o.uv = i.uv;
                return o;
            }

            // dark red, red, ochre, straw, paper: evenly spaced over the drawing's lightness (主创 12-23, drawing 40)
            float3 PuppetPaint(float3 rgb)
            {
                float light = dot(pow(max(rgb, 0), 1 / 2.2), float3(0.2126, 0.7152, 0.0722));
                float at = pow(saturate((light - 0.04) / 0.84), 1 / 1.45) * 4;
                float3 paint = lerp(float3(0.122, 0.035, 0.024), float3(0.541, 0.184, 0.102), saturate(at));
                paint = lerp(paint, float3(0.847, 0.659, 0.306), saturate(at - 1));
                paint = lerp(paint, float3(0.941, 0.863, 0.612), saturate(at - 2));
                paint = lerp(paint, float3(1, 0.984, 0.91), saturate(at - 3));
                return pow(paint, 2.2);
            }

            half4 frag (Varyings i) : SV_Target
            {
                half4 drawn = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                if (_Puppet > 0) drawn.rgb = PuppetPaint(drawn.rgb);
                half4 c = drawn * i.color;
                // the step in the sheet that goes one unit straight up in the world (the camera is never turned)
                float worldUp = ddy(i.positionWS.y);
                float2 uvUp = ddy(i.uv) / (abs(worldUp) > 1e-6 ? worldUp : 1e-6);
                float k = _ActorAmbient.a;
                if (k > 0)
                {
                    float3 light = _ActorAmbient.rgb, lamps = 0;
                    int n = (int)_ActorLightCount;
                    for (int j = 0; j < 12; j++)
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
                        float3 add = _ActorLightCol[j].rgb * (gain * l.w * k);
                        if (_ActorLightCol[j].w > 0) light += add; else lamps += add;
                    }
                    // the lamps fill what is left up to the cap: softly, so that walking towards one never stops changing
                    const float3 eye = float3(0.299, 0.587, 0.114);
                    float room = max(_ActorCap - dot(_ActorAmbient.rgb, eye), 0.001), sum = dot(lamps, eye);
                    if (sum > 0) light += lamps * (room * (1 - exp(-sum / room)) / sum);
                    // grey, shade and rim are mixed as the eye sees them (square root for sRGB), the light is linear
                    float3 seen = sqrt(max(c.rgb, 0));
                    seen = lerp(seen, dot(seen, eye).xxx, _ActorDesat);
                    float up = (i.positionWS.y - _Body.x) * _Body.y;   // 0 at the feet, 1 at the top of the head
                    if (_Body.y > 0)
                    {
                        seen *= 1 - _ActorFoot * pow(saturate((0.55 - up) / 0.55), 1.4);
                    }
                    seen *= sqrt(light);
                    if (_Body.z > 0)
                    {   // an upper edge: nothing of this frame two art pixels above, whichever way the sprite is turned
                        float2 above = i.uv + uvUp * 0.02;
                        float2 inside = step(_UvRect.xy, above) * step(above, _UvRect.zw);
                        float covered = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, above, 0).a * inside.x * inside.y;
                        seen = lerp(seen, seen * 0.45 + _ActorRim.rgb * (1 + _Body.w), saturate(1 - 2 * covered) * step(0.5, c.a) * _Body.z * step(0.001, _ActorRim.g)
                                    * smoothstep(0.15, 0.5, up));   // the room's light comes from above: none at the feet
                    }
                    if (_Glow.w > 0)
                    {
                        float3 own = pow(max(drawn.rgb, 0), 1 / 2.2);
                        float shines = step(_Glow.y, own.r) * step(_Glow.z, own.g) * step(_Glow.x * own.r, own.r - own.b);
                        seen = lerp(seen, sqrt(max(c.rgb, 0)), shines * _Glow.w);
                    }
                    c.rgb = seen * seen;
                }
                if (_FlashPart.w > 0)
                {   // mane, cane and gold trim take the colour in their own light and dark, the cloth stays as it is
                    float3 paint = pow(max(drawn.rgb, 0), 1 / 2.2);
                    float gold = smoothstep(0.2, 0.4, paint.r - paint.b), luma = dot(paint, float3(0.299, 0.587, 0.114));
                    if (_FlashPart.z > 0) gold *= 1 - smoothstep(0.8, 1, distance(i.positionWS, _FlashPart.xy) / _FlashPart.z);
                    float amount = _FlashPart.z > 0 ? _Flash : saturate(_Flash * 2);   // the mane's own glow keeps the drawing under it
                    c.rgb = lerp(c.rgb, _FlashColor.rgb * ((_FlashPart.z > 0 ? 0 : 0.3) + 2.2 * luma * luma), amount * gold);
                }
                else c.rgb = lerp(c.rgb, _FlashColor.rgb, _Flash);
                return c;
            }
            ENDHLSL
        }
    }
}
