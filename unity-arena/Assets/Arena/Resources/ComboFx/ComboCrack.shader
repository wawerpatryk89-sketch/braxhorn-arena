Shader "Braxhorn/Combo Ground Crack"
{
    // Ślad uderzenia finishera na podłodze (prośba właściciela 2.12 19:23): ciemny krater i nierówne pęknięcia
    // rozchodzące się od środka; płaski owal (perspektywa podłogi), za zawodnikami.
    Properties { _Alpha("Opacity",Float)=0 _Seed("Seed",Float)=0 _Radius("Growth",Float)=1 }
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
            float _Alpha,_Seed,_Radius;
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
            v2f vert(appdata_base v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy*2-1;return o;}
            float H(float n){return frac(sin(n*12.9898+_Seed*78.233)*43758.5453);}
            fixed4 frag(v2f i):SV_Target
            {
                float r=length(i.uv);if(r>1)discard;
                float a=atan2(i.uv.y,i.uv.x),crack=0;
                for(int k=0;k<9;k++)
                {
                    float ang=k*.6981+H(k)*.5;
                    float wob=.16*sin(r*13+k*3.1+_Seed*6)+.07*sin(r*29+k*1.7);
                    float d=abs(sin((a-ang-wob)*.5))*r*2;
                    float len=(.45+.5*H(k+7))*_Radius;
                    float w=.045*saturate(1-r/max(len,.001));
                    crack=max(crack,smoothstep(w,w*.3,d)*step(r,len));
                }
                float crater=smoothstep(.3*_Radius,0,r)*.6;
                float al=max(crack*.85,crater)*_Alpha;
                float3 c=float3(.05,.045,.04);
                #ifndef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(c);
                #endif
                return fixed4(c,al);
            }
            ENDCG
        }
    }
}
