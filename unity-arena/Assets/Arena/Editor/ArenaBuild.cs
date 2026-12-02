using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Braxhorn.Arena.Editor
{
    public static class ArenaBuild
    {
        public const string ReviewScene = "Assets/Arena/Scenes/FighterReview.unity";
        public const string CombatScene = "Assets/Arena/Scenes/NativeCombat.unity";

        public static void AndroidReview()
        { BuildAndroid(false); }

        public static void AndroidCombat()
        { BuildAndroid(true); }

        static void BuildAndroid(bool combat)
        {
            NativeFighterImporter.ImportAll();
            CreateReviewScene();
            if(combat) CreateCombatScene();
            PlayerSettings.companyName = "Braxhorn";
            PlayerSettings.productName = combat ? "Braxhorn Arena Unity Combat" : "Braxhorn Arena Unity Review";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,"com.braxhorn.arena.unityreview");
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.forceInternetPermission = true;
            PlayerSettings.Android.optimizedFramePacing = false;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android,ManagedStrippingLevel.Low);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[] {GraphicsDeviceType.OpenGLES3});
            EditorUserBuildSettings.buildAppBundle = false;
            Directory.CreateDirectory("../build/Android");
            var output = "../build/Android/"+(combat ? "BraxhornArena-UnityCombat.apk" : "BraxhornArena-UnityReview.apk");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = combat ? new[] {CombatScene,ReviewScene} : new[] {ReviewScene}, locationPathName = output,
                target = BuildTarget.Android, options = BuildOptions.Development
            });
            File.WriteAllText("../build/Android/build-result.json",JsonUtility.ToJson(new BuildEvidence
            {
                result = report.summary.result.ToString(), errors = report.summary.totalErrors,
                warnings = report.summary.totalWarnings, unityVersion = Application.unityVersion,
                sourceVersion = 271, scope = combat ? "Native gameplay, menus and account/shop integration; networking, audiovisual and device validation incomplete" : "Native model/animation review scene; full game migration and device validation incomplete"
            },true));
            if (report.summary.result != BuildResult.Succeeded || !File.Exists(output))
                throw new BuildFailedException("Native Android review build failed: " + report.summary.result);
        }

        // Podgląd interfejsu w CI: szybki gracz Linux (Mono), bez postaci i bez APK.
        // Uruchamiany z "-arena-ui-preview <katalog>" zapisuje zrzuty ekranów (NativeMatchPlayer.Preview).
        public static void LinuxUiPreview(){LinuxPreview(false);}
        // Podgląd WALKI w CI: ten sam gracz Linux, ale z zaimportowanymi zawodnikami ("-arena-fight-preview <katalog>").
        public static void LinuxFightPreview(){LinuxPreview(true);}
        static void LinuxPreview(bool fighters)
        {
            if(fighters)
            {
                // "-arenaPreviewOnly BRAX,NYXA": szybki podgląd z wybranymi zawodnikami (resztę źródeł usuwa workflow)
                var args=Environment.GetCommandLineArgs();
                for(var i=0;i<args.Length-1;i++)if(args[i]=="-arenaPreviewOnly"&&args[i+1]!="all")NativeFighterImporter.Only=new System.Collections.Generic.HashSet<string>(args[i+1].Split(','));
                NativeFighterImporter.ImportAll();
            }
            CreateCombatScene();
            PlayerSettings.companyName = "Braxhorn";
            PlayerSettings.productName = "Braxhorn Arena UI Preview";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = false;
            PlayerSettings.runInBackground = true; // serwer X w CI nie daje oknu fokusu
            PlayerSettings.SetStackTraceLogType(LogType.Log,StackTraceLogType.None);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64,new[] {GraphicsDeviceType.OpenGLCore});
            Directory.CreateDirectory("../build/LinuxPreview");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] {CombatScene}, locationPathName = "../build/LinuxPreview/arena-ui-preview.x86_64",
                target = BuildTarget.StandaloneLinux64, options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Linux UI preview build failed: " + report.summary.result);
        }

        [MenuItem("Braxhorn/Migration/Create native combat scene")]
        public static void CreateCombatScene()
        {
            Directory.CreateDirectory("Assets/Arena/Scenes");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var camera=new GameObject("Native arena camera").AddComponent<Camera>();
            camera.orthographic=true;camera.orthographicSize=2;camera.transform.position=new Vector3(0,1,-8);
            camera.nearClipPlane=.1f;camera.farClipPlane=30;camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.04f,.05f,.07f);camera.tag="MainCamera";camera.gameObject.AddComponent<AudioListener>();
            var studio=CreateFighterLighting();
            var player=new GameObject("Native match").AddComponent<NativeMatchPlayer>();player.matchCamera=camera;player.studioReflection=studio;
            player.arenaMediaShader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Arena/Shaders/OriginalArenaMedia.shader");
            player.bloodShader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Arena/Shaders/OriginalBlood.shader");
            if(!player.arenaMediaShader||!player.bloodShader||!AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Arena/Resources/ArenaMediaCatalog.json"))throw new BuildFailedException("Native media export or shader is missing.");
            if(!EditorSceneManager.SaveScene(scene,CombatScene))throw new BuildFailedException("Cannot save native combat scene.");
            EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(CombatScene,true),new EditorBuildSettingsScene(ReviewScene,true)};
            AssetDatabase.SaveAssets();
        }

        // Światło, odbicia i mapowanie tonów zawodników jak w oryginale v271 - wartości w FighterLook.
        static Cubemap CreateFighterLighting()
        {
            GraphicsSettings.lightsUseLinearIntensity=true;
            foreach(var name in new[]{FighterLook.Key,FighterLook.Fill,FighterLook.Rim})
            {var light=new GameObject(name).AddComponent<Light>();light.type=LightType.Directional;}
            QualitySettings.pixelLightCount=Mathf.Max(3,QualitySettings.pixelLightCount);
            var studio=StudioReflection();
            FighterLook.Apply(true,studio);
            return studio;
        }

        // Studio odbić z oryginału (fighter-source.js): tło 0,18 i trzy jasne panele zwrócone do punktu (0,1,0).
        // Współrzędne three.js; oś Z odwracamy przy zapisie kierunku (Unity patrzy w +Z).
        static Cubemap StudioReflection()
        {
            const string path="Assets/Arena/Generated/StudioReflection.cubemap";
            Directory.CreateDirectory("Assets/Arena/Generated");
            const int size=64;
            var cube=new Cubemap(size,TextureFormat.RGBAHalf,true){name="Studio reflection (v271)",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp};
            var panels=new[]{new[]{-3f,3,4,3,4,3},new[]{4f,2,1,2,3,1.5f},new[]{0f,4,-3,3,2,2}};
            var faces=new[]{CubemapFace.PositiveX,CubemapFace.NegativeX,CubemapFace.PositiveY,CubemapFace.NegativeY,CubemapFace.PositiveZ,CubemapFace.NegativeZ};
            foreach(var face in faces)
            {
                var pixels=new Color[size*size];
                for(var y=0;y<size;y++)for(var x=0;x<size;x++)
                {
                    float u=2*(x+.5f)/size-1,v=2*(y+.5f)/size-1;Vector3 d;
                    switch(face)
                    {
                        case CubemapFace.PositiveX:d=new Vector3(1,-v,-u);break;
                        case CubemapFace.NegativeX:d=new Vector3(-1,-v,u);break;
                        case CubemapFace.PositiveY:d=new Vector3(u,1,v);break;
                        case CubemapFace.NegativeY:d=new Vector3(u,-1,-v);break;
                        case CubemapFace.PositiveZ:d=new Vector3(u,-v,1);break;
                        default:d=new Vector3(-u,-v,-1);break;
                    }
                    d.Normalize();var ray=new Vector3(d.x,d.y,-d.z);var value=.18f;var nearest=float.PositiveInfinity;
                    foreach(var p in panels)
                    {
                        var c=new Vector3(p[0],p[1],p[2]);var n=(new Vector3(0,1,0)-c).normalized;
                        var denominator=Vector3.Dot(ray,n);if(Mathf.Abs(denominator)<1e-5f)continue;
                        var t=Vector3.Dot(c,n)/denominator;if(t<=0||t>=nearest)continue;
                        var ax=Vector3.Cross(Vector3.up,n).normalized;var ay=Vector3.Cross(n,ax);var q=ray*t-c;
                        if(Mathf.Abs(Vector3.Dot(q,ax))<=p[3]/2&&Mathf.Abs(Vector3.Dot(q,ay))<=p[4]/2){nearest=t;value=p[5];}
                    }
                    pixels[y*size+x]=new Color(value,value,value,1);
                }
                cube.SetPixels(pixels,face);
            }
            cube.Apply(true,false);
            AssetDatabase.DeleteAsset(path);AssetDatabase.CreateAsset(cube,path);AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        }

        public static void CreateReviewScene()
        {
            Directory.CreateDirectory("Assets/Arena/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var camera = new GameObject("Review camera").AddComponent<Camera>();
            camera.orthographic = true; camera.orthographicSize = 1.625f;
            camera.transform.position = new Vector3(0,(550f/640-.5f)*3.25f,-8);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.04f,.05f,.07f);
            camera.nearClipPlane = .1f;camera.farClipPlane = 30;camera.tag = "MainCamera";
            camera.gameObject.AddComponent<AudioListener>();
            CreateFighterLighting();
            new GameObject("Native fighter review").AddComponent<FighterReviewPlayer>().reviewCamera = camera;
            if (!EditorSceneManager.SaveScene(scene,ReviewScene)) throw new BuildFailedException("Cannot save native review scene.");
            EditorBuildSettings.scenes = new[] {new EditorBuildSettingsScene(ReviewScene,true)};
            AssetDatabase.SaveAssets();
            if (scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<Transform>(true)).Any(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0))
                throw new BuildFailedException("Review scene has missing scripts.");
        }
        [Serializable] sealed class BuildEvidence
        {
            public string result,unityVersion,scope;
            public int sourceVersion;
            public int errors,warnings;
        }
    }
}
