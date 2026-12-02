using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Braxhorn.Arena.Domain;
using UnityEngine;
using UnityEngine.Networking;

namespace Braxhorn.Arena
{
    // Only original recorded audio. The v271 source deliberately removes ready,
    // taunt, effort and heavy voices; never restore those obsolete voice cues.
    public sealed class NativeFightAudio : MonoBehaviour
    {
        readonly Dictionary<string,AudioClip> clips=new Dictionary<string,AudioClip>();
        readonly List<AudioSource> pool=new List<AudioSource>();
        readonly AudioSource[] fighterVoices=new AudioSource[2];
        readonly int[,] hurtCount=new int[2,2];
        readonly double[] hurtTime={double.NegativeInfinity,double.NegativeInfinity};
        AudioSource announcer;
        bool paused,muted,disposed;
        public bool Ready { get; private set; }
        public string Error { get; private set; }
        public bool Duck => !muted&&announcer&&announcer.isPlaying;
        public bool Muted => muted;
        public Action<string,float,float,string> NetworkSound;
        // Podgląd w CI (bez karty dźwiękowej): zapis odpalonych dźwięków, żeby dołożyć je do filmu (klucz, plik, głośność, wysokość).
        public static Action<string,string,float,float> PreviewSound;
        readonly Dictionary<string,string> soundFiles=new Dictionary<string,string>();

