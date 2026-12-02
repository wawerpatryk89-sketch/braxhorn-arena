Shader "Braxhorn/Source PBR"
{
    Properties
    {
        _Color ("Source diffuse", Color) = (1,1,1,1)
        _MainTex ("Base color", 2D) = "white" {}
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _MetallicGlossMap ("Metallic R / Smoothness A", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Culling", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        Cull [_Cull]
        CGPROGRAM
        // Jedno przejscie: swiatlo glowne na piksel, dopelniajace i kontra jako SH (noforwardadd),
        // zeby mapowanie tonow oryginalu (three.js NeutralToneMapping) dzialalo na sume swiatla.
        #pragma surface surf Standard fullforwardshadows addshadow noforwardadd finalcolor:tone
        #pragma target 3.0
        sampler2D _MainTex, _BumpMap, _MetallicGlossMap;
        fixed4 _Color;
        float _BraxNeutralTone, _BraxExposure;
        struct Input { float2 uv_MainTex; float facing : VFACE; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 color = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            fixed4 packed = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            o.Albedo = color.rgb;
            o.Alpha = 1;
            o.Metallic = packed.r;
            o.Smoothness = packed.a;
            o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex)) * (IN.facing >= 0 ? 1 : -1);
        }
        // Khronos PBR Neutral, jak THREE.NeutralToneMapping (oryginal v271, fighter-source.js).
        void tone(Input IN, SurfaceOutputStandard o, inout fixed4 color)
        {
            if (_BraxNeutralTone < 0.5) return;
            float3 c = max(color.rgb, 0) * _BraxExposure;
            float x = min(c.r, min(c.g, c.b));
            float offset = x < 0.08 ? x - 6.25 * x * x : 0.04;
            c -= offset;
            float peak = max(c.r, max(c.g, c.b));
            if (peak >= 0.76)
            {
                float d = 0.24;
                float newPeak = 1.0 - d * d / (peak + d - 0.76);
                c *= newPeak / peak;
                float g = 1.0 - 1.0 / (0.15 * (peak - newPeak) + 1.0);
                c = lerp(c, float3(newPeak, newPeak, newPeak), g);
            }
            color.rgb = c;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
