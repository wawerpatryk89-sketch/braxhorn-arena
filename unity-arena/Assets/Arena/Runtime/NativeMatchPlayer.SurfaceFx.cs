using System;
using System.Collections.Generic;
using UnityEngine;
using Braxhorn.Arena.Domain;

namespace Braxhorn.Arena
{
    // Efekty trafień i podłoża przeniesione 1:1 z oryginału v271 (właściciel 2.12 19:24: „dopieść zwykłą walkę”):
    //  - combat.js contactFeedback: 5 zielonych iskier (#64ff35, 7 px, poświata 14 px, 25 px, 0,42 s) przy każdym trafieniu i bloku poza combo,
    //  - arena-catalog.js BRAX_ARENA_SURFACES.effectsFor + combat.js spawnHitVFX: materiał areny przy upadku (śnieg, woda, ziemia, gruz, metal,
    //    lawa, energia, mata) - dwa kłęby przy ziemi, 24 drobiny, pierścień przy wodzie, dodatki (płatki, para, puls, szczelina lawy),
    //  - surfaceMotionStep: drobny pył spod stóp przy chodzeniu i biegu (co 180 ms).
    // Wymiary w px CSS oryginału liczone dla wysokości gry 412 px (jak kurz combo).
    public sealed partial class NativeMatchPlayer
    {
        sealed class SurfaceSettings
        {
            public string preset,special;public Color color;public float count,radius,duration,sizeScale=1,opacity=1,intensity=1,direction=1;
            public bool ground,scrape,ring,lavaSeep;
        }
        // kind: 0 drobina, 1 kłąb przy ziemi, 2 pierścień wody, 3 puls reaktora, 4 szczelina lawy, 5 płatek, 6 para, 7 iskra trafienia
        // shape (shader): 0 kropka, 1 gradient (dd/77), 2 kwadracik, 3 obręcz, 4 lawa, 5 owal, 6 gradient kłębu (bb/55), 7 gradient pary
        struct SurfaceParticle {public Vector3 at;public float born,duration,w,h,dx,dy,fall,angle,endScale,opacity,side,glow;public Color color;public int shape,kind;}
        readonly List<SurfaceParticle> surfaceParticles=new List<SurfaceParticle>();
        Material particleMaterial;
        static readonly int ShapeId=Shader.PropertyToID("_Shape"),GlowId=Shader.PropertyToID("_Glow");
        readonly float[] scrapeElapsed=new float[2],scrapeDistance=new float[2];readonly double[] scrapeLastX={double.NaN,double.NaN};
        float surfaceImpactAt=-1e9f;

