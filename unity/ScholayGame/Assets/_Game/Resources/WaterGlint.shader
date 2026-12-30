Shader "Scholay/WaterGlint"
{
    // Light running over painted water (the camp's fall, pool and stream): the painting is not redrawn, only brightened in
    // short threads that travel along the flow, in the painting's own grain. _Flow comes from scripts/camp_scene.py:
    // R strength, G distance along the flow (wraps at 256 texels), B thread, A 1 running water / .5 rings spreading.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "black" {}
        _Flow ("Flow", 2D) = "black" {}
        _Tint ("Tint", Color) = (.42, .9, .82, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend One One
        Cull Off
        ZWrite Off
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Flow); SAMPLER(sampler_Flow);
            half4 _Tint;
            struct V { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };
            V vert(float3 pos : POSITION, float2 uv : TEXCOORD0)
            {
                V o; o.clip = TransformWorldToHClip(TransformObjectToWorld(pos)); o.uv = uv; return o;
            }
            float Hash(float n) { return frac(sin(n * 12.9898) * 43758.5453); }
            half4 frag(V i) : SV_Target
            {
                float4 f = SAMPLE_TEXTURE2D(_Flow, sampler_Flow, i.uv);
                float along = round(f.g * 255), thread = round(f.b * 255);
                float t = floor(_Time.y * 12) / 12;   // steps like a drawn animation
                float glint;
                if (f.a < .75)
                {   // rings go out from the fall
                    float p = frac((along - t * 14) / 64);
                    glint = smoothstep(.0, .06, p) * (1 - smoothstep(.06, .2, p)) * .55;
                }
                else
                {
                    float h = Hash(thread), p = frac((along - t * lerp(34, 60, Hash(thread + 91))) / 64 + h);
                    glint = (1 - smoothstep(0, .16, 1 - p)) * step(.45, Hash(thread + 37)) * .7;
                }
                return half4(_Tint.rgb * (glint * f.r), 0);
            }
            ENDHLSL
        }
    }
}