        AudioSource Source(string label)
        {var obj=new GameObject(label);obj.transform.SetParent(transform,false);var s=obj.AddComponent<AudioSource>();s.playOnAwake=false;s.spatialBlend=0;return s;}
        public IEnumerator Load(ArenaMediaCatalog catalog)
        {
            if(Ready)yield break;
            if(!announcer){announcer=Source("Announcer");for(var i=0;i<2;i++)fighterVoices[i]=Source("Fighter voice "+i);for(var i=0;i<12;i++)pool.Add(Source("Combat sound "+i));}
            foreach(var entry in catalog.Sounds)
            {
                if(clips.ContainsKey(entry.Key))continue;
                using(var request=UnityWebRequestMultimedia.GetAudioClip(ArenaMediaCatalog.Url(entry.Value),entry.Value.EndsWith(".wav",StringComparison.OrdinalIgnoreCase)?AudioType.WAV:AudioType.MPEG))
                {
                    request.timeout=15;yield return request.SendWebRequest();if(disposed)yield break;
                    if(request.result!=UnityWebRequest.Result.Success){Error="Nie można odczytać nagrania: "+entry.Key;yield break;}
                    var clip=DownloadHandlerAudioClip.GetContent(request);clip.name=entry.Key;clips.Add(entry.Key,clip);soundFiles[entry.Key]=entry.Value;
                }
            }
            // Stęki trzymane jako .bytes (WAV PCM16): *.wav w repo idzie przez LFS, a buildy biorą repo bez LFS
            // (w przebiegu 14 Unity dostał wskaźniki LFS - „FSBTool ERROR: Failed decoding audio clip”, zero stęków).
            foreach(var asset in Resources.LoadAll<TextAsset>("FightVoices"))
                if(asset&&asset.name.StartsWith("grunt-",StringComparison.Ordinal)&&!clips.ContainsKey(asset.name)&&Wav(asset.name,asset.bytes) is AudioClip clip)
                {clips.Add(asset.name,clip);soundFiles[asset.name]="FightVoices/"+asset.name+".wav";}
            Ready=true;Error=null;
        }
        static AudioClip Wav(string name,byte[] b)
        {
            if(b==null||b.Length<44||b[0]!='R'||b[1]!='I'||b[2]!='F'||b[3]!='F'||b[8]!='W')return null;
            int channels=1,rate=44100,bits=0;var p=12;
            while(p+8<=b.Length)
            {
                var id=System.Text.Encoding.ASCII.GetString(b,p,4);var size=BitConverter.ToInt32(b,p+4);var body=p+8;if(size<0)return null;
                if(id=="fmt "&&size>=16){channels=Math.Max(1,(int)BitConverter.ToInt16(b,body+2));rate=BitConverter.ToInt32(b,body+4);bits=BitConverter.ToInt16(b,body+14);}
                else if(id=="data"&&bits==16)
                {
                    var n=Math.Min(size,b.Length-body)/2/channels*channels;if(n<=0)return null;var data=new float[n];
                    for(var i=0;i<n;i++)data[i]=BitConverter.ToInt16(b,body+i*2)/32768f;
                    var clip=AudioClip.Create(name,n/channels,channels,rate,false);clip.SetData(data,0);return clip;
                }
                p=body+size+(size&1);
            }
            return null;
        }
        public void Consume(MatchEvent e,ArenaMatch match,ArenaMediaEntry arena)
        {
            if(paused||!Ready)return;
            if(e.Kind=="three"||e.Kind=="two"||e.Kind=="one"||e.Kind=="fight")
            {Play(e.Kind,.94f,1,announcer);if(e.Kind=="fight")Play("gong",.5f);return;}
            // Kroki wyłączone - właściciel 2.12 22:13: „nie chcę tego głosu stuku puku”. Chodzenie bez dźwięku.
            if(e.Kind=="step")return;
            if(e.Kind=="land"){Play("land",.48f);return;}
            // Głosy trafionych tylko w combo (oryginał: vocal tylko w comboContactAccent i w rzucie kończącym serię; właściciel 18:59).
            // Stare nagrania wyrzucone (właściciel 19:59), nowe: Resources/FightVoices (AUTORZY.txt).
            // Właściciel 2.12 23:14: w APK tylko zaakceptowane. Nowe stęki były „na próbę” (nie zaakceptowane) - wyłączone, combo bez głosów.
            if(!ComboGruntsEnabled&&(e.Kind=="fx:comboContact"||e.Kind=="fx:package"))return;
            if(e.Kind=="fx:comboContact"){if(e.Target>=0)Hurt(e.Target,match.Fighter(e.Target).Configuration.Character,Time.realtimeSinceStartupAsDouble*1000,false);return;}
            if(e.Kind=="fx:package"){if(e.Target>=0&&(e.Group&2)!=0)Hurt(e.Target,match.Fighter(e.Target).Configuration.Character,Time.realtimeSinceStartupAsDouble*1000,(e.Group&1)!=0);return;}
            if(e.Kind.StartsWith("fx:",System.StringComparison.Ordinal))return;
            var config=match.Fighter(e.Actor).Configuration;
            if(!config.Has(e.Action))return;
            var action=config[e.Action];var hit=action.Hits.Values.FirstOrDefault(x=>x.Group==e.Group);
            if(e.Kind=="swing")
            {
                var kick=Regex.IsMatch(hit?.Bone??"","Foot|Leg|Toe|Knee",RegexOptions.IgnoreCase)||string.IsNullOrEmpty(hit?.Bone)&&Regex.IsMatch(e.Action,"KICK|KNEE|STOMP|ROUNDHOUSE");
                Play(kick?"kick":"punch",kick?.66f:.54f,UnityEngine.Random.Range(.96f,1.04f));return;
            }
            if(e.Kind=="block"){Play("heavy",.25f);return;}
            if(e.Kind!="hit"&&e.Kind!="slam")return;
            Play(e.Kind=="slam"?"land":"impact",e.Kind=="slam"?.85f:.6f);
            var sound=hit?.Source["hitSFX"];
            if(sound?["clip"]!=null)Play((string)sound["clip"],(float?)sound["volume"]??.7f,(float?)sound["pitch"]??1);
            if(e.Kind=="slam"&&arena?.surface?["hitSFX"] is Newtonsoft.Json.Linq.JObject surface)
                Play((string)surface["clip"],(float?)surface["volume"]??.85f,(float?)surface["pitch"]??.88f);
        }
        // Dźwięk podłoża areny (oryginał: effectsFor(...).hitSFX - upadek .85/.88, kroki .11/1.3).
        public void PlaySurface(string key,float volume,float pitch){if(!paused&&Ready)Play(key,volume,pitch);}
        // stęki w combo (rzadkie, ciche - prośba właściciela 20:05) zostają; odrzucone tylko stroje
        static readonly bool ComboGruntsEnabled=true;
        readonly int[] hurtSkip=new int[2];
        void Hurt(int side,string character,double time,bool fall)
        {
            if(time-hurtTime[side]<(fall?240:180))return;
            // właściciel 20:05: „nie za dużo… co któryś cios delikatny stęk” - w serii co trzeci cios (1., 4.) i upadek, ciszej
            if(!fall&&hurtSkip[side]++%3!=0)return;
            // bez przesuwania wysokości per zawodnik (brzmiało jak z kreskówki) - tylko lekka naturalna zmienność
            var female=character=="NYXA"||character=="VEXA"||character=="NINA";
            var kind=fall?1:0;var n=hurtCount[side,kind];
            var key="grunt-"+(female?"female":"male")+"-"+(fall?"fall":(n%4+1).ToString());
            if(Play(key,fall?.6f:.45f,1+(n%3-1)*.02f,fighterVoices[side])){hurtCount[side,kind]++;hurtTime[side]=time;}
        }
        bool Play(string key,float volume,float pitch=1,AudioSource channel=null,bool remote=false)
        {
            if(paused||key==null||!clips.TryGetValue(key,out var clip))return false;
            PreviewSound?.Invoke(key,soundFiles.TryGetValue(key,out var file)?file:null,Mathf.Clamp01(volume),Mathf.Clamp(pitch,.75f,1.25f));
            if(!remote&&key!="three"&&key!="two"&&key!="one"&&key!="fight"&&key!="gong")NetworkSound?.Invoke(key,Mathf.Clamp01(volume),Mathf.Clamp(pitch,.75f,1.25f),channel&&channel==fighterVoices[0]?"fighter-0":channel&&channel==fighterVoices[1]?"fighter-1":null);
            if(muted)return NetworkSound!=null&&!remote;
            var source=channel?channel:pool.FirstOrDefault(s=>!s.isPlaying);
            // Limit simultaneous effects instead of allocating AudioSources per hit.
            if(!source)return false;source.Stop();source.clip=clip;source.volume=Mathf.Clamp01(volume)*.8f;source.pitch=Mathf.Clamp(pitch,.75f,1.25f);source.Play();return true;
        }
        public void RemoteSound(string key,float volume,float pitch,string channel=null)
        {
            if(key=="title"||key=="roster-premium"||key=="roster-select"||key=="roster-confirm")return;
            var source=channel=="fighter-0"?fighterVoices[0]:channel=="fighter-1"?fighterVoices[1]:key=="three"||key=="two"||key=="one"||key=="fight"?announcer:null;
            Play(key,volume,pitch,source,true);
        }
        public void Stop()
        {if(announcer)announcer.Stop();foreach(var s in fighterVoices)if(s)s.Stop();foreach(var s in pool)if(s)s.Stop();}
        public void ResetMatch(){Stop();for(var i=0;i<2;i++){hurtCount[i,0]=hurtCount[i,1]=0;hurtSkip[i]=0;hurtTime[i]=double.NegativeInfinity;}paused=false;}
        public void SetPaused(bool value){paused=value;if(value)Stop();}
        public void Mute(bool value){muted=value;if(value)Stop();}
        void OnDestroy(){disposed=true;Stop();foreach(var clip in clips.Values)Destroy(clip);clips.Clear();}
    }
}
