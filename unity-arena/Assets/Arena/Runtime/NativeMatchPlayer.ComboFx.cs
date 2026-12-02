using System;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json.Linq;
using Braxhorn.Arena.Domain;

namespace Braxhorn.Arena
{
    // Prezentacja combo przeniesiona 1:1 z oryginału v271 (właściciel 2.12.2026: „gpt lepsze robił” - ma być jak w jego grze):
    //  - combat.js comboImpactShake / screenShakeStep / presentScreenShake: wstrząs całej sceny walki (arena, zawodnicy, krew),
    //    interfejs stoi; pierwszy cios serii: wstrząs otwarcia 800 ms + arena rozmyta, przyciemniona i odbarwiona,
    //  - packageImpact / comboLandingImpact / packageGroundDust: wstrząs finishera i 8 kłębów kurzu przy uderzeniu o ziemię,
    //  - combo-shadow.js: trzy krótkie cienie prawdziwej kończyny za ciosem (bez cząsteczek, pierścieni i poświaty - tak jak w oryginale),
    //  - odpychanie i podrzut trafionego po każdym ciosie są w ArenaMatch (scheduleComboRecoil).
    // Wartości w px oryginału, których gra nie skaluje (kurz, rozmycie), liczone dla wysokości gry 412 px CSS (telefon 915×412).
    public sealed partial class NativeMatchPlayer
    {
        const float CssHeight=412;
        sealed class StageShake {public float strength,duration,elapsed,cover,flash,freq=1;public int direction;public bool ground,opening,finisher;}
        StageShake stageShake;
        // Finisher (właściciel 2.12 18:31): najazd kamery na leżącego rywala; dotyczy wszystkich zawodników.
        // opening: najazd przy pierwszym ciosie combo (właściciel 19:24 „jak combo wchodzi… najazd kamery”), na punkt kontaktu
        sealed class FinisherCam {public float elapsed;public int target;public bool opening;public Vector3 point;}
        FinisherCam finisherCam;
        bool finisherShown;
        double finisherHoldMs;
        float comboFrameMs=16,comboFxClock;
        static readonly int FocusId=Shader.PropertyToID("_BraxFocus"),OpeningId=Shader.PropertyToID("_BraxOpening");

        void ComboFxReset()
        {
            stageShake=null;finisherCam=null;finisherHoldMs=0;finisherShown=false;flashLeft=0;camFocus=0;PresentStage(0,0,1,false,0);comboDust.Clear();crackList.Clear();surfaceParticles.Clear();scrapeLastX[0]=scrapeLastX[1]=double.NaN;
            for(var i=0;i<2;i++)LimbShadowClear(limbShadows[i]);
        }

