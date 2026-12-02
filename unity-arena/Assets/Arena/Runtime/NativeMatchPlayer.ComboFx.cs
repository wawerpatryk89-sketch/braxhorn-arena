using System;
using System.Collections.Generic;
using UnityEngine;
using Braxhorn.Arena.Domain;

namespace Braxhorn.Arena
{
    // SUPER COMBO - propozycja efektu (właściciel 2.12.2026: „Efektowne ma być… wyrenderować zdjęcia czy filmy
    // przed akceptacją”). Wyłączone w grze, dopóki właściciel nie zaakceptuje (ComboFxEnabled); podgląd w CI je włącza.
    // Skład: przygaszenie areny (skupienie na zawodnikach), świetliste powidoki atakującego, rozbłysk i fala
    // w punkcie każdego trafienia serii, wstrząs kamery; ostatni cios mocniej. Czasy ciosów i serii zostają bez zmian (właściciel 2.12 02:50: czasy są ustalone).
    public sealed partial class NativeMatchPlayer
    {
        public static bool ComboFxEnabled;
        sealed class ComboGhost {public Mesh[] meshes;public Matrix4x4[] matrices;public int count;public float born;}
        struct ComboBurst {public Vector3 at;public float born,size,seed,wide;public Color colour;}
        readonly List<ComboGhost> comboGhosts=new List<ComboGhost>();
        readonly List<ComboBurst> comboBursts=new List<ComboBurst>();
        Material comboGhostMaterial,comboBurstMaterial;MaterialPropertyBlock comboBlock;Mesh comboQuad;
        float comboFocus,comboShake,comboGhostClock;int comboHits;
        readonly float[] comboLift=new float[2],comboLiftPower=new float[2],comboLiftTime=new float[2];bool comboWasActive;
        static readonly int ComboFocusId=Shader.PropertyToID("_BraxFocus"),ComboColourId=Shader.PropertyToID("_Color"),ComboPhaseId=Shader.PropertyToID("_Phase"),ComboSeedId=Shader.PropertyToID("_Seed");
        const float ComboGhostLife=.32f,ComboBurstLife=.34f;

