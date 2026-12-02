Shader "Braxhorn/Original Arena Media"
{
    Properties
    {
        _MainTex("Decoded frame",2D)="black"{}
        _LoopTex("First decoded frame",2D)="black"{}
        _LoopBlend("Loop blend",Range(0,1))=0
        _Brightness("Source brightness",Float)=1
        _Contrast("Source contrast",Float)=1
        _UvRect("Source crop",Vector)=(0,0,1,1)
        _DoorMask("Original doorway",Vector)=(0,0,0,0)
        _MaskEnabled("Foreground mask",Float)=0
    }
    SubShader
    {
        Tags {"Queue"="Background" "RenderType"="Opaque"}
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex,_LoopTex;
            float4 _UvRect;
            float4 _DoorMask;
            float _MaskEnabled;
            float _LoopBlend,_Brightness,_Contrast;
            // Oryginał v271: #game.combo-opening-impact #arena{filter:blur(12px*f) brightness(1-.68f) saturate(1-.55f)}
            // na czas wstrząsu otwarcia combo - ten filtr zastępuje jasność/kontrast areny.
            float _BraxOpening,_BraxFocus;
            float3 Gamma(float3 a,float3 b){
                #ifndef UNITY_COLORSPACE_GAMMA
                a=LinearToGammaSpace(a);b=LinearToGammaSpace(b);
                #endif
                return lerp(a,b,_LoopBlend);}
            float3 Source(float2 uv){return Gamma(tex2D(_MainTex,uv).rgb,tex2D(_LoopTex,uv).rgb);}
            // próbki rozmycia w pętli: bez pochodnych (tex2Dlod), poza krawędzią obrazu - piksel krawędzi
            float3 Tap(float2 uv){float4 q=float4(saturate(uv),0,0);return Gamma(tex2Dlod(_MainTex,q).rgb,tex2Dlod(_LoopTex,q).rgb);}
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float2 tile:TEXCOORD1;};
            v2f vert(appdata_base v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=_UvRect.xy+v.texcoord.xy*_UvRect.zw;o.tile=float2(v.texcoord.x,1-v.texcoord.y);return o;}
            fixed4 frag(v2f i):SV_Target
            {
                float2 dx=ddx(i.uv),dy=ddy(i.uv);
                if(any(i.uv<0)||any(i.uv>1))return fixed4(0,0,0,1);
                if(_MaskEnabled>.5){if(i.tile.y>_DoorMask.y+_DoorMask.w)discard;if(all(i.tile>=_DoorMask.xy)&&all(i.tile<=_DoorMask.xy+_DoorMask.zw))discard;}
                // CSS filters operate in sRGB. Unity is configured for linear
                // lighting, so apply the original filter in the original space.
                float3 c;
                if(_BraxOpening>.5)
                {
                    // blur(12px·f): Gauss o sigma 12 px CSS przy wysokości gry 412 px, 32 próbki po spirali
                    float sigma=12*_BraxFocus*_ScreenParams.y/412;float3 sum=0;float total=0;
                    if(sigma<.5){sum=Source(i.uv);total=1;}
                    else for(int k=0;k<32;k++)
                    {
                        float r=sqrt((k+.5)/32)*2.5*sigma;float angle=k*2.39996323;
                        float2 o=float2(cos(angle),sin(angle))*r;float w=exp(-r*r/(2*sigma*sigma));
                        sum+=Tap(i.uv+o.x*dx+o.y*dy)*w;total+=w;
                    }
                    c=sum/total*(1-.68*_BraxFocus);
                    float l=dot(c,float3(.2126,.7152,.0722));c=saturate(lerp(float3(l,l,l),c,1-.55*_BraxFocus));
                }
                else c=saturate((Source(i.uv)*_Brightness-.5)*_Contrast+.5);
                // Warstwa .shade oryginału (nad areną, pod zawodnikami). W walce:
                // radial-gradient(ellipse at center,transparent 45%,rgba(0,0,0,.14) 100%), linear-gradient(#0002,transparent 22%,transparent 88%,#0001);
                // przy otwarciu combo: radial-gradient(ellipse at 50% 48%,transparent 18%,rgba(0,0,0,.34) 100%).
                float2 t=i.tile;
                if(_BraxOpening>.5)
                {
                    float r=length(float2((t.x-.5)/.5,(t.y-.48)/.52))*.70710678;
                    c*=1-.34*saturate((r-.18)/.82);
                }
                else
                {
                    float r=length(float2((t.x-.5)/.5,(t.y-.5)/.5))*.70710678;
                    float top=lerp(34.0/255,0,saturate(t.y/.22)),bottom=lerp(0,17.0/255,saturate((t.y-.88)/.12));
                    c*=(1-.14*saturate((r-.45)/.55))*(1-top)*(1-bottom);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(c);
                #endif
                return fixed4(c,1);
            }
            ENDCG
        }
    }
}