        // ---- wstrząs sceny (combat.js) ----
        float ArenaPxHeight=>match!=null?(float)match.Height:576;
        float ArenaPxWidth=>ArenaPxHeight*(matchCamera?matchCamera.aspect:16f/9);
        bool ComboRunning=>match!=null&&(match.Player.ActionId=="COMBO"||match.Opponent.ActionId=="COMBO"||match.ComboFinishing||match.ComboAftermath||match.HoldingContact);
        void ComboImpactShake(float strength=3,float duration=150,bool force=false,int direction=1,bool ground=false,bool opening=false,bool finisher=false)
        {
            if(!opening&&!finisher&&ComboRunning)return;
            var h=ArenaPxHeight;var w=ArenaPxWidth;var scale=Mathf.Clamp(h/500,.65f,1.5f);
            if(!opening&&stageShake!=null&&stageShake.strength>Mathf.Min(force?18:8,strength*(force?.72f:.42f))*scale&&stageShake.elapsed<stageShake.duration*.6f)return;
            var e=new StageShake{strength=Mathf.Min(opening?32:finisher?23:force?18:8,strength*(opening||finisher?1:force?.72f:.42f))*scale,
                duration=Mathf.Min(opening?800:force?350:135,duration),ground=ground,opening=opening,direction=direction,finisher=finisher};
            e.cover=1+2*Mathf.Max((e.strength+1)/w,(e.strength*(ground?.85f:opening?.48f:.55f)+1)/h);
            stageShake=e;
        }
        void ShakeStep(float dt,out float x,out float y,out float cover,out bool opening,out float focus)
        {
            x=y=focus=0;cover=1;opening=false;
            var e=stageShake;if(e==null)return;
            e.elapsed=Mathf.Min(e.duration,e.elapsed+dt);var u=e.elapsed/e.duration;
            var decay=e.opening?(u<.18f?1-.2f*u/.18f:u<.7f?.8f-.25f*(u-.18f)/.52f:.55f*Mathf.Pow((1-u)/.3f,2)):Mathf.Pow(1-u,1.5f);
            x=(e.opening?e.direction*Mathf.Cos(e.elapsed*Mathf.PI*.022f):Mathf.Sin(u*Mathf.PI*4*e.freq))*e.strength*decay*(e.ground?.55f:1);
            y=Mathf.Sin(e.opening?e.elapsed*Mathf.PI*.016f:u*Mathf.PI*6*e.freq)*e.strength*(e.ground?.85f:e.opening?.48f:.55f)*decay;
            // flash: finisher (prośba właściciela 2.12 17:10) - przy uderzeniu o ziemię arena na chwilę ciemnieje i rozmywa się jak przy otwarciu
            var flash=e.flash>0?Mathf.Pow(Mathf.Max(0,1-e.elapsed/e.flash),2):0;
            cover=e.cover;opening=e.opening||flash>0;focus=e.opening?(u<.7f?1:Mathf.Max(0,(1-u)/.3f)):flash;
            if(e.elapsed>=e.duration)stageShake=null;
        }
        // Najazd kamery po finisherze: szybkie przybliżenie przy uderzeniu, dalej powoli na leżącego rywala,
        // chwila na ziemi, powrót. Ostatnie 2,3 s - w tym czasie gracze i tak nie sterują (odejście po rzucie).
        float camFocus,flashLeft;
        float FinisherZoom(float dt,out Vector3 focusWorld)
        {
            focusWorld=Vector3.zero;camFocus=0;var e=finisherCam;if(e==null)return 1;
            e.elapsed+=dt;var t=e.elapsed;
            float S(float v){v=Mathf.Clamp01(v);return v*v*(3-2*v);}
            if(e.opening)
            {
                // pierwszy cios: w 80 ms ×1,38 na zwarcie, przez pauzę kontaktu (0,8 s) powoli ×1,3, potem w 0,45 s z powrotem
                focusWorld=e.point;
                var zo=t<80?1+.38f*S(t/80):t<800?1.38f-.08f*S((t-80)/720):1.3f-.3f*S((t-800)/450);
                if(t>=1250){finisherCam=null;return 1;}
                return zo;
            }
            // uderzenie: kamera w 70 ms skacze ×1,55, potem powoli ×1,42 i trzyma, od 1,7 s wraca; arena zgaszona przez całe zbliżenie
            var z=t<70?1+.55f*S(t/70):t<1700?1.55f-.13f*S((t-70)/1630):1.42f-.42f*S((t-1700)/600);
            camFocus=t<1700?1:1-S((t-1700)/600);
            var actor=actors[e.target];
            if(actor){var r=actor.GetComponentInChildren<SkinnedMeshRenderer>();focusWorld=r?r.bounds.center:actor.transform.position;}
            if(t>=2300){finisherCam=null;camFocus=0;return 1;}
            return z;
        }
        // presentScreenShake: translate3d(x,y) scale(cover) całej sceny walki wokół środka; interfejs (osobne płótna) stoi.
        void PresentStage(float x,float y,float cover,bool opening,float focus,float zoom=1,Vector3 zoomWorld=default)
        {
            Shader.SetGlobalFloat(OpeningId,opening?1:0);Shader.SetGlobalFloat(FocusId,opening?Mathf.Clamp01(focus):0);
            if(!matchCamera)return;
            matchCamera.ResetProjectionMatrix();
            if(x==0&&y==0&&zoom<=1.0001f)return;
            var m=matchCamera.projectionMatrix;
            if(zoom>1.0001f)
            {
                // przybliżenie wokół leżącego, przesunięte ku środkowi kadru; nigdy nie odsłania krawędzi sceny
                var v=matchCamera.WorldToViewportPoint(zoomWorld);var c=new Vector2(Mathf.Clamp(v.x*2-1,-1,1),Mathf.Clamp(v.y*2-1,-1,1));
                var t=new Vector2(Mathf.Clamp(c.x*.45f,1-(1-c.x)*zoom,-1+(1+c.x)*zoom),Mathf.Clamp(c.y*.45f,1-(1-c.y)*zoom,-1+(1+c.y)*zoom));
                m=Matrix4x4.Translate(new Vector3(t.x,t.y,0))*Matrix4x4.Scale(new Vector3(zoom,zoom,1))*Matrix4x4.Translate(new Vector3(-c.x,-c.y,0))*m;
            }
            matchCamera.projectionMatrix=Matrix4x4.Translate(new Vector3(2*x/ArenaPxWidth,-2*y/ArenaPxHeight,0))*Matrix4x4.Scale(new Vector3(cover,cover,1))*m;
        }