        static readonly Dictionary<string,string> SurfaceGroup=new Dictionary<string,string>{
            ["winter-station"]="Snow",["himalaya"]="Snow",["snow"]="Snow",
            ["underground"]="Concrete",["nocny-targ"]="Concrete",["rooftop-city"]="Concrete",["metro"]="Concrete",["brooklyn"]="Concrete",
            ["beach"]="Nature",["jungle"]="Nature",["savanna"]="Nature",["temple"]="Nature",
            ["harbor"]="Metal",["carrier"]="Metal",["reactor"]="Metal",["foundry"]="Metal",
            ["volcano"]="Fantasy",["dragon"]="Fantasy",["aquarium"]="Fantasy",["storm-complex"]="Fantasy",["octagon"]="Fantasy"};
        // profiles[typ] = (preset, kolor, liczba, promień, czas, dźwięk)
        static readonly Dictionary<string,(string preset,string color,int count,float radius,float duration,string sound)> SurfaceProfile=new Dictionary<string,(string,string,int,float,float,string)>{
            ["Snow"]=("snow","#e8f6ff",12,85,.65f,"surface-snow"),["Concrete"]=("debris","#b7afa5",12,90,.48f,"surface-concrete"),
            ["Nature"]=("earth","#b5a276",10,85,.55f,"surface-nature"),["Metal"]=("metal","#ffd48a",14,105,.38f,"surface-metal"),
            ["Fantasy"]=("energy","#c8a0ff",12,95,.55f,"surface-fantasy")};
        static readonly Dictionary<string,(string special,string preset,string color,float radius,int count,float duration)> SurfaceArena=new Dictionary<string,(string,string,string,float,int,float)>{
            ["snow"]=(null,"snow","#f0f8ff",125,16,.85f),["himalaya"]=(null,"snow","#e4f4ff",135,16,.9f),["winter-station"]=(null,"snow","#d9ebf6",115,16,.8f),
            ["beach"]=(null,"earth","#e7c38c",125,14,.75f),["savanna"]=(null,"earth","#c89455",120,14,.72f),["jungle"]=(null,"earth","#718453",100,14,.7f),
            ["temple"]=("petals","debris","#d2c7b8",90,12,.6f),["underground"]=(null,"splash","#b4c8d2",95,14,.55f),["rooftop-city"]=(null,"splash","#b2cbd8",100,12,.55f),
            ["brooklyn"]=(null,"splash","#becbd1",100,14,.6f),["metro"]=(null,"splash","#bac4cb",95,12,.5f),["nocny-targ"]=(null,"splash","#bce7f3",110,14,.6f),
            ["harbor"]=(null,"splash","#a8d8eb",120,16,.65f),["carrier"]=(null,"splash","#c4e4ef",125,16,.65f),["reactor"]=("pulse","metal","#dcecf6",115,14,.4f),
            ["foundry"]=("steam","splash","#ddbd9e",130,16,.48f),["volcano"]=(null,"lava","#f29252",115,16,.6f),["dragon"]=(null,"splash","#b6c9c5",110,14,.6f),
            ["aquarium"]=(null,"splash","#b4edf7",110,14,.65f),["storm-complex"]=(null,"splash","#b8dbe9",125,16,.65f),["octagon"]=(null,"ground","#d8d8d8",65,6,.35f)};
        static Color Hex(string h){ColorUtility.TryParseHtmlString(h,out var c);return c;}
        string SurfaceArenaId()
        {
            var id=(mediaCatalog!=null&&arenaIndex>=0&&arenaIndex<mediaCatalog.Arenas.Length?mediaCatalog.Arenas[arenaIndex].id:null)??"";
            id=id.ToLowerInvariant();if(id.StartsWith("arena-",StringComparison.Ordinal))id=id.Substring(6);
            var dash=id.LastIndexOf('-');if(dash>0&&id.Length-dash==9&&long.TryParse(id.Substring(dash+1),out _))id=id.Substring(0,dash);
            return id;
        }
        // effectsFor(arena, contact) z oryginału: contact = "ground" (upadek) albo "scrape" (stopy)
        SurfaceSettings SurfaceEffects(string contact,out string sound,out float volume,out float pitch)
        {
            var id=SurfaceArenaId();
            var type=mediaCatalog!=null&&arenaIndex>=0&&arenaIndex<mediaCatalog.Arenas.Length&&!string.IsNullOrEmpty(mediaCatalog.Arenas[arenaIndex].surfaceType)&&SurfaceProfile.ContainsKey(mediaCatalog.Arenas[arenaIndex].surfaceType)
                ?mediaCatalog.Arenas[arenaIndex].surfaceType:SurfaceGroup.TryGetValue(id,out var g)?g:"Concrete";
            var p=SurfaceProfile[type];var s=new SurfaceSettings{preset=p.preset,color=Hex(p.color),count=p.count,radius=p.radius,duration=p.duration};
            if(SurfaceArena.TryGetValue(id,out var a)){s.preset=a.preset;s.color=Hex(a.color);s.radius=a.radius;s.count=a.count;s.duration=a.duration;s.special=a.special;}
            var ground=contact=="ground";var light=contact=="scrape";
            sound=s.preset=="splash"?"surface-water":s.preset=="ground"?"surface-mat":s.preset=="debris"||s.preset=="lava"?"surface-concrete":p.sound;
            volume=light?.11f:ground?.85f:.35f;pitch=light?1.3f:ground?.88f:1.08f;
            s.count=light?4:ground?24:9;s.radius*=light?.3f:ground?1.55f:.65f;s.sizeScale=light?.55f:ground?1.65f:.85f;
            s.duration=ground?Mathf.Max(s.preset=="lava"?1.05f:.7f,s.duration*1.15f):s.duration*(light?.55f:1.1f);
            s.opacity=light?.38f:1;s.ground=true;s.scrape=light;s.special=ground?s.special:null;s.lavaSeep=ground&&s.preset=="lava";s.ring=s.preset=="splash"&&!light;
            return s;
        }
        Vector3 SurfaceWorld(Point2 p,float z=1.5f){var w=WorldPerLogical;return new Vector3((float)((p.X-match.Width/2)*w),(float)((match.Floor-p.Y)*w),z);}

