Shader "Braxhorn/Combo Ground Dust"
{
    // Oryginał v271 packageGroundDust: radial-gradient(ellipse,#c7b39599,transparent 70%) w owalu (border-radius 50%).
    Properties { _Alpha("Opacity",Float)=0 _Ring("Ring",Float)=0 }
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
            float _Alpha,_Ring; // _Ring=1: fala kurzu po podłodze przy finisherze (dodatek na prośbę właściciela)
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
            v2f vert(appdata_base v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy*2-1;return o;}
            fixed4 frag(v2f i):SV_Target
            {
                float r=length(i.uv);if(r>1)discard;
                // promień gradientu "farthest-corner" = √2 × półoś; 70% tej długości ≈ krawędź owalu
                float a=_Ring>.5?exp(-pow((r-.78)/.14,2))*.9*_Alpha:saturate(.6*saturate(1-r/(1.41421356*.7))*_Alpha);
                float3 c=_Ring>.5?float3(236,226,206)/255:float3(199,179,149)/255;
                #ifndef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(c);
                #endif
                return fixed4(c,a);
            }
            ENDCG
        }
    }
}
