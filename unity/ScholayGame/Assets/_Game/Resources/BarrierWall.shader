Shader "Scholay/BarrierWall"
{
    // A zone's edge drawn as a transparent wall of no thickness standing on the floor (BarrierWall.cs): the quad's corners
    // go to the two floor points (x, depth) of the edge and up by the wall's height, scaled with depth like the actors.
    // The art is a painted veil (white, alpha fading upward) tiled along the edge; the tint gives colour and strength.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite (unused, keeps SpriteRenderer happy)", 2D) = "white" {}
        [PerRendererData] _WallTex ("Veil art", 2D) = "white" {}
        [PerRendererData] _Face ("x0, depth0, x1, depth1", Vector) = (0, 1, 1, 1)
        [PerRendererData] _Wall ("height, tile width, edge length", Vector) = (1, 2, 1, 0)
        [PerRendererData] _Ends ("fade length at the start, at the end (0: joined to the next face)", Vector) = (0, 0, 0, 0)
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

            TEXTURE2D(_WallTex); SAMPLER(sampler_WallTex);
            float4 _Face, _Wall, _Ends;
            float4 _FloorRule;   // FloorY, FrontStep, Shrink, MaxDepth (DepthBody, set by FloorDecal)

            struct Varyings { float4 clip : SV_POSITION; float2 tc : TEXCOORD0; float2 at : TEXCOORD1; half4 tint : COLOR; };

            float Scale(float d) { return 1 - _FloorRule.z * d; }
            float ScreenY(float d) { return _FloorRule.x + _FloorRule.y * (d - .5 * _FloorRule.z * d * d); }

            Varyings vert(float3 pos : POSITION, float2 uv : TEXCOORD0, half4 tint : COLOR)
            {
                Varyings o;
                float d = lerp(_Face.y, _Face.w, uv.x);
                float x = lerp(_Face.x, _Face.z, uv.x);
                float3 world = float3(x, ScreenY(d) + uv.y * _Wall.x * Scale(d), 0);
                o.clip = TransformWorldToHClip(world);
                o.tc = float2(uv.x * _Wall.z / _Wall.y, uv.y);
                o.at = float2(uv.x * _Wall.z, uv.y);   // along the edge in world units, up the wall 0..1
                o.tint = tint;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 art = SAMPLE_TEXTURE2D(_WallTex, sampler_WallTex, i.tc);
                // soft everywhere it ends (the lead, 12-18: no hard edge where it fades): the foot melts into the floor,
                // the top thins out on top of the veil's own fade, an open end fades out along the edge
                float soft = smoothstep(0, .3, i.at.y * _Wall.x) * (1 - smoothstep(.55, 1, i.at.y));   // foot: over .3 world units
                if (_Ends.x > 0) soft *= smoothstep(0, _Ends.x, i.at.x);
                if (_Ends.y > 0) soft *= smoothstep(0, _Ends.y, _Wall.z - i.at.x);
                return half4(i.tint.rgb, art.a * i.tint.a * soft);
            }
            ENDHLSL
        }
    }
}
