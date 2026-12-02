using System;
using System.Collections.Generic;
using UnityEngine;
using Braxhorn.Arena.Domain;

namespace Braxhorn.Arena
{
    // SUPER COMBO - propozycja efektu do akceptacji właściciela (2.12.2026). W grze wyłączone (ComboFxEnabled=false),
    // podgląd w CI je włącza. Zamówienie właściciela: każdy cios odpycha rywala (cios w górę wybija w powietrze,
    // prosty/boczny odpycha - reguła w ArenaMatch.ComboDrive), finisher (rzut, łamanie albo ostatni cios) z trzęsieniem
    // ziemi i obrazu, rywal odlatuje. Bez napisów, bez zmian czasów ciosów.
    // Środki: przygaszenie areny w trakcie serii, krótki biały błysk w punkcie każdego trafienia, wstrząs kamery,
    // podbicie trafionego; przy finisherze silniejszy wstrząs, drganie ziemi (obraz w pionie) i fala po podłodze.
    public sealed partial class NativeMatchPlayer
    {
        public static bool ComboFxEnabled;
        struct ComboBurst {public Vector3 at;public float born,life,size,wide;public Color colour;}
        readonly List<ComboBurst> comboBursts=new List<ComboBurst>();
        Material comboBurstMaterial,comboSmokeMaterial;MaterialPropertyBlock comboBlock;Mesh comboQuad;
        // Smuga mgły za ciosem (właściciel 2.12 04:21): kłęby wzdłuż drogi szybko poruszającej się dłoni albo stopy atakującego.
        struct ComboPuff {public Vector3 at,drift;public float born,life,size,seed;}
        readonly List<ComboPuff> comboPuffs=new List<ComboPuff>();
        readonly Transform[][] comboLimbs=new Transform[2][];readonly Vector3[][] comboLimbLast=new Vector3[2][];readonly GameObject[] comboLimbOwner=new GameObject[2];
        static readonly string[] ComboLimbNames={"LeftHand","RightHand","LeftFoot","RightFoot"};
        static readonly int ComboSeedId=Shader.PropertyToID("_Seed");
        float comboFocus,comboShake,comboQuake,comboFocusHold,comboContextUntil,comboClock,comboFrameMs=16;
        int comboOwner=-1;
        // Zatrzymanie klatki przy trafieniu (właściciel 2.12 04:18: „każde uderzenie zatrzymanie klatki… efekt wstrząśnięcia”).
        // Walka stoi przez tyle ms, obraz drga; prędkość animacji ciosów bez zmian.
        double comboHitStop;
        double ComboFxHold(double frameMs)
        {
            if(!ComboFxEnabled||comboHitStop<=0)return frameMs;
            var used=Math.Min(comboHitStop,frameMs);comboHitStop-=used;return frameMs-used;
        }
        readonly float[] comboLift=new float[2],comboLiftPower=new float[2],comboLiftTime=new float[2];
        static readonly int ComboFocusId=Shader.PropertyToID("_BraxFocus"),ComboColourId=Shader.PropertyToID("_Color"),ComboPhaseId=Shader.PropertyToID("_Phase");
        static readonly Color ComboFlash=new Color(1,.95f,.84f),ComboDust=new Color(.82f,.78f,.7f);

