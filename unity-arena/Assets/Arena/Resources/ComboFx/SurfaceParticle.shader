Shader "Braxhorn/Surface Particle"
{
    // Drobiny efektów podłoża i iskry trafień z oryginału v271 (spawnHitVFX, contactFeedback): kształty z CSS.
    Properties { _Color("Colour",Color)=(1,1,1,1) _Alpha("Opacity",Float)=1 _Shape("Shape",Float)=0 _Glow("Glow pad",Float)=1 }
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Blend SrcAlpha OneMinusSrcAlpha ZWrite Off ZTest LEqual Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;float _Alpha,_Shape,_Glow;
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
            v2f vert(appdata_base v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy*2-1;return o;}
            // gradient CSS (ellipse, farthest-corner): t = r/√2; przystanki a0 przy 0, a1 przy s1, 0 przy s2
            float Grad(float r,float a0,float a1,float s1,float s2){float t=r*.70710678;return t<s1?lerp(a0,a1,t/s1):lerp(a1,0,saturate((t-s1)/(s2-s1)));}
            fixed4 frag(v2f i):SV_Target
            {
                float2 p=i.uv*_Glow;float r=length(p);float a=0;float3 c=_Color.rgb;int shape=(int)round(_Shape);
                if(shape==0){float edge=fwidth(r)+.02;a=1-smoothstep(1-edge,1,r);if(_Glow>1.01)a=max(a,.55*exp(-pow(max(0,r-1)/(_Glow-1)*2.2,2)));}
                else if(shape==1){if(r>1)discard;a=Grad(r,.87,.47,.35,.72);}
                else if(shape==2){float2 q=abs(p);if(q.x>1||q.y>1)discard;a=1;}
                else if(shape==3){if(r>1)discard;a=smoothstep(.72,.82,r);}
                else if(shape==4)
                {
                    // linear-gradient(0deg,#b91300,#ff540c 48%,#ffd47a 60%,#e32604 80%) w poszarpanym owalu
                    float edge=.65+.25*sin(p.x*9.0)+.15*sin(p.x*23.0);if(abs(p.y)>edge*(1-abs(p.x)*.6)||abs(p.x)>1)discard;
                    float v=i.uv.y*.5+.5;c=v<.48?lerp(float3(.725,.075,0),float3(1,.33,.05),v/.48):v<.6?lerp(float3(1,.33,.05),float3(1,.83,.48),(v-.48)/.12):lerp(float3(1,.83,.48),float3(.89,.15,.016),saturate((v-.6)/.2));
                    #ifndef UNITY_COLORSPACE_GAMMA
                    c=GammaToLinearSpace(c);
                    #endif
                    a=1;
                }
                else if(shape==5){if(r>1)discard;a=1;}
                else if(shape==6){if(r>1)discard;a=Grad(r,.73,.33,.40,.72);}
                else {if(r>1)discard;a=Grad(r,.4,.2,.35,.70);}
                return fixed4(c,saturate(a*_Alpha));
            }
            ENDCG
        }
    }
}
