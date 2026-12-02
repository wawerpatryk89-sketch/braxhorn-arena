Shader "Braxhorn/Combo Ghost"
{
    Properties { _Color("Colour",Color)=(.35,1,.2,.5) }
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent"}
        Blend SrcAlpha One ZWrite Off Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct v2f {float4 pos:SV_POSITION;float3 normal:TEXCOORD0;};
            v2f vert(appdata_base v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.normal=UnityObjectToWorldNormal(v.normal);return o;}
            fixed4 frag(v2f i):SV_Target
            {
                // sylwetka: jasna krawędź, ciemniejszy środek (kamera ortograficzna - kierunek patrzenia z macierzy widoku)
                float3 view=normalize(UNITY_MATRIX_V[2].xyz);
                float rim=1-saturate(abs(dot(normalize(i.normal),view)));
                return fixed4(_Color.rgb*(.3+rim*1.5),_Color.a);
            }
            ENDCG
        }
    }
}
