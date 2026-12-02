Shader "Braxhorn/Combo Finisher Flash"
{
    // Biały błysk na cały ekran w chwili uderzenia finishera o ziemię (prośba właściciela 2.12 18:58).
    Properties { _Alpha("Opacity",Float)=0 }
    SubShader
    {
        Tags {"Queue"="Overlay" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Blend SrcAlpha OneMinusSrcAlpha ZWrite Off ZTest Always Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Alpha;
            float4 vert(float4 v:POSITION):SV_POSITION{return UnityObjectToClipPos(v);}
            fixed4 frag():SV_Target{return fixed4(1,.98,.94,saturate(_Alpha));}
            ENDCG
        }
    }
}