        void ComboFxReset()
        {
            comboFocus=0;comboShake=0;comboQuake=0;comboFocusHold=0;comboOwner=-1;comboContextUntil=0;comboHits=0;comboBursts.Clear();Shader.SetGlobalFloat(ComboFocusId,0);comboWasActive=false;comboLift[0]=comboLift[1]=0;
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

        // Zdarzenia walki: trafienia serii oraz FINISHER - kończący cios, rzut albo łamanie po serii i upadek wyrzuconego rywala.
        int comboOwner=-1;float comboContextUntil,comboQuake,comboFocusHold;
        void ComboFxEvent(MatchEvent e)
        {
            if(!ComboFxEnabled||match==null||!ComboFxReady())return;
            var now=Time.unscaledTime;
            if(e.Action=="COMBO"&&(e.Kind=="hit"||e.Kind=="slam"))
            {
                comboHits++;comboOwner=e.Actor;comboContextUntil=now+4;comboFocusHold=now+1.4f;
                var action=match.Fighter(e.Actor).Configuration["COMBO"];var final=(int?)action.Source["finisherGroup"];
                if(final==null){var top=0;foreach(var h in action.Hits.Values)top=Math.Max(top,h.Group);final=top;}
                var heavy=e.Group>=final.Value||e.Kind=="slam";
                comboShake=Mathf.Max(comboShake,heavy?1:.62f);
                // mieszane reakcje: cios w górę wybija rywala w powietrze, prosty/boczny tylko podrywa i odpycha
                var style="push";foreach(var h in action.Hits.Values)if(h.Group==e.Group){style=ArenaMatch.ComboHitStyle(h);break;}
                var rise=style=="rise";
                if(e.Target>=0&&e.Target<2){comboLift[e.Target]=1;comboLiftPower[e.Target]=heavy?.5f:rise?.44f:.12f;comboLiftTime[e.Target]=heavy?.42f:rise?.32f:.2f;}
                comboBursts.Add(new ComboBurst{at=ComboWorld(e.Point,-1),born=now,size=heavy?2.3f:1.35f,seed=comboHits*1.7f,colour=heavy?new Color(1,.95f,.7f):new Color(.62f,1,.38f)});
                if(heavy)ComboFxFinisher(ComboWorld(e.Point,-1),e.Target);
            }
            else if(now<comboContextUntil&&comboOwner>=0&&e.Kind=="slam"&&e.Actor==comboOwner)
            {
                // rzut / łamanie kończące serię: to jest finisher
                ComboFxFinisher(ComboWorld(e.Point,-1),e.Target);comboContextUntil=now+2.5f;
            }
            else if(now<comboContextUntil&&comboOwner>=0&&e.Kind=="land"&&e.Actor!=comboOwner&&e.Actor>=0&&e.Actor<2&&actors[e.Actor])
            {
                // wyrzucony rywal uderza o ziemię
                ComboFxFinisher(actors[e.Actor].transform.position+new Vector3(0,.5f,-1),e.Actor);comboContextUntil=0;
            }
        }
        // Finisher: ziemia i obraz się trzęsą, duży rozbłysk w punkcie uderzenia i fala po ziemi pod rywalem.
        void ComboFxFinisher(Vector3 at,int target)
        {
            var now=Time.unscaledTime;comboShake=1;comboQuake=1;comboFocusHold=now+1.1f;
            comboBursts.Add(new ComboBurst{at=at,born=now,size=3.2f,seed=comboHits*.9f+1,colour=new Color(1,.93f,.62f)});
            comboBursts.Add(new ComboBurst{at=at,born=now+.06f,size=4.6f,seed=comboHits*.5f+2,colour=new Color(.28f,.9f,.22f)});
            var ground=target>=0&&target<2&&actors[target]?actors[target].transform.position:at;ground.y=.06f;ground.z=-1;
            comboBursts.Add(new ComboBurst{at=ground,born=now+.02f,size=1,wide=6.5f,seed=3.3f,colour=new Color(.95f,.9f,.7f)});
            comboBursts.Add(new ComboBurst{at=ground,born=now+.14f,size=1,wide=9f,seed=5.1f,colour=new Color(.5f,.75f,.4f)});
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
            // wejście: rozbłysk przy atakującym w chwili startu serii (bez napisu - właściciel 2.12 02:43: żadnego napisu)
            if(active&&!comboWasActive)
            {
                var start=actors[side]?actors[side].transform.position+new Vector3(0,1.1f,-1):Vector3.zero;
                comboBursts.Add(new ComboBurst{at=start,born=Time.unscaledTime,size=3f,seed=2.1f,colour=new Color(.3f,.95f,.25f)});
            }
            comboWasActive=active;
            // podbicie trafionego: krótki skok i odchylenie po każdym ciosie serii
            for(var i=0;i<2;i++)
            {
                if(comboLift[i]<=0||!actors[i])continue;
                comboLift[i]=Mathf.MoveTowards(comboLift[i],0,dt/Mathf.Max(.1f,comboLiftTime[i]));var p=1-comboLift[i];var hop=4*p*(1-p);
                actors[i].transform.position+=new Vector3(0,hop*comboLiftPower[i],0);
                actors[i].transform.rotation=Quaternion.Euler(0,0,match.Fighter(i).Face*hop*Mathf.Min(.2f,comboLiftPower[i])*38)*actors[i].transform.rotation;
            }
            var focused=active||Time.unscaledTime<comboFocusHold; // arena zostaje przygaszona do końca finishera
            comboFocus=Mathf.MoveTowards(comboFocus,focused?1:0,dt/(focused?.16f:.45f));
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
                Graphics.DrawMesh(comboQuad,Matrix4x4.TRS(burst.at,Quaternion.identity,burst.wide>0?new Vector3(burst.wide,burst.wide*.2f,1):Vector3.one*burst.size),comboBurstMaterial,layer,matchCamera,0,comboBlock,false,false);
            }
            // wstrząs kamery; tło jest przypięte do kamery, więc drgają zawodnicy względem areny
            comboShake=Mathf.MoveTowards(comboShake,0,dt*3.4f);comboQuake=Mathf.MoveTowards(comboQuake,0,dt/.75f);
            var home=new Vector3(0,(float)(match.Floor-match.Height/2)*(3.25f/640/(float)match.Scale),-8);var power=comboShake*comboShake;var time=Time.unscaledTime;
            var quake=comboQuake*comboQuake;
            matchCamera.transform.position=home+new Vector3((Mathf.PerlinNoise(time*37,.3f)-.5f)*(.14f*power+.10f*quake),(Mathf.PerlinNoise(.7f,time*41)-.5f)*.10f*power+Mathf.Sin(time*58)*.13f*quake,0);
        }
    }
}