        // ---- zdarzenia walki -> funkcje oryginału ----
        void ComboFxEvent(MatchEvent e)
        {
            if(match==null||e.Actor<0||e.Actor>1)return;
            var a=match.Fighter(e.Actor);
            switch(e.Kind)
            {
                case "fx:comboContact": // comboContactAccent (seria z rzutem: finisher jest w rzucie, nie w ciosie)
                    if(e.Group==0)
                    {
                        ComboImpactShake(40,800,true,a.Face,false,true);finisherShown=false;
                        if(OpeningZoomEnabled)finisherCam=new FinisherCam{opening=true,point=ComboPoint(e.Point)};
                        crackList.Clear();
                        #if UNITY_ANDROID || UNITY_IOS
                        if(!fightAudio||!fightAudio.Muted)Handheld.Vibrate(); // oryginał: navigator.vibrate([35,20,65]) przy pierwszym ciosie
                        #endif
                    }
                    break;
                case "fx:package": // packageImpact
                {
                    var ground=(e.Group&1)!=0;var comboFinish=(e.Group&2)!=0;
                    if(comboFinish&&!ComboImpactEnabled(a))break;
                    // finisher przy uderzeniu o ziemię; rzut bez kontaktu z ziemią - przy ostatnim kontakcie (wszyscy zawodnicy)
                    if(comboFinish&&!finisherShown&&(ground||(e.Group&4)!=0)){FinisherAccent(e.Point,a.Face,e.Target);break;}
                    ComboImpactShake(ground?(comboFinish?22:9):5,ground?220:150,comboFinish,a.Face,ground,false,comboFinish);
                    break;
                }
                case "fx:comboLanding": // comboLandingImpact
                    FinisherAccent(e.Point,a.Face,e.Target);
                    break;
                case "fx:hit": // contactFeedback + damage() dla zwykłych ciosów
                    ComboImpactShake(5,140);
                    ComboImpactShake(e.Group==2?12:e.Group==1?8:5,e.Group==2?240:150);
                    break;
            }
        }
        Vector3 ComboPoint(Point2 p){var w=WorldPerLogical;return new Vector3((float)((p.X-match.Width/2)*w),(float)((match.Floor-p.Y)*w),0);}
        static bool ComboImpactEnabled(MatchFighter f)=>f.Configuration.Has("COMBO")&&f.Configuration["COMBO"].Attack;

