Shader "Braxhorn/Original Blood"
{
 SubShader
 {
  Tags {"Queue"="Transparent" "RenderType"="Transparent"}
  Blend SrcAlpha OneMinusSrcAlpha Cull Off ZWrite Off ZTest LEqual
  Pass
  {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct input {float4 vertex:POSITION;fixed4 color:COLOR;};
   struct output {float4 vertex:SV_POSITION;fixed4 color:COLOR;};
   // Kolory krwi z oryginału są w sRGB (np. #8f1422). Projekt pracuje w przestrzeni liniowej - bez zamiany
   // ciemna czerwień wychodziła jasnoróżowa, a siniaki szare (podgląd walki 2.12.2026).
   output vert(input v){output o;o.vertex=UnityObjectToClipPos(v.vertex);o.color=v.color;
    #ifndef UNITY_COLORSPACE_GAMMA
    o.color.rgb=GammaToLinearSpace(v.color.rgb);
    #endif
    return o;}
   fixed4 frag(output i):SV_Target{return i.color;}
   ENDCG
  }
 }
}
