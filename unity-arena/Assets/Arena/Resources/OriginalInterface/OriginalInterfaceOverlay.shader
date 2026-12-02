// Interfejs oryginału nad sceną walki (HUD, przyciski): tekstura jest składana w przestrzeni gamma
// z przezroczystym tłem (kolor pomnożony przez alfę). Tu wraca na ekran nad obrazem z kamery gry.
Shader "Braxhorn/Original Interface Overlay"
{
 Properties {[PerRendererData] _MainTex ("Texture",2D)="black" {}}
 SubShader
 {
  Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane"}
  Cull Off Lighting Off ZWrite Off ZTest Always Blend One OneMinusSrcAlpha
  Pass
  {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct input {float4 vertex:POSITION;float2 uv:TEXCOORD0;};
   struct output {float4 vertex:SV_POSITION;float2 uv:TEXCOORD0;};
   sampler2D _MainTex;
   output vert(input v){output o;o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;return o;}
   half4 frag(output i):SV_Target
   {
    half4 c=tex2D(_MainTex,i.uv);
    half a=saturate(c.a);
    half3 rgb=a>0.0001?saturate(c.rgb/a):half3(0,0,0);
    #ifndef UNITY_COLORSPACE_GAMMA
    rgb=half3(GammaToLinearSpaceExact(rgb.r),GammaToLinearSpaceExact(rgb.g),GammaToLinearSpaceExact(rgb.b));
    #endif
    return half4(rgb*a,a);
   }
   ENDCG
  }
 }
}
