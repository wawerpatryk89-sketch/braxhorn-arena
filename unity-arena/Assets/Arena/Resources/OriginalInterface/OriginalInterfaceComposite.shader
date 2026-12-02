// Interfejs oryginału jest składany w przestrzeni gamma (jak w przeglądarce) do osobnej tekstury.
// Ten shader pokazuje tę teksturę na ekranie: w projekcie liniowym zamienia wartości gamma na liniowe,
// żeby bufor ekranu (sRGB) zapisał dokładnie te same kolory co oryginał.
Shader "Braxhorn/Original Interface Composite"
{
 Properties {[PerRendererData] _MainTex ("Texture",2D)="white" {}}
 SubShader
 {
  Tags {"Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane"}
  Cull Off Lighting Off ZWrite Off ZTest Always Blend One Zero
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
   fixed4 frag(output i):SV_Target
   {
    half4 c=tex2D(_MainTex,i.uv);
    #ifndef UNITY_COLORSPACE_GAMMA
    c.rgb=half3(GammaToLinearSpaceExact(c.r),GammaToLinearSpaceExact(c.g),GammaToLinearSpaceExact(c.b));
    #endif
    return fixed4(c.rgb,1);
   }
   ENDCG
  }
 }
}