        void ComboFxReset()
        {
            comboFocus=comboShake=comboQuake=comboFocusHold=comboContextUntil=0;comboOwner=-1;comboHitStop=0;comboBursts.Clear();
            comboLift[0]=comboLift[1]=0;comboPuffs.Clear();comboLimbOwner[0]=comboLimbOwner[1]=null;Shader.SetGlobalFloat(ComboFocusId,0);
        }
        bool ComboFxReady()
        {
            if(comboBurstMaterial)return true;
            var burst=Resources.Load<Shader>("ComboFx/ComboBurst");var smoke=Resources.Load<Shader>("ComboFx/ComboSmoke");
            if(!burst||!burst.isSupported||!smoke||!smoke.isSupported)return false;
            comboBurstMaterial=new Material(burst);comboSmokeMaterial=new Material(smoke);comboBlock=new MaterialPropertyBlock();
            comboQuad=new Mesh{name="Combo burst quad",vertices=new[]{new Vector3(-.5f,-.5f),new Vector3(.5f,-.5f),new Vector3(.5f,.5f),new Vector3(-.5f,.5f)},
                uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)},triangles=new[]{0,2,1,0,3,2}};
            return true;
        }
        Vector3 ComboWorld(Point2 point,float z)
        {var world=3.25/640/match.Scale;return new Vector3((float)((point.X-match.Width/2)*world),(float)((match.Floor-point.Y)*world),z);}
        void ComboFxBurst(Vector3 at,float size,float life,Color colour,float wide=0,float delay=0)
        {comboBursts.Add(new ComboBurst{at=at,born=comboClock+delay,life=life,size=size,wide=wide,colour=colour});}

        void ComboFxEvent(MatchEvent e)
        {
            if(!ComboFxEnabled||match==null||!ComboFxReady())return;
            if(e.Action=="COMBO"&&(e.Kind=="hit"||e.Kind=="slam"))
            {
                comboOwner=e.Actor;comboContextUntil=comboClock+4;comboFocusHold=comboClock+1.2f;
                var action=match.Fighter(e.Actor).Configuration["COMBO"];var final=(int?)action.Source["finisherGroup"];
                if(final==null){var top=0;foreach(var h in action.Hits.Values)top=Math.Max(top,h.Group);final=top;}
                var last=e.Group>=final.Value||e.Kind=="slam";
                var style="push";foreach(var h in action.Hits.Values)if(h.Group==e.Group){style=ArenaMatch.ComboHitStyle(h);break;}
                var rise=style=="rise";
                comboShake=Mathf.Max(comboShake,rise?.85f:.65f);comboHitStop=Math.Max(comboHitStop,last?0:rise?120:75);
                if(e.Target>=0&&e.Target<2){comboLift[e.Target]=1;comboLiftPower[e.Target]=rise?.42f:.1f;comboLiftTime[e.Target]=rise?.34f:.18f;}
                ComboFxBurst(ComboWorld(e.Point,-1),rise?.8f:.6f,.2f,ComboFlash);
                if(last)ComboFxFinisher(ComboWorld(e.Point,-1),e.Target);
            }
            else if(comboClock<comboContextUntil&&comboOwner>=0&&e.Kind=="slam"&&e.Actor==comboOwner)
            {ComboFxFinisher(ComboWorld(e.Point,-1),e.Target);comboContextUntil=comboClock+2.5f;}
            else if(comboClock<comboContextUntil&&comboOwner>=0&&e.Kind=="land"&&e.Actor!=comboOwner&&e.Actor>=0&&e.Actor<2&&actors[e.Actor])
            {ComboFxFinisher(actors[e.Actor].transform.position+new Vector3(0,.4f,-1),e.Actor,false);comboContextUntil=0;}
        }
        // Finisher: mocny wstrząs, drganie ziemi, błysk i fala kurzu po podłodze pod rywalem.
        void ComboFxFinisher(Vector3 at,int target,bool flash=true)
        {
            comboShake=1;comboQuake=1;comboFocusHold=comboClock+1;comboHitStop=Math.Max(comboHitStop,200);
            if(flash)ComboFxBurst(at,.85f,.22f,ComboFlash);
            var ground=target>=0&&target<2&&actors[target]?actors[target].transform.position:at;ground.y=.04f;ground.z=-1;
            ComboFxBurst(ground,1,.45f,ComboDust,3.2f);
            ComboFxBurst(ground,1,.55f,ComboDust*.6f,4.6f,.07f);
        }
        void ComboFxTrail(int side,bool on)
        {
            var actor=actors[side];if(!actor)return;
            if(comboLimbOwner[side]!=actor)
            {
                comboLimbOwner[side]=actor;comboLimbs[side]=new Transform[ComboLimbNames.Length];comboLimbLast[side]=new Vector3[ComboLimbNames.Length];
                foreach(var t in actor.GetComponentsInChildren<Transform>(true))
                    for(var n=0;n<ComboLimbNames.Length;n++)
                        if(comboLimbs[side][n]==null&&t.name.EndsWith(ComboLimbNames[n],StringComparison.OrdinalIgnoreCase))comboLimbs[side][n]=t;
                for(var n=0;n<ComboLimbNames.Length;n++)if(comboLimbs[side][n])comboLimbLast[side][n]=comboLimbs[side][n].position;
            }
            var dt=Mathf.Max(1e-4f,comboFrameMs/1000);
            for(var n=0;n<ComboLimbNames.Length;n++)
            {
                var limb=comboLimbs[side][n];if(!limb)continue;
                var now=limb.position;var last=comboLimbLast[side][n];comboLimbLast[side][n]=now;
                if(!on||comboPuffs.Count>=140)continue;
                var travel=(now-last).magnitude;if(travel/dt<5f)continue; // tylko szybki ruch ciosu
                var steps=Mathf.Clamp(Mathf.CeilToInt(travel/.14f),1,4);
                for(var j=0;j<steps;j++)
                {
                    var at=Vector3.Lerp(last,now,(j+.5f)/steps);at.z=.4f; // za zawodnikami - mgła nie zasłania twarzy
                    var seed=(comboPuffs.Count*7.31f+n*3.1f+comboClock*13)%100;
                    comboPuffs.Add(new ComboPuff{at=at,drift=new Vector3((Mathf.Repeat(seed,1)-.5f)*.3f,.25f,0),born=comboClock-j*dt/steps,life=.36f,size=.1f+Mathf.Min(.07f,travel*.15f),seed=seed});
                }
            }
        }
        void ComboFxTick()
        {
            var dt=Mathf.Clamp(comboFrameMs/1000,0,.05f);comboClock+=dt;
            if(match==null||!ComboFxEnabled||!ComboFxReady()){if(comboFocus>0)ComboFxReset();return;}
            var active=false;for(var i=0;i<2;i++)if(match.Fighter(i).ActionId=="COMBO"||match.Fighter(i).ComboApproach)active=true;
            for(var i=0;i<2;i++)ComboFxTrail(i,match.Fighter(i).ActionId=="COMBO"&&dt>0);
            active&=match.Phase==MatchPhase.Fighting;
            var focused=active||comboClock<comboFocusHold;
            comboFocus=Mathf.MoveTowards(comboFocus,focused?1:0,dt/(focused?.18f:.45f));
            Shader.SetGlobalFloat(ComboFocusId,comboFocus);
            for(var i=0;i<2;i++)
            {
                if(comboLift[i]<=0||!actors[i])continue;
                comboLift[i]=Mathf.MoveTowards(comboLift[i],0,dt/Mathf.Max(.1f,comboLiftTime[i]));var p=1-comboLift[i];var hop=4*p*(1-p);
                actors[i].transform.position+=new Vector3(0,hop*comboLiftPower[i],0);
            }
            var layer=gameObject.layer;
            for(var b=comboBursts.Count-1;b>=0;b--)
            {
                var burst=comboBursts[b];var age=comboClock-burst.born;
                if(age>burst.life){comboBursts.RemoveAt(b);continue;}
                if(age<0)continue;
                comboBlock.Clear();comboBlock.SetColor(ComboColourId,burst.colour);comboBlock.SetFloat(ComboPhaseId,age/burst.life);
                var scale=burst.wide>0?new Vector3(burst.wide,burst.wide*.18f,1):Vector3.one*burst.size;
                Graphics.DrawMesh(comboQuad,Matrix4x4.TRS(burst.at,Quaternion.identity,scale),comboBurstMaterial,layer,matchCamera,0,comboBlock,false,false);
            }
            for(var b=comboPuffs.Count-1;b>=0;b--)
            {
                var puff=comboPuffs[b];var age=comboClock-puff.born;
                if(age>puff.life){comboPuffs.RemoveAt(b);continue;}
                var k=age/puff.life;comboBlock.Clear();comboBlock.SetColor(ComboColourId,new Color(.74f,.76f,.8f,.26f));comboBlock.SetFloat(ComboPhaseId,k);comboBlock.SetFloat(ComboSeedId,puff.seed);
                var size=puff.size*(1+k*1.1f);
                Graphics.DrawMesh(comboQuad,Matrix4x4.TRS(puff.at+puff.drift*age,Quaternion.Euler(0,0,puff.seed*57),Vector3.one*size),comboSmokeMaterial,layer,matchCamera,0,comboBlock,false,false);
            }
            comboShake=Mathf.MoveTowards(comboShake,0,dt*3.6f);comboQuake=Mathf.MoveTowards(comboQuake,0,dt/.7f);
            var home=new Vector3(0,(float)(match.Floor-match.Height/2)*(3.25f/640/(float)match.Scale),-8);
            var power=comboShake*comboShake;var quake=comboQuake*comboQuake;var t=comboClock;
            matchCamera.transform.position=home+new Vector3((Mathf.PerlinNoise(t*37,.3f)-.5f)*(.12f*power+.06f*quake),(Mathf.PerlinNoise(.7f,t*41)-.5f)*.08f*power+Mathf.Sin(t*55)*.09f*quake,0);
        }
    }
}
