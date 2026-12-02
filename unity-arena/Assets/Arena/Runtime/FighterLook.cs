using UnityEngine;
using UnityEngine.Rendering;

namespace Braxhorn.Arena
{
    // Wygląd zawodników jak w oryginale v271 (assets/fighter-source.js):
    // three.js NeutralToneMapping z ekspozycją 1,05; półkula 0,85 (biel / 0x555555); światła kierunkowe
    // 2,6 z (-2,4,5), 1,1 z (3,2,4), 1,5 z (0,3,-4); studio odbić (tło 0,18 + trzy panele) z siłą 0,35.
    // three.js dzieli rozproszenie Lamberta przez π, Unity nie - stąd natężenia / π. Oś Z jest odwrócona.
    // calibrated=false przywraca wartości z pierwszych buildów (podgląd „przed” w CI).
    public static class FighterLook
    {
        public const string Key="Fighter studio key",Fill="Fighter studio fill",Rim="Fighter studio rim";
        static readonly int Tone=Shader.PropertyToID("_BraxNeutralTone"),Exposure=Shader.PropertyToID("_BraxExposure");
        public static bool Calibrated {get;private set;}

        public static void Apply(bool calibrated,Texture studio)
        {
            Calibrated=calibrated;
            Shader.SetGlobalFloat(Tone,calibrated?1:0);Shader.SetGlobalFloat(Exposure,calibrated?1.05f:1);
            RenderSettings.ambientMode=AmbientMode.Trilight;
            if(calibrated)
            {
                // Półkula: niebo 0,85/π, ziemia ×0,0908 (0x55 liniowo); do tego rozproszone światło studia ×0,35.
                RenderSettings.ambientSkyColor=Linear(.2706f+.12f);RenderSettings.ambientEquatorColor=Linear(.1476f+.10f);RenderSettings.ambientGroundColor=Linear(.0246f+.063f);
                if(studio){RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;RenderSettings.customReflectionTexture=studio;}
                RenderSettings.reflectionIntensity=.35f;
                Set(Key,new Vector3(-2,4,-5),Color.white,2.6f/Mathf.PI,false,false);
                Set(Fill,new Vector3(3,2,-4),Color.white,1.1f/Mathf.PI,true,false);
                Set(Rim,new Vector3(0,3,4),Color.white,1.5f/Mathf.PI,true,false);
            }
            else
            {
                RenderSettings.ambientSkyColor=new Color(.30f,.32f,.36f);RenderSettings.ambientEquatorColor=new Color(.18f,.19f,.20f);RenderSettings.ambientGroundColor=new Color(.10f,.09f,.08f);
                RenderSettings.defaultReflectionMode=DefaultReflectionMode.Skybox;RenderSettings.reflectionIntensity=1;
                // Dawne natężenia były liczone w przestrzeni gamma (x^2,2).
                Set(Key,-(Quaternion.Euler(30,-25,0)*Vector3.forward),new Color(1,.97f,.94f),Mathf.Pow(1.1f,2.2f),false,true);
                Set(Fill,-(Quaternion.Euler(15,35,0)*Vector3.forward),new Color(.88f,.94f,1),Mathf.Pow(.45f,2.2f),true,false);
                Set(Rim,-(Quaternion.Euler(25,160,0)*Vector3.forward),new Color(1,.98f,.95f),Mathf.Pow(.55f,2.2f),true,false);
            }
        }
        static Color Linear(float value){var c=new Color(value,value,value,1);return QualitySettings.activeColorSpace==ColorSpace.Linear?c.gamma:c;}
        // from = położenie światła względem zawodnika; światło świeci w stronę środka sceny.
        static void Set(string name,Vector3 from,Color colour,float intensity,bool vertex,bool shadows)
        {
            var o=GameObject.Find(name);var light=o?o.GetComponent<Light>():null;
            if(!light){light=new GameObject(name).AddComponent<Light>();light.type=LightType.Directional;}
            light.enabled=true;light.type=LightType.Directional;light.color=colour;light.intensity=intensity;
            light.transform.rotation=Quaternion.LookRotation(-from.normalized);
            light.renderMode=vertex?LightRenderMode.ForceVertex:LightRenderMode.ForcePixel;
            light.shadows=shadows?LightShadows.Soft:LightShadows.None;
            light.shadowStrength=.65f;light.shadowBias=.03f;light.shadowNormalBias=.2f;
        }
    }
}
