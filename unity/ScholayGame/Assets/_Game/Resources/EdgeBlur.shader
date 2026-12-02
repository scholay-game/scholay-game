// Hit blur: a blurred low-resolution copy of the frame, shown only toward the edges of the screen (clear in the middle).
Shader "Scholay/EdgeBlur"
{
    Properties
    {
        _MainTex ("Frame", 2D) = "white" {}
        _Strength ("Strength", Range(0, 1)) = 1
        _Inner ("Clear radius", Range(0, 1.5)) = 0.45
        _Outer ("Full radius", Range(0, 1.5)) = 1.05
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        ZWrite Off ZTest Always Cull Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Strength, _Inner, _Outer;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 t = _MainTex_TexelSize.xy * 1.6;
                fixed3 c = tex2D(_MainTex, i.uv).rgb * 0.2;
                c += tex2D(_MainTex, i.uv + float2(t.x, 0)).rgb * 0.125;
                c += tex2D(_MainTex, i.uv - float2(t.x, 0)).rgb * 0.125;
                c += tex2D(_MainTex, i.uv + float2(0, t.y)).rgb * 0.125;
                c += tex2D(_MainTex, i.uv - float2(0, t.y)).rgb * 0.125;
                c += tex2D(_MainTex, i.uv + t).rgb * 0.075;
                c += tex2D(_MainTex, i.uv - t).rgb * 0.075;
                c += tex2D(_MainTex, i.uv + float2(t.x, -t.y)).rgb * 0.075;
                c += tex2D(_MainTex, i.uv + float2(-t.x, t.y)).rgb * 0.075;
                float d = length((i.uv - 0.5) * 2.0);          // 0 centre, 1 middle of an edge, 1.41 corner
                float a = smoothstep(_Inner, _Outer, d) * _Strength;
                return fixed4(c, a);
            }
            ENDCG
        }
    }
}
