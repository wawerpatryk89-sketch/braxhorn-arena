// Wiersz przewijanej listy oryginału (np. areny): przycinanie do okna listy jak RectMask2D oraz
// zanikanie przy dolnej krawędzi, tak jak mask-image: linear-gradient(#000 calc(100% - 22px), transparent).
Shader "Braxhorn/Original Interface List"
{
 Properties
 {
  [PerRendererData] _MainTex ("Texture",2D)="white" {}
  _Fade ("Bottom fade (canvas units)",Float)=22
 }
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
   struct output {float4 vertex:SV_POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;float2 canvas:TEXCOORD1;};
   sampler2D _MainTex;
   float4 _ClipRect;
   float _Fade;
   output vert(input v){output o;o.canvas=v.vertex.xy;o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color;return o;}
   fixed4 frag(output i):SV_Target
   {
    fixed4 c=tex2D(_MainTex,i.uv);
    c.a*=i.color.a;
    float2 inside=step(_ClipRect.xy,i.canvas)*step(i.canvas,_ClipRect.zw);
    c.a*=inside.x*inside.y;
    c.a*=saturate((i.canvas.y-_ClipRect.y)/max(_Fade,0.001));
    return c;
   }
   ENDCG
  }
 }
}
