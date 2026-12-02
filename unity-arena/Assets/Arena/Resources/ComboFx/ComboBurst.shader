Shader "Braxhorn/Combo Burst"
{
    Properties { _Color("Colour",Color)=(1,1,1,1) _Phase("Phase",Float)=0 _Seed("Seed",Float)=0 }
    SubShader
    {
        Tags {"Queue"="Transparent+10" "RenderType"="Transparent"}
        Blend One One ZWrite Off ZTest Always Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;float _Phase,_Seed;
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
            v2f vert(appdata_base v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy*2-1;return o;}
            fixed4 frag(v2f i):SV_Target
            {
                float r=length(i.uv),a=atan2(i.uv.y,i.uv.x),t=saturate(_Phase),fade=1-t;
                float ring=smoothstep(.07,0,abs(r-lerp(.12,.9,sqrt(t))))*fade;
                float rays=pow(saturate(cos(a*9+_Seed)*.5+.5),8)*smoothstep(lerp(.3,1,t),0,r)*fade*1.3;
                float core=smoothstep(lerp(.4,.05,t),0,r)*fade*fade*1.8;
                return fixed4(_Color.rgb*(ring+rays+core),1);
            }
            ENDCG
        }
    }
}