        // ---- packageGroundDust: 8 owalnych kłębów #c7b395 rozjeżdżających się na boki, za zawodnikami ----
        struct DustPuff {public Vector3 at;public float born,duration,width,dx,dy,strength;public bool ring;}
        readonly List<DustPuff> comboDust=new List<DustPuff>();
        Material dustMaterial,limbShadowMaterial,flashMaterial;MaterialPropertyBlock comboBlock;Mesh comboQuad;
        static readonly int AlphaId=Shader.PropertyToID("_Alpha"),RadiusId=Shader.PropertyToID("_Radius"),CountId=Shader.PropertyToID("_Count"),EdgeId=Shader.PropertyToID("_Edge"),
            PushId=Shader.PropertyToID("_ZPush"),RingId=Shader.PropertyToID("_Ring"),MainTexId=Shader.PropertyToID("_MainTex"),ColorId=Shader.PropertyToID("_Color");
        static readonly int[] PointIds={Shader.PropertyToID("_P0"),Shader.PropertyToID("_P1"),Shader.PropertyToID("_P2"),Shader.PropertyToID("_P3")};
        bool ComboFxReady()
        {
            if(dustMaterial&&limbShadowMaterial)return true;
            var dust=Resources.Load<Shader>("ComboFx/ComboDust");var shadow=Resources.Load<Shader>("ComboFx/ComboLimbShadow");
            if(!dust||!dust.isSupported||!shadow||!shadow.isSupported)return false;
            dustMaterial=new Material(dust);limbShadowMaterial=new Material(shadow);comboBlock=new MaterialPropertyBlock();
            var flash=Resources.Load<Shader>("ComboFx/ComboFlash");if(flash&&flash.isSupported)flashMaterial=new Material(flash);
            comboQuad=new Mesh{name="Combo dust quad",vertices=new[]{new Vector3(-.5f,-.5f),new Vector3(.5f,-.5f),new Vector3(.5f,.5f),new Vector3(-.5f,.5f)},
                uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)},triangles=new[]{0,2,1,0,3,2}};
            return true;
        }
        float WorldPerLogical=>3.25f/640/(float)match.Scale;
        float LogicalPerCss=>ArenaPxHeight/CssHeight;
        // Finisher (właściciel 2.12 17:10: „efekt przy finisherze”), dodatek do oryginału bez zmiany czasów:
        // wstrząs ziemi tak silny jak otwarcie, ale krótszy i bardziej w pionie; arena na 0,45 s ciemnieje i rozmywa się;
        // większy kurz; wibracja telefonu.
        // Właściciel 2.12 23:14: do APK „tylko i wyłącznie to, co ja zaakceptowałem”. Niezaakceptowane dodatki wyłączone
        // (kod zostaje, włączyć dopiero po jego akceptacji): najazd kamery przy 1. ciosie combo, ślad pęknięć pod leżącym.
        static readonly bool OpeningZoomEnabled=false,FinisherCrackEnabled=false;
        void FinisherAccent(Point2 point,int direction,int target)
        {
            var h=ArenaPxHeight;var w=ArenaPxWidth;var scale=Mathf.Clamp(h/500,.65f,1.5f);
            // właściciel 18:31 „mocniej”: zatrzymanie klatki 0,12 s, mocniejszy i dłuższy wstrząs, najazd kamery, większy wybuch kurzu
            var e=new StageShake{strength=60*scale,duration=1000,ground=true,finisher=true,direction=direction,freq=1.5f};
            e.cover=1+2*Mathf.Max((e.strength+1)/w,(e.strength*.85f+1)/h);
            stageShake=e;finisherShown=true;finisherHoldMs=250;flashLeft=200;
            if(target>=0&&target<2)finisherCam=new FinisherCam{target=target};
            GroundDust(point,3.2f,16,1.3f);
            // ślad uderzenia na podłodze (właściciel 19:23): pęknięcia pod leżącym, 3 s, potem znika
            if(FinisherCrackEnabled)crackList.Add(new Crack{at=new Vector3(ComboPoint(point).x,.01f,1.45f),born=comboFxClock,seed=(comboFxClock*.013f)%1});
            var wpl=WorldPerLogical;
            comboDust.Add(new DustPuff{at=new Vector3((float)((point.X-match.Width/2)*wpl),.02f,1.4f),born=comboFxClock,duration=450,width=.4f,ring=true,strength=1});
            #if UNITY_ANDROID || UNITY_IOS
            if(!fightAudio||!fightAudio.Muted)Handheld.Vibrate();
            #endif
        }
        void GroundDust(Point2 point,float size=1,int count=8,float strength=1)
        {
            var w=WorldPerLogical;var css=LogicalPerCss*w;
            var at=new Vector3((float)((point.X-match.Width/2)*w),(float)((match.Floor-point.Y)*w)+5*css,1.5f);
            for(var i=0;i<count;i++)
            {
                var side=i%2==1?1:-1;
                comboDust.Add(new DustPuff{at=at,born=comboFxClock,duration=550+i*25,width=(28+(i%3)*12)*css*size,dx=side*(60+i*13)*css*Mathf.Sqrt(size),dy=(15+(i%3)*10)*css*Mathf.Sqrt(size),strength=strength});
            }
        }
        // CSS ease-out = cubic-bezier(0,0,.58,1)
        static float EaseOut(float p)
        {
            if(p<=0)return 0;if(p>=1)return 1;
            float Bx(float t)=>3*(1-t)*t*t*.58f+t*t*t;float By(float t)=>3*(1-t)*(1-t)*t*0+3*(1-t)*t*t*1+t*t*t;
            float lo=0,hi=1,t=p;for(var k=0;k<24;k++){t=(lo+hi)/2;if(Bx(t)<p)lo=t;else hi=t;}
            return By(t);
        }
        struct Crack {public Vector3 at;public float born,seed;}
        readonly List<Crack> crackList=new List<Crack>();
        Material crackMaterial;
        static readonly int SeedId=Shader.PropertyToID("_Seed");
        void DrawCracks()
        {
            if(!crackMaterial){var sh=Resources.Load<Shader>("ComboFx/ComboCrack");if(!sh||!sh.isSupported)return;crackMaterial=new Material(sh);}
            for(var i=crackList.Count-1;i>=0;i--)
            {
                var c=crackList[i];var age=comboFxClock-c.born;
                if(age>3000){crackList.RemoveAt(i);continue;}
                var grow=Mathf.Clamp01(age/90);var fade=age<2300?1:1-(age-2300)/700;
                comboBlock.Clear();comboBlock.SetFloat(AlphaId,fade);comboBlock.SetFloat(SeedId,c.seed);comboBlock.SetFloat(RadiusId,grow);
                Graphics.DrawMesh(comboQuad,Matrix4x4.TRS(c.at,Quaternion.identity,new Vector3(2.8f,.6f,1)),crackMaterial,0,matchCamera,0,comboBlock,false,false);
            }
        }
        void DrawDust()
        {
            for(var i=comboDust.Count-1;i>=0;i--)
            {
                var d=comboDust[i];var p=(comboFxClock-d.born)/d.duration;
                if(p>=1){comboDust.RemoveAt(i);continue;}
                var e=EaseOut(Mathf.Max(0,p));
                if(d.ring)
                {
                    // fala kurzu po podłodze: płaski owal rośnie do ~5 jednostek i gaśnie
                    var w=Mathf.Lerp(d.width,5.2f,e);comboBlock.Clear();comboBlock.SetFloat(AlphaId,1-e);comboBlock.SetFloat(RingId,1);
                    Graphics.DrawMesh(comboQuad,Matrix4x4.TRS(d.at,Quaternion.identity,new Vector3(w,w*.2f,1)),dustMaterial,0,matchCamera,0,comboBlock,false,false);
                    continue;
                }
                var opacity=(e<.18f?.75f*e/.18f:.75f*(1-(e-.18f)/.82f))*(d.strength>0?d.strength:1);
                var scale=Mathf.Lerp(.5f,2.6f,e);
                comboBlock.Clear();comboBlock.SetFloat(AlphaId,opacity);comboBlock.SetFloat(RingId,0);
                var at=d.at+new Vector3(d.dx*e,d.dy*e,0);
                Graphics.DrawMesh(comboQuad,Matrix4x4.TRS(at,Quaternion.identity,new Vector3(d.width*scale,d.width*.65f*scale,1)),dustMaterial,0,matchCamera,0,comboBlock,false,false);
            }
        }

        // ---- combo-shadow.js: trzy krótkie cienie prawdziwej kończyny ----
        const float ShadowLife=170,ShadowInterval=42;
        // owned: wypieczone siatki tej klatki (używane ponownie); pozostałe listy - jedna pozycja na każdą podsiatkę do narysowania
        sealed class ShadowFrame {public readonly List<Mesh> owned=new List<Mesh>(),meshes=new List<Mesh>();public readonly List<Matrix4x4> matrices=new List<Matrix4x4>();public readonly List<int> submeshes=new List<int>();
            public readonly List<Texture> textures=new List<Texture>();public readonly List<Color> colours=new List<Color>();public Vector4[] points=new Vector4[4];public int count;public float radius,at,edge;}
        sealed class LimbShadow
        {
            public readonly List<ShadowFrame> frames=new List<ShadowFrame>();public readonly Stack<ShadowFrame> pool=new Stack<ShadowFrame>();
            public string key;public float lastSample=float.NegativeInfinity,lastTime=float.NegativeInfinity;public Vector3? lastTip;
            public GameObject owner;public Renderer[] renderers;public Dictionary<string,Transform> bones;
        }
        readonly LimbShadow[] limbShadows={new LimbShadow(),new LimbShadow()};
        bool limbShadowChecked;
        static void LimbShadowClear(LimbShadow s)
        {foreach(var f in s.frames)s.pool.Push(f);s.frames.Clear();s.key=null;s.lastTip=null;s.lastSample=float.NegativeInfinity;s.lastTime=float.NegativeInfinity;}
        void LimbShadowExpire(LimbShadow s,float now){while(s.frames.Count>0&&now-s.frames[0].at>=ShadowLife){s.pool.Push(s.frames[0]);s.frames.RemoveAt(0);}}
        static string BoneName(string name){var i=name.LastIndexOf(':');if(i>=0)name=name.Substring(i+1);return name.StartsWith("mixamorig",StringComparison.Ordinal)?name.Substring(9):name;}
        void LimbShadowBind(LimbShadow s,GameObject actor)
        {
            if(s.owner==actor)return;
            LimbShadowClear(s);s.owner=actor;s.bones=new Dictionary<string,Transform>();
            foreach(var t in actor.GetComponentsInChildren<Transform>(true)){var n=BoneName(t.name);if(!s.bones.ContainsKey(n))s.bones[n]=t;}
            s.renderers=actor.GetComponentsInChildren<Renderer>(true);
        }
        void LimbShadowUpdate(int side)
        {
            var s=limbShadows[side];var actor=actors[side];
            if(!actor){LimbShadowClear(s);s.owner=null;return;}
            LimbShadowBind(s,actor);
            var p=match.Presentation(side);var c=p.Action;var now=comboFxClock;
            if(!(c.Source["comboTrails"] is JArray trails)){LimbShadowClear(s);return;}
            var t=(float)p.Seconds;JToken trail=null;
            foreach(var item in trails)if(t>=(float)item["from"]&&t<=(float)item["to"]){trail=item;break;}
            if(trail==null)return;
            var token=c.Id+":"+p.Face+":"+(int)trail["group"];
            if(token!=s.key||t<s.lastTime-.035f){LimbShadowClear(s);s.key=token;}
            s.lastTime=t;LimbShadowExpire(s,now);
            if(match.HoldingContact||now-s.lastSample<ShadowInterval)return;
            var bone=(string)trail["bone"]??"";var limbSide=bone.Contains("Left")?"Left":"Right";
            var head=bone.Contains("Head")||bone.Contains("Neck");var leg=bone.Contains("Foot")||bone.Contains("Leg")||bone.Contains("Toe")||bone.Contains("Knee");
            var names=head?new[]{"Spine2","Neck","Head"}:leg?new[]{limbSide+"UpLeg",limbSide+"Leg",limbSide+"Foot",limbSide+"ToeBase"}:new[]{limbSide+"Arm",limbSide+"ForeArm",limbSide+"Hand",limbSide+"HandMiddle2"};
            var points=new List<Vector3>(4);foreach(var n in names)if(s.bones.TryGetValue(n,out var b)&&b)points.Add(b.position);
            if(points.Count<2)return;
            if(points.Count>2&&!head)points[0]=Vector3.Lerp(points[0],points[1],.32f);
            // px płótna postaci oryginału (1024×640, 3.25 jednostki na 640 px) w jednostkach świata Unity
            var canvasPx=3.25f/640*(float)c.Scale;
            var tip=points[points.Count-1];
            var motion=s.lastTip.HasValue?Vector2.Distance(tip,s.lastTip.Value)/canvasPx:float.PositiveInfinity;
            if(motion<7)return;
            var length=0f;for(var i=1;i<points.Count;i++)length+=Vector2.Distance(points[i],points[i-1]);
            var radius=Mathf.Clamp(length/canvasPx*.13f,13,28)*canvasPx;
            if(s.frames.Count==3){s.pool.Push(s.frames[0]);s.frames.RemoveAt(0);}
            var frame=s.pool.Count>0?s.pool.Pop():new ShadowFrame();
            frame.count=points.Count;for(var i=0;i<4;i++)frame.points[i]=i<points.Count?(Vector4)points[i]:Vector4.zero;
            frame.radius=radius;frame.edge=canvasPx*1.5f;frame.at=now;frame.meshes.Clear();frame.matrices.Clear();frame.submeshes.Clear();frame.textures.Clear();frame.colours.Clear();
            var slot=0;
            foreach(var r in s.renderers)
            {
                if(!r||!r.enabled||!r.gameObject.activeInHierarchy)continue;
                Mesh mesh;
                if(r is SkinnedMeshRenderer skinned)
                {
                    if(!skinned.sharedMesh)continue;
                    if(slot>=frame.owned.Count)frame.owned.Add(new Mesh{name="Combo limb shadow"});
                    mesh=frame.owned[slot++];skinned.BakeMesh(mesh,true);
                }
                else if(r is MeshRenderer){var filter=r.GetComponent<MeshFilter>();if(!filter||!filter.sharedMesh)continue;mesh=filter.sharedMesh;}
                else continue;
                var material=r.sharedMaterial;var tex=material&&material.HasProperty(MainTexId)?material.GetTexture(MainTexId):null;
                var colour=material&&material.HasProperty(ColorId)?material.GetColor(ColorId):Color.white;
                for(var sub=0;sub<mesh.subMeshCount;sub++)
                {
                    frame.meshes.Add(mesh);frame.matrices.Add(r.localToWorldMatrix);frame.submeshes.Add(sub);frame.textures.Add(tex);frame.colours.Add(colour);
                }
                if(previewDirectory!=null&&!limbShadowChecked&&r is SkinnedMeshRenderer)
                {
                    // kontrola w podglądzie: wypieczona siatka musi leżeć tam, gdzie postać (wcześniejsza próba dała olbrzymie kliny)
                    limbShadowChecked=true;var bb=mesh.bounds;var world=GeometryUtility.CalculateBounds(new[]{bb.min,bb.max},r.localToWorldMatrix);
                    Debug.Log("ARENA_LIMB_SHADOW_CHECK baked="+world.center.ToString("F3")+"/"+world.size.ToString("F3")+" renderer="+r.bounds.center.ToString("F3")+"/"+r.bounds.size.ToString("F3"));
                }
            }
            s.frames.Add(frame);s.lastTip=tip;s.lastSample=now;
        }
        void DrawLimbShadows(int side)
        {
            var s=limbShadows[side];if(s.frames.Count==0||!actors[side])return;
            LimbShadowExpire(s,comboFxClock);var layer=actors[side].layer;
            for(var i=0;i<s.frames.Count;i++)
            {
                var f=s.frames[i];var age=comboFxClock-f.at;if(age<18)continue;
                comboBlock.Clear();
                comboBlock.SetFloat(AlphaId,.43f*Mathf.Pow(1-age/ShadowLife,1.1f));comboBlock.SetFloat(RadiusId,f.radius);comboBlock.SetFloat(EdgeId,f.edge);
                comboBlock.SetFloat(CountId,f.count);for(var k=0;k<4;k++)comboBlock.SetVector(PointIds[k],f.points[k]);
                // starsze dalej, wszystkie za obecną postacią (oryginał rysuje je pod nią na jej płótnie)
                comboBlock.SetFloat(PushId,.35f+(s.frames.Count-1-i)*.03f);
                for(var m=0;m<f.meshes.Count;m++)
                {
                    if(f.textures[m])comboBlock.SetTexture(MainTexId,f.textures[m]);else comboBlock.SetTexture(MainTexId,Texture2D.whiteTexture);
                    comboBlock.SetColor(ColorId,f.colours[m]);
                    Graphics.DrawMesh(f.meshes[m],f.matrices[m],limbShadowMaterial,layer,matchCamera,f.submeshes[m],comboBlock,false,false);
                }
            }
        }

        void ComboFxTick()
        {
            if(match==null)return;
            var dt=Mathf.Clamp(comboFrameMs,0,100);if(match.Paused)dt=0;
            comboFxClock+=dt;
            ShakeStep(dt,out var sx,out var sy,out var cover,out var opening,out var focus);
            var zoom=FinisherZoom(dt,out var zoomWorld);
            if(camFocus>0){opening=true;focus=Mathf.Max(focus,camFocus);}
            PresentStage(sx,sy,cover,opening,focus,zoom,zoomWorld);
            if(!ComboFxReady())return;
            if(flashLeft>0&&flashMaterial)
            {
                // biały błysk przez cały ekran, 0,2 s
                var a=.85f*Mathf.Pow(flashLeft/200,2);flashLeft=Mathf.Max(0,flashLeft-dt);
                var cam=matchCamera.transform;var size=matchCamera.orthographicSize*2*matchCamera.aspect*3;
                comboBlock.Clear();comboBlock.SetFloat(AlphaId,a);
                Graphics.DrawMesh(comboQuad,Matrix4x4.TRS(cam.position+cam.forward*(matchCamera.nearClipPlane+.05f),cam.rotation,new Vector3(size,size,1)),flashMaterial,0,matchCamera,0,comboBlock,false,false);
            }
            for(var i=0;i<2;i++)LimbShadowUpdate(i);
            DrawCracks();
            DrawSurface(dt);
            DrawDust();
            for(var i=0;i<2;i++)DrawLimbShadows(i);
        }
    }
}
