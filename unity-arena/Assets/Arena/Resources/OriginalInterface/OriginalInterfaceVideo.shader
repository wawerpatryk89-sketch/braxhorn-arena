// Film/wideo wewnątrz interfejsu składanego w przestrzeni gamma: tekstura wideo jest próbkowana
// liniowo, więc zamieniamy ją z powrotem na wartości gamma, zanim zostaną nałożone elementy oryginału.
Shader "Braxhorn/Original Interface Video"
{
 Properties {[PerRendererData] _MainTex ("Texture",2D)="black" {}}
 SubShader
 {
  Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane"}
  Cull Off Lighting Off ZWrite Off ZTest Always Blend SrcAlpha OneMinusSrcAlpha
  Pass
  {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct input {float4 vertex:POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;};
   struct output {float4 vertex:SV_POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;};
   sampler2D _MainTex;
   output vert(input v){output o;o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color;return o;}
   fixed4 frag(output i):SV_Target
   {
    half4 c=tex2D(_MainTex,i.uv);
    #ifndef UNITY_COLORSPACE_GAMMA
    c.rgb=half3(LinearToGammaSpaceExact(c.r),LinearToGammaSpaceExact(c.g),LinearToGammaSpaceExact(c.b));
    #endif
    return fixed4(c.rgb,i.color.a);
   }
   ENDCG
  }
 }
}
