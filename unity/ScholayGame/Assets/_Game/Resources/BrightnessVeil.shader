// The brightness slider (GraphicsSettings, BrightnessVeil): what is on the screen times _Gain, up to twice.
// Blend DstColor SrcColor gives 2 x source x screen, so the source is half the gain.
Shader "Scholay/BrightnessVeil"
{
    Properties { _MainTex ("Unused", 2D) = "white" {} _Gain ("Gain", Float) = 1 }
    SubShader
    {
        Tags { "Queue" = "Overlay" }
        Blend DstColor SrcColor, Zero One
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Gain;
            float4 vert (float4 at : POSITION) : SV_POSITION { return UnityObjectToClipPos(at); }
            half4 frag () : SV_Target { return half4((_Gain * .5).xxx, 1); }
            ENDHLSL
        }
    }
}
