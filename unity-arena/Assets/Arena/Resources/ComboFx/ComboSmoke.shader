Shader "Braxhorn/Combo Smoke"
{
    Properties { _Color("Colour",Color)=(1,1,1,1) _Phase("Phase",Float)=0 _Seed("Seed",Float)=0 }
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent"}
        Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;float _Phase,_Seed;
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
            v2f vert(appdata_base v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy*2-1;return o;}
            float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
            float noise(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+float2(1,1)),f.x),f.y);}
            fixed4 frag(v2f i):SV_Target
            {
                // miękki kłąb mgły: krawędź poszarpana szumem, gaśnie z wiekiem
                float t=saturate(_Phase);float2 p=i.uv*2.2+_Seed;
                float n=noise(p+t*1.5)*.6+noise(p*2.3-t)*.4;
                float r=length(i.uv)+(n-.5)*.55;
                float a=smoothstep(1,.15,r)*(1-t)*(1-t)*_Color.a;
                return fixed4(_Color.rgb*(.8+n*.4),a);
            }
            ENDCG
        }
    }
}
