using System;
using System.Collections.Generic;
using UnityEngine;
using Braxhorn.Arena.Domain;

namespace Braxhorn.Arena
{
    // SUPER COMBO - propozycja efektu (właściciel 2.12.2026: „Efektowne ma być… wyrenderować zdjęcia czy filmy
    // przed akceptacją”). Wyłączone w grze, dopóki właściciel nie zaakceptuje (ComboFxEnabled); podgląd w CI je włącza.
    // Skład: przygaszenie areny (skupienie na zawodnikach), świetliste powidoki atakującego, rozbłysk i fala
    // w punkcie każdego trafienia serii, wstrząs kamery; ostatni cios mocniej. Bez zmian w regułach walki.
    public sealed partial class NativeMatchPlayer
    {
        public static bool ComboFxEnabled;
        sealed class ComboGhost {public Mesh[] meshes;public Matrix4x4[] matrices;public int count;public float born;}
        struct ComboBurst {public Vector3 at;public float born,size,seed;public Color colour;}
        readonly List<ComboGhost> comboGhosts=new List<ComboGhost>();
        readonly List<ComboBurst> comboBursts=new List<ComboBurst>();
        Material comboGhostMaterial,comboBurstMaterial;MaterialPropertyBlock comboBlock;Mesh comboQuad;
        float comboFocus,comboShake,comboGhostClock;int comboHits;
        readonly float[] comboLift=new float[2],comboLiftPower=new float[2];float comboSlow;bool comboWasActive;
        UnityEngine.UI.Text comboBanner;float comboBannerAt;
        // Zwolnienie czasu po kończącym ciosie (tylko walka lokalna; pojedynek online ma własny zegar).
        float ComboFxTimeScale()
        {
            if(!ComboFxEnabled||comboSlow<=0)return 1;
            comboSlow-=Time.unscaledDeltaTime;return .3f;
        }
        static readonly int ComboFocusId=Shader.PropertyToID("_BraxFocus"),ComboColourId=Shader.PropertyToID("_Color"),ComboPhaseId=Shader.PropertyToID("_Phase"),ComboSeedId=Shader.PropertyToID("_Seed");
        const float ComboGhostLife=.32f,ComboBurstLife=.34f;