        // spawnHitVFX
        void SpawnSurface(SurfaceSettings s,Vector3 at)
        {
            var css=LogicalPerCss*WorldPerLogical;var now=comboFxClock;var duration=Mathf.Clamp(s.duration*1000,80,1500);
            var force=Mathf.Clamp(s.intensity,.4f,1.5f);var count=Mathf.Clamp(Mathf.RoundToInt(s.count*Mathf.Sqrt(force)),1,24);var radius=Mathf.Clamp(s.radius*Mathf.Sqrt(force),8,220);
            bool snow=s.preset=="snow",splash=s.preset=="splash",metal=s.preset=="metal",earth=s.preset=="earth",debris=s.preset=="debris",lava=s.preset=="lava",energy=s.preset=="energy",dust=s.preset=="ground"||earth;
            if(surfaceParticles.Count>600)surfaceParticles.RemoveRange(0,surfaceParticles.Count-600);
            if(s.ground&&!s.scrape)
            {
                var plume=snow?Hex("#dff2ff"):lava?Hex("#ff6a20"):s.color;var h=snow||dust?36:22;
                foreach(var side in new[]{-1f,1f})
                    surfaceParticles.Add(new SurfaceParticle{at=at+new Vector3(0,(-(-16+h/2f))*css,0),born=now,duration=duration,w=84*css,h=h*css,color=plume,kind=1,side=side,dx=radius*css,opacity=(snow||dust?.85f:.65f)*s.opacity,shape=6});
            }
            if(s.lavaSeep)surfaceParticles.Add(new SurfaceParticle{at=at+new Vector3(0,-4*css,0),born=now,duration=950,w=180*css,h=22*css,color=Hex("#ff540c"),kind=4,shape=4,opacity=.95f});
            if(s.special=="pulse")surfaceParticles.Add(new SurfaceParticle{at=at,born=now,duration=400,w=48*css,h=12*css,color=Hex("#bba6ff"),kind=3,shape=3,opacity=.65f,glow=1.4f});
            if(s.special=="petals"||s.special=="steam")
                for(var j=0;j<5;j++)
                {
                    var petal=s.special=="petals";var dx=(j-2)*24f;
                    surfaceParticles.Add(new SurfaceParticle{at=at,born=now,duration=duration,w=(petal?9:40)*css,h=(petal?5:20)*css,dx=dx*css,dy=(petal?-8:-38)*css,color=petal?Hex("#e9a9ba"):Hex("#e4cbb7"),kind=petal?5:6,shape=petal?5:7,opacity=petal?.8f:.45f,endScale=petal?.7f:2,angle=petal?dx*3*Mathf.Deg2Rad:0});
                }
            for(var i=0;i<count;i++)
            {
                var angle=i/(float)count*Mathf.PI*2;
                var size=s.sizeScale*(dust?18+i%3*8:snow?(i%3==0?26+i%4*6:5+i%4):metal?11+i%4:splash?6+i%4:debris?5+i%4:lava?4+i%3:3+i%3);
                var dx=Mathf.Cos(angle)*radius+(s.scrape?s.direction*radius*.6f:0);
                var dy=s.ground?-Mathf.Abs(Mathf.Sin(angle))*radius*(s.scrape?.16f:.45f):Mathf.Sin(angle)*radius;
                var fall=s.ground?Mathf.Min(-dy,splash?55:snow?22:debris?18:8):0;
                surfaceParticles.Add(new SurfaceParticle{at=at,born=now,duration=duration,w=size*css,h=(metal?2:dust?size*.6f:splash?size*1.8f:size)*css,
                    dx=dx*css,dy=-dy*css,fall=-fall*css,angle=metal?angle:0,endScale=dust?2:.3f,color=s.color,opacity=s.opacity,
                    kind=0,shape=dust||snow&&i%3==0?1:debris?2:0,glow=dust||snow||debris||splash?1:energy?2.2f:1.8f});
            }
            if(s.ring&&!s.scrape)surfaceParticles.Add(new SurfaceParticle{at=at,born=now,duration=duration,w=18*css,h=18*css,dx=radius/9,dy=1.6f,color=s.color,kind=2,shape=3,opacity=.85f*s.opacity});
        }
        // contactFeedback: 5 zielonych iskier
        void HitSparks(Point2 point)
        {
            var css=LogicalPerCss*WorldPerLogical;var at=SurfaceWorld(point);
            for(var i=0;i<5;i++)
                surfaceParticles.Add(new SurfaceParticle{at=at,born=comboFxClock,duration=420,w=7*css,h=7*css,dx=Mathf.Cos(i*1.256f)*25*css,dy=-Mathf.Sin(i*1.256f)*25*css,color=Hex("#64ff35"),kind=7,shape=0,glow=3,opacity=1,endScale=.1f});
        }
        void SurfaceEvent(MatchEvent e)
        {
            if(match==null)return;
            switch(e.Kind)
            {
                case "fx:hit":case "block":if(e.Kind=="block"||e.Action!="COMBO")HitSparks(e.Point);break;
                case "fx:ground":
                {
                    var s=SurfaceEffects("ground",out var snd,out var vol,out var pitch);s.intensity=(float)e.Damage;s.direction=e.Actor>=0?match.Fighter(e.Actor).Face:1;
                    SpawnSurface(s,SurfaceWorld(e.Point));surfaceImpactAt=comboFxClock;fightAudio?.PlaySurface(snd,vol,pitch);
                    ComboImpactShake(Mathf.Min(10,7),200); // TriggerScreenShake(7,.2) z profilu podłoża
                    break;
                }
                case "fx:package":
                    if((e.Group&1)!=0)
                    {
                        var s=SurfaceEffects("ground",out _,out _,out _);s.intensity=(e.Group&2)!=0?1.45f:1.12f;s.direction=match.Fighter(e.Actor).Face;
                        SpawnSurface(s,SurfaceWorld(e.Point));surfaceImpactAt=comboFxClock;
                    }
                    break;
            }
        }
        // surfaceMotionStep: pył spod stóp w chodzie i biegu
        void SurfaceMotion(float dt)
        {
            for(var i=0;i<2;i++)
            {
                var f=match.Fighter(i);var x=f.X;var old=scrapeLastX[i];scrapeLastX[i]=x;
                var dxPct=double.IsNaN(old)?0:(x-old)/match.Width*100;
                var id=f.ActionId;var moving=id.StartsWith("WALK_",StringComparison.Ordinal)||id=="RUN"||id=="APPROACH"||id=="SLIDE"||id=="QUICK_BACK";
                if(double.IsNaN(old)||dt<=0||comboFxClock-surfaceImpactAt<180||match.Paused||match.Phase!=MatchPhase.Fighting||match.HoldingContact||match.PairActive||f.DownPhase!=null||Math.Abs(dxPct)>3||!moving)
                {scrapeElapsed[i]=scrapeDistance[i]=0;continue;}
                scrapeElapsed[i]+=dt;scrapeDistance[i]+=(float)Math.Abs(dxPct);
                if(scrapeElapsed[i]<180||scrapeDistance[i]<.45f)continue;
                scrapeElapsed[i]=scrapeDistance[i]=0;
                var s=SurfaceEffects("scrape",out var snd,out var vol,out var pitch);s.direction=-Math.Sign(dxPct==0?f.Face:dxPct);s.intensity=.16f;
                SpawnSurface(s,SurfaceWorld(new Point2(f.X-f.Face*match.ReferenceHeight*.07,match.Floor)));
                // Dźwięk podłoża przy chodzeniu (oryginał: .11/1.3 co 180 ms) wyłączony - właściciel 2.12 21:25: „tego głosu nie ma być w ogóle”. Pył zostaje.
                _=snd;_=vol;_=pitch;
            }
        }
        void DrawSurface(float dt)
        {
            if(match==null)return;
            if(!particleMaterial){var sh=Resources.Load<Shader>("ComboFx/SurfaceParticle");if(!sh||!sh.isSupported)return;particleMaterial=new Material(sh);}
            SurfaceMotion(dt);
            for(var i=surfaceParticles.Count-1;i>=0;i--)
            {
                var p=surfaceParticles[i];var t=(comboFxClock-p.born)/p.duration;
                if(t>=1){surfaceParticles.RemoveAt(i);continue;}
                var e=EaseOut(Mathf.Max(0,t));Vector3 pos;Vector2 scale;float alpha;float rot=0;
                if(p.kind==1)
                {
                    // dwa kłęby przy ziemi: 0 → .16 → .55 → 1
                    float A(float a,float b,float u)=>Mathf.Lerp(a,b,u);
                    if(e<.16f){var u=e/.16f;pos=new Vector3(A(0,p.side*p.dx*.18f,u),A(0,8,u)*LogicalPerCss*WorldPerLogical,0);scale=new Vector2(A(.25f,1.3f,u),A(.4f,1,u));alpha=A(0,p.opacity,u);}
                    else if(e<.55f){var u=(e-.16f)/.39f;pos=new Vector3(A(p.side*p.dx*.18f,p.side*p.dx*.42f,u),A(8,15,u)*LogicalPerCss*WorldPerLogical,0);scale=new Vector2(A(1.3f,1.8f,u),A(1,1.5f,u));alpha=A(p.opacity,.4f,u);}
                    else{var u=(e-.55f)/.45f;pos=new Vector3(A(p.side*p.dx*.42f,p.side*p.dx*.6f,u),A(15,20,u)*LogicalPerCss*WorldPerLogical,0);scale=new Vector2(A(1.8f,2.2f,u),A(1.5f,1.7f,u));alpha=A(.4f,0,u);}
                    // transform-origin 50% 90%: skala od dołu kłębu
                    pos.y+=p.h*(scale.y-1)*.4f;
                }
                else if(p.kind==2)
                {
                    // pierścień przy wodzie: skala .4 → (promień/9, 1,6)
                    pos=Vector3.zero;scale=new Vector2(Mathf.Lerp(.4f,p.dx,e),Mathf.Lerp(.4f,p.dy,e));alpha=Mathf.Lerp(p.opacity,0,e);
                }
                else if(p.kind==3)
                {
                    // puls reaktora: .3 → (2,5;1,5) przy .35 → (3,5;2)
                    pos=Vector3.zero;scale=e<.35f?Vector2.Lerp(new Vector2(.3f,.3f),new Vector2(2.5f,1.5f),e/.35f):Vector2.Lerp(new Vector2(2.5f,1.5f),new Vector2(3.5f,2),(e-.35f)/.65f);
                    alpha=e<.35f?Mathf.Lerp(.65f,.35f,e/.35f):Mathf.Lerp(.35f,0,(e-.35f)/.65f);
                }
                else if(p.kind==4)
                {
                    // szczelina lawy: (.45,.08) → (1,1) przy .18 → (1,.65) przy .5 → (.85,.04)
                    pos=Vector3.zero;scale=e<.18f?Vector2.Lerp(new Vector2(.45f,.08f),Vector2.one,e/.18f):e<.5f?Vector2.Lerp(Vector2.one,new Vector2(1,.65f),(e-.18f)/.32f):Vector2.Lerp(new Vector2(1,.65f),new Vector2(.85f,.04f),(e-.5f)/.5f);
                    alpha=e<.18f?Mathf.Lerp(0,.95f,e/.18f):e<.5f?Mathf.Lerp(.95f,.8f,(e-.18f)/.32f):Mathf.Lerp(.8f,0,(e-.5f)/.5f);
                }
                else if(p.kind==5||p.kind==6)
                {
                    // płatki / para: 0 → .22 → 1
                    if(e<.22f){var u=e/.22f;pos=new Vector3(p.dx*.5f*u,12*LogicalPerCss*WorldPerLogical*u,0);scale=Vector2.one*Mathf.Lerp(.4f,1,u);alpha=Mathf.Lerp(0,p.opacity,u);}
                    else{var u=(e-.22f)/.78f;pos=new Vector3(Mathf.Lerp(p.dx*.5f,p.dx,u),Mathf.Lerp(12*LogicalPerCss*WorldPerLogical,-p.dy,u),0);scale=Vector2.one*Mathf.Lerp(1,p.endScale,u);alpha=Mathf.Lerp(p.opacity,0,u);rot=p.angle*u;}
                }
                else if(p.kind==7)
                {
                    // iskra trafienia: do (dx,dy), skala .1, zanika
                    pos=new Vector3(p.dx*e,p.dy*e,0);scale=Vector2.one*Mathf.Lerp(1,.1f,e);alpha=1-e;
                }
                else
                {
                    // drobina: 0 → .45 (połowa drogi, .75) → 1 (koniec + opadanie, 0)
                    if(e<.45f){var u=e/.45f;pos=new Vector3(p.dx*.55f*u,p.dy*u,0);scale=Vector2.one*Mathf.Lerp(.6f,1,u);alpha=Mathf.Lerp(1,.75f,u);rot=p.angle*u;}
                    else{var u=(e-.45f)/.55f;pos=new Vector3(Mathf.Lerp(p.dx*.55f,p.dx,u),Mathf.Lerp(p.dy,p.dy+p.fall,u),0);scale=Vector2.one*Mathf.Lerp(1,p.endScale,u);alpha=Mathf.Lerp(.75f,0,u);rot=p.angle;}
                    alpha*=p.opacity;
                }
                comboBlock.Clear();comboBlock.SetColor(ColorId,p.color);comboBlock.SetFloat(AlphaId,alpha);comboBlock.SetFloat(ShapeId,p.shape);var glowPad=Mathf.Max(1,p.glow);comboBlock.SetFloat(GlowId,glowPad);
                Graphics.DrawMesh(comboQuad,Matrix4x4.TRS(p.at+pos,Quaternion.Euler(0,0,rot*Mathf.Rad2Deg),new Vector3(p.w*scale.x*glowPad,p.h*scale.y*glowPad,1)),particleMaterial,0,matchCamera,0,comboBlock,false,false);
            }
        }
    }
}
