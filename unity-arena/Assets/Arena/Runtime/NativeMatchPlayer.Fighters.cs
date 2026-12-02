using System;
using System.Collections;
using System.Threading.Tasks;
using Braxhorn.Arena.Domain;
using UnityEngine;

namespace Braxhorn.Arena
{
    // Shared fighter loading/rendering for every mode (moved out of the removed
    // adventure partial when the owner dropped adventure mode, 30.11.2026).
    public sealed partial class NativeMatchPlayer
    {
        IEnumerator LoadFighter(string id,int side,int requestId,Action<CombatConfiguration> ready)
        {
            var request=Resources.LoadAsync<FighterDefinition>("Fighters/"+id+"/"+id);yield return request;
            if(disposed||requestId!=generation)yield break;
            var definition=request.asset as FighterDefinition;
            if(!definition||!definition.complete||!definition.configuration||!definition.prefab){Fail("Brak pełnych zasobów postaci: "+id);yield break;}
            var packed=definition.configuration.bytes;var character=definition.baseId;var parse=Task.Run(()=>CombatConfiguration.Read(character,packed));
            while(!parse.IsCompleted){if(disposed||requestId!=generation)yield break;yield return null;}
            if(disposed||requestId!=generation)yield break;
            if(parse.IsFaulted){Fail(parse.Exception?.GetBaseException().Message??"Błąd konfiguracji");yield break;}
            SpawnFighter(side,definition);ready(parse.Result);
        }
        void SpawnFighter(int side,FighterDefinition definition)
        {
            if(actors[side])Destroy(actors[side]);definitions[side]=definition;actors[side]=new GameObject("Native actor "+side);
            var rig=Instantiate(definition.prefab,actors[side].transform);poses[side]=rig.GetComponent<FighterPosePlayer>();poses[side].Initialize(definition);
            rig.AddComponent<NativeFighterAppearance>().Apply(definition);
        }
        void RenderFighter(int side,FighterPresentation f,double? clock=null,bool replayPose=false)
        {
            if(!actors[side]||!poses[side])return;
            RenderActor(actors[side],poses[side],f,side==0,clock,replayPose);
        }
        void RenderActor(GameObject actor,FighterPosePlayer pose,FighterPresentation f,bool player,double? clock=null,bool replayPose=false)
        {
            var c=f.Action;const float depth=1;
            pose.Sample(c.Id,f.Seconds,clock??match.SimulationMs/1000,replayPose||match.HoldingContact?0:(float)c.TransitionMs/1000);
            actor.transform.localScale=Vector3.one*(float)c.Scale*depth;
            var angle=(bool?)c.Source["faceCamera"]==true?0:(bool?)c.Source["opponentQuarter"]==true?2*((double?)c.Source["stageYaw"]??.95)*180/Math.PI:180;
            var rotation=f.Face<0?angle:0;
            actor.transform.rotation=Quaternion.Euler(0,(float)rotation,0);
            var pixel=3.25/640;var world=pixel/match.Scale;
            actor.transform.position=new Vector3((float)((f.X-match.Width/2)*world+f.Face*(512-c.PivotAt(f.Frame))*pixel*c.Scale*depth),(float)(f.Height*world+(c.AnchorAt(f.Frame)-550)*pixel*c.Scale*depth),0);
        }
    }
}