        void ComboFxReset()
        {
            comboFocus=0;comboShake=0;comboHits=0;comboBursts.Clear();Shader.SetGlobalFloat(ComboFocusId,0);comboSlow=0;comboWasActive=false;comboLift[0]=comboLift[1]=0;if(comboBanner){Destroy(comboBanner.gameObject);comboBanner=null;}
            foreach(var g in comboGhosts)g.born=-10;
        }
        bool ComboFxReady()
        {
            if(comboGhostMaterial&&comboBurstMaterial)return true;
            var ghost=Resources.Load<Shader>("ComboFx/ComboGhost");var burst=Resources.Load<Shader>("ComboFx/ComboBurst");
            if(!ghost||!burst||!ghost.isSupported||!burst.isSupported)return false;
            comboGhostMaterial=new Material(ghost);comboBurstMaterial=new Material(burst);comboBlock=new MaterialPropertyBlock();
            comboQuad=new Mesh{name="Combo burst quad",vertices=new[]{new Vector3(-.5f,-.5f),new Vector3(.5f,-.5f),new Vector3(.5f,.5f),new Vector3(-.5f,.5f)},
                uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)},triangles=new[]{0,2,1,0,3,2}};
            return true;
        }
        Vector3 ComboWorld(Point2 point,float z)
        {var world=3.25/640/match.Scale;return new Vector3((float)((point.X-match.Width/2)*world),(float)((match.Floor-point.Y)*world),z);}

        // Zdarzenie walki: trafienie w trakcie COMBO.
        void ComboFxEvent(MatchEvent e)
        {
            if(!ComboFxEnabled||match==null||e.Action!="COMBO"||(e.Kind!="hit"&&e.Kind!="slam")||!ComboFxReady())return;
            comboHits++;
            var action=match.Fighter(e.Actor).Configuration["COMBO"];var final=(int?)action.Source["finisherGroup"];
            if(final==null){var top=0;foreach(var h in action.Hits.Values)top=Math.Max(top,h.Group);final=top;}
            var last=e.Group>=final.Value;
            var heavy=last||e.Kind=="slam";
            comboShake=Mathf.Max(comboShake,heavy?1:.62f);
            if(e.Target>=0&&e.Target<2){comboLift[e.Target]=1;comboLiftPower[e.Target]=heavy?.34f:.15f;}
            if(heavy)comboSlow=.5f;
            comboBursts.Add(new ComboBurst{at=ComboWorld(e.Point,-1),born=Time.unscaledTime,size=heavy?2.3f:1.35f,seed=comboHits*1.7f,colour=heavy?new Color(1,.95f,.7f):new Color(.62f,1,.38f)});
            if(heavy)comboBursts.Add(new ComboBurst{at=ComboWorld(e.Point,-1),born=Time.unscaledTime+.05f,size=3.4f,seed=comboHits*.9f,colour=new Color(.25f,.9f,.2f)});
        }
        void ComboFxSpawnGhost(int side)
        {
            if(!actors[side])return;
            ComboGhost ghost=null;foreach(var g in comboGhosts)if(Time.unscaledTime-g.born>ComboGhostLife){ghost=g;break;}
            var renderers=actors[side].GetComponentsInChildren<SkinnedMeshRenderer>(false);
            if(ghost==null){if(comboGhosts.Count>=7)return;ghost=new ComboGhost{meshes=new Mesh[8],matrices=new Matrix4x4[8]};comboGhosts.Add(ghost);}
            ghost.count=0;
            foreach(var r in renderers)
            {
                if(ghost.count>=ghost.meshes.Length||!r.sharedMesh||!r.enabled)continue;
                var mesh=ghost.meshes[ghost.count]??(ghost.meshes[ghost.count]=new Mesh{name="Combo ghost"});
                try{r.BakeMesh(mesh,true);}catch(Exception){continue;}
                // odsunięte w głąb sceny: żywy zawodnik zasłania własny powidok
                ghost.matrices[ghost.count]=Matrix4x4.Translate(new Vector3(0,0,1.5f))*Matrix4x4.TRS(r.transform.position,r.transform.rotation,Vector3.one);
                ghost.count++;
            }
            ghost.born=Time.unscaledTime;
        }
        void ComboFxTick()
        {
            if(match==null||!ComboFxEnabled||!ComboFxReady()){if(comboFocus>0)ComboFxReset();return;}
            var dt=Mathf.Min(.05f,Time.unscaledDeltaTime);var side=-1;
            for(var i=0;i<2;i++)if(match.Fighter(i).ActionId=="COMBO"||match.Fighter(i).ComboApproach)side=i;
            var active=side>=0&&match.Phase==MatchPhase.Fighting;
            if(!active)comboHits=0;
            // wejście: napis i rozbłysk przy atakującym w chwili startu serii
            if(active&&!comboWasActive)
            {
                var start=actors[side]?actors[side].transform.position+new Vector3(0,1.1f,-1):Vector3.zero;
                comboBursts.Add(new ComboBurst{at=start,born=Time.unscaledTime,size=3f,seed=2.1f,colour=new Color(.3f,.95f,.25f)});
                if(skin&&skin.Current=="hud")
                {
                    if(comboBanner)Destroy(comboBanner.gameObject);
                    var style=new Newtonsoft.Json.Linq.JObject{["font"]="Teko",["weight"]=700,["size"]=86,["color"]="rgb(196, 255, 120)",["italic"]=true,["letterSpacing"]=2,["shadow"]="rgb(16, 110, 12) 0px 4px 0px"};
                    comboBanner=skin.Label("SUPER COMBO",new Newtonsoft.Json.Linq.JArray(skin.Size.x/2-340,skin.Size.y*.33f-55,680,110),style,TextAnchor.MiddleCenter);
                    comboBanner.horizontalOverflow=HorizontalWrapMode.Overflow;comboBanner.text="SUPER COMBO";comboBannerAt=Time.unscaledTime;
                }
            }
            comboWasActive=active;
            if(comboBanner)
            {
                var t=Time.unscaledTime-comboBannerAt;
                if(t>.95f){Destroy(comboBanner.gameObject);comboBanner=null;}
                else
                {
                    var grow=t<.14f?Mathf.Lerp(1.7f,1,t/.14f):1+Mathf.Max(0,t-.6f)*.5f;var alpha=t<.08f?t/.08f:t>.6f?1-(t-.6f)/.35f:1;
                    var c=comboBanner.color;c.a=Mathf.Clamp01(alpha);comboBanner.color=c;
                    var baseScale=86f/Mathf.Max(1,comboBanner.fontSize);comboBanner.rectTransform.localScale=new Vector3(baseScale*grow,baseScale*grow,1);
                }
            }
            // podbicie trafionego: krótki skok i odchylenie po każdym ciosie serii
            for(var i=0;i<2;i++)
            {
                if(comboLift[i]<=0||!actors[i])continue;
                comboLift[i]=Mathf.MoveTowards(comboLift[i],0,dt/.24f);var p=1-comboLift[i];var hop=4*p*(1-p);
                actors[i].transform.position+=new Vector3(0,hop*comboLiftPower[i],0);
                actors[i].transform.rotation=Quaternion.Euler(0,0,match.Fighter(i).Face*hop*comboLiftPower[i]*38)*actors[i].transform.rotation;
            }
            comboFocus=Mathf.MoveTowards(comboFocus,active?1:0,dt/(active?.16f:.45f));
            Shader.SetGlobalFloat(ComboFocusId,comboFocus);
            if(active&&!match.Paused){comboGhostClock-=dt;if(comboGhostClock<=0){comboGhostClock=.055f;ComboFxSpawnGhost(side);}}
            var layer=gameObject.layer;
            foreach(var g in comboGhosts)
            {
                var age=Time.unscaledTime-g.born;if(age<0||age>ComboGhostLife)continue;
                var k=1-age/ComboGhostLife;comboBlock.Clear();comboBlock.SetColor(ComboColourId,new Color(.3f,1,.22f,.55f*k*k));
                for(var m=0;m<g.count;m++)for(var s=0;s<g.meshes[m].subMeshCount;s++)Graphics.DrawMesh(g.meshes[m],g.matrices[m],comboGhostMaterial,layer,matchCamera,s,comboBlock,false,false);
            }
            for(var b=comboBursts.Count-1;b>=0;b--)
            {
                var burst=comboBursts[b];var age=Time.unscaledTime-burst.born;
                if(age>ComboBurstLife){comboBursts.RemoveAt(b);continue;}
                if(age<0)continue;
                comboBlock.Clear();comboBlock.SetColor(ComboColourId,burst.colour);comboBlock.SetFloat(ComboPhaseId,age/ComboBurstLife);comboBlock.SetFloat(ComboSeedId,burst.seed);
                Graphics.DrawMesh(comboQuad,Matrix4x4.TRS(burst.at,Quaternion.identity,Vector3.one*burst.size),comboBurstMaterial,layer,matchCamera,0,comboBlock,false,false);
            }
            // wstrząs kamery; tło jest przypięte do kamery, więc drgają zawodnicy względem areny
            comboShake=Mathf.MoveTowards(comboShake,0,dt*3.4f);
            var home=new Vector3(0,(float)(match.Floor-match.Height/2)*(3.25f/640/(float)match.Scale),-8);var power=comboShake*comboShake;var time=Time.unscaledTime;
            matchCamera.transform.position=home+new Vector3((Mathf.PerlinNoise(time*37,.3f)-.5f)*.14f*power,(Mathf.PerlinNoise(.7f,time*41)-.5f)*.10f*power,0);
        }
    }
}
