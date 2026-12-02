Shader "Braxhorn/Combo Burst"
{
    Properties { _Color("Colour",Color)=(1,1,1,1) _Phase("Phase",Float)=0 }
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
            fixed4 _Color;float _Phase;
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
            v2f vert(appdata_base v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy*2-1;return o;}
            fixed4 frag(v2f i):SV_Target
            {
                // krótki błysk: jasny środek gaśnie szybko, cienki pierścień rozchodzi się na zewnątrz
                float r=length(i.uv),t=saturate(_Phase),fade=1-t;
                float core=smoothstep(lerp(.35,.08,t),0,r)*fade*fade*1.1;
                float ring=smoothstep(.06,0,abs(r-lerp(.15,.95,sqrt(t))))*fade*.8;
                return fixed4(_Color.rgb*(core+ring),1);
            }
            ENDCG
        }
    }
}
