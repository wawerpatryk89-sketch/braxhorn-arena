Shader "Braxhorn/Combo Limb Shadow"
{
    // Oryginał v271 combo-shadow.js: piksele postaci w zaokrąglonej masce wzdłuż kończyny (ramię→przedramię→dłoń
    // albo udo→łydka→stopa→palce), zabarwione rgba(66,79,91,.72) (source-atop), rysowane pod postacią z alfą .43·(1-wiek/170)^1.1.
    Properties
    {
        _MainTex("Base colour",2D)="white"{}
        _Color("Source diffuse",Color)=(1,1,1,1)
        _Alpha("Opacity",Float)=0
        _Radius("Mask radius",Float)=0
        _Edge("Mask edge",Float)=.01
        _Count("Points",Float)=4
        _ZPush("Depth push",Float)=.35
    }
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;float4 _MainTex_ST;fixed4 _Color;
        float _Alpha,_Radius,_Edge,_Count,_ZPush;float4 _P0,_P1,_P2,_P3;
        struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float2 world:TEXCOORD1;};
        v2f vert(appdata_base v)
        {
            v2f o;float4 w=mul(unity_ObjectToWorld,v.vertex);o.world=w.xy;w.z+=_ZPush;
            o.pos=mul(UNITY_MATRIX_VP,w);o.uv=TRANSFORM_TEX(v.texcoord,_MainTex);return o;
        }
        float Segment(float2 p,float2 a,float2 b){float2 ab=b-a;float t=saturate(dot(p-a,ab)/max(dot(ab,ab),1e-10));return length(p-a-ab*t);}
        float Distance(float2 p)
        {
            float d=Segment(p,_P0.xy,_P1.xy);
            if(_Count>2.5)d=min(d,Segment(p,_P1.xy,_P2.xy));
            if(_Count>3.5)d=min(d,Segment(p,_P2.xy,_P3.xy));
            return d;
        }
        ENDCG
        // najpierw głębia: z każdej klatki cienia widać tylko przednią powierzchnię (jak na obrazku postaci w oryginale)
        Pass
        {
            ZWrite On ColorMask 0 Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            fixed4 frag(v2f i):SV_Target{clip(_Radius-Distance(i.world));return 0;}
            ENDCG
        }
        Pass
        {
            ZWrite Off ZTest LEqual Cull Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            fixed4 frag(v2f i):SV_Target
            {
                float d=Distance(i.world);clip(_Radius-d);
                float3 base=tex2D(_MainTex,i.uv).rgb*_Color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                base=LinearToGammaSpace(base);
                #endif
                // kolor oświetlonej postaci przybliżony (×.8), w 28% pod barwą cienia
                float3 c=lerp(base*.8,float3(66,79,91)/255,.72);
                #ifndef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(c);
                #endif
                return fixed4(c,_Alpha*saturate((_Radius-d)/_Edge));
            }
            ENDCG
        }
    }
}
