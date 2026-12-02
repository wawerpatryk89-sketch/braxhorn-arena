Shader "Hidden/Braxhorn/Kit Recolor"
{
    // Próba strojów (właściciel 2.12 19:38): ten sam model i animacje, nowe kolory na teksturze.
    // Zielone akcenty -> inny odcień; ciemny materiał stroju (czarny, mało nasycony) -> inny kolor. Skóra zostaje.
    Properties { _MainTex("Source",2D)="white"{} _AccentHue("Accent hue",Float)=0 _AccentSat("Accent saturation",Float)=1 _AccentVal("Accent value",Float)=1 _Base("Base colour",Color)=(0,0,0,0) _BaseLift("Base lift",Float)=0 _ColorTex("Colour",2D)="white"{} _Mask("Kit mask",2D)="black"{} _AccentMetal("Accent metal",Float)=0 _AccentGloss("Accent gloss",Float)=.5 }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex,_Mask;float _AccentHue,_AccentSat,_AccentVal,_BaseLift;fixed4 _Base;
            float3 Hsv(float3 c){float4 K=float4(0,-1./3,2./3,-1);float4 p=lerp(float4(c.bg,K.wz),float4(c.gb,K.xy),step(c.b,c.g));float4 q=lerp(float4(p.xyw,c.r),float4(c.r,p.yzx),step(p.x,c.r));float d=q.x-min(q.w,q.y);float e=1e-10;return float3(abs(q.z+(q.w-q.y)/(6*d+e)),d/(q.x+e),q.x);}
            float3 Rgb(float3 c){float4 K=float4(1,2./3,1./3,3);float3 p=abs(frac(c.xxx+K.xyz)*6-K.www);return c.z*lerp(K.xxx,saturate(p-K.xxx),c.y);}
            fixed4 frag(v2f_img i):SV_Target
            {
                float4 src=tex2D(_MainTex,i.uv);float3 c=src.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                c=LinearToGammaSpace(c);
                #endif
                float3 h=Hsv(c);
                // zielone akcenty stroju
                // maska (KitMask): R = materiał stroju, G = obszar stroju; głowa, szyja i ogon poza maską
                float2 mask=tex2D(_Mask,i.uv).rg;
                float accent=smoothstep(.17,.22,h.x)*(1-smoothstep(.45,.5,h.x))*smoothstep(.3,.45,h.y)*smoothstep(.15,.3,h.z)*mask.g;
                float3 recol=Rgb(float3(_AccentHue,saturate(h.y*_AccentSat),saturate(h.z*_AccentVal)));
                c=lerp(c,recol,accent);
                float base=mask.r*(1-accent)*_Base.a;
                // przebieg 14: (.35+1.6v) dawało ~0,4 koloru - przy ciemnym oświetleniu walki czerwień wyszła bura, biel szara.
                // Teraz prawie pełny kolor, fałdy materiału zostają (v czarnego materiału ok. 0,03-0,15).
                float3 tinted=_Base.rgb*(.7+2.5*h.z)+_BaseLift*h.z;
                c=lerp(c,saturate(tinted),base);
                #ifndef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(c);
                #endif
                return float4(c,src.a);
            }
            ENDCG
        }
        // przebieg 1: mapa metal/gładkość - złote akcenty jako prawdziwy metal (połysk), reszta bez zmian
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex,_ColorTex,_Mask;float _AccentMetal,_AccentGloss;
            float3 Hsv(float3 c){float4 K=float4(0,-1./3,2./3,-1);float4 p=lerp(float4(c.bg,K.wz),float4(c.gb,K.xy),step(c.b,c.g));float4 q=lerp(float4(p.xyw,c.r),float4(c.r,p.yzx),step(p.x,c.r));float d=q.x-min(q.w,q.y);float e=1e-10;return float3(abs(q.z+(q.w-q.y)/(6*d+e)),d/(q.x+e),q.x);}
            fixed4 frag(v2f_img i):SV_Target
            {
                float4 m=tex2D(_MainTex,i.uv);float3 c=tex2D(_ColorTex,i.uv).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                c=LinearToGammaSpace(c);
                #endif
                float3 h=Hsv(c);
                float accent=smoothstep(.17,.22,h.x)*(1-smoothstep(.45,.5,h.x))*smoothstep(.3,.45,h.y)*smoothstep(.15,.3,h.z)*tex2D(_Mask,i.uv).g;
                m.rgb=lerp(m.rgb,_AccentMetal.xxx,accent);m.a=lerp(m.a,_AccentGloss,accent);
                return m;
            }
            ENDCG
        }
    }
}
