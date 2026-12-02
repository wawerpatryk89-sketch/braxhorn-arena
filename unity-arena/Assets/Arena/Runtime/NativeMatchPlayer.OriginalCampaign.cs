using System;
using System.Collections.Generic;
using System.Linq;
using Braxhorn.Arena.Domain;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Braxhorn.Arena
{
    // Arcade i turniej 1:1 z oryginału v271: po wyborze zawodnika nie ma wyboru areny (arena jest losowa),
    // arcade startuje od razu, turniej pokazuje drabinkę; po każdej walce plansza kampanii
    // („ARCADE” ze ścieżką siedmiu rywali albo „TURNIEJ” z drabinką). Plansza składana jest z części
    // zdjętych z oryginalnej gry, w układzie funkcji campaignBoard() / eightFighterView().
    public sealed partial class NativeMatchPlayer
    {
        static readonly int[] BracketX={12,460,908};
        static readonly int[][] BracketY={new[]{44,150,256,362},new[]{97,309},new[]{203}};
        static readonly int[] BracketOrder={0,2,1,3};
        CampaignRun boardRun;

        bool CampaignBoardReady(string mode)=>OriginalReady&&skin.Page("campaign")?[mode]?["background"]!=null;
        bool CampaignSkin=>FightSkin&&(Modes[modeIndex]=="arcade"||Modes[modeIndex]=="tournament"||Modes[modeIndex]=="survival")&&CampaignBoardReady(Modes[modeIndex]);
        bool hubLegacy;

        // jak randomArena() w oryginale: dowolna arena poza bieżącą
        void CampaignRandomArena()
        {
            var count=mediaCatalog?.Arenas.Length??0;if(count<2)return;
            var pick=random.Next(count-1);arenaIndex=pick>=arenaIndex?pick+1:pick;
        }

        // Po wyborze zawodnika w arcade / turnieju.
        void CampaignEnter()
        {
            if(loading||mediaCatalog==null)return;
            var mode=Modes[modeIndex];var player=Base(Variants[variantIndex]);
            if(mode=="tournament")
            {
                var run=new CampaignRun(mode,player,Roster,random.NextDouble);run.Next();
                CampaignBoard(run);return;
            }
            CampaignStartFight(null);
        }
        void CampaignStartFight(CampaignRun prepared)
        {
            if(loading)return;
            CampaignRandomArena();
            foreach(var p in menuPages)p.SetActive(false);
            skin.Freeze();
            if(prepared!=null&&prepared==campaign&&!campaign.Finished&&match!=null)ContinueSession();
            else BeginSession(prepared);
            if(!loading&&match==null)ShowMenuPage(menuRoster);
        }

        string CampaignStatus(CampaignRun run,string opponent)
        {
            var player=Display(run.Player);
            if(run.Finished)return run.Champion==run.Player?"MISTRZ: "+player:"KONIEC · "+(run.Champion!=null?"ZWYCIĘZCA: "+Display(run.Champion):"SPRÓBUJ PONOWNIE");
            var stage=run.Mode=="arcade"?"WALKA "+(run.Index+1)+" / "+run.Opponents.Count:run.Rounds.Count==3?"FINAŁ":run.Rounds.Count==2?"PÓŁFINAŁ":"RUNDA 1";
            return stage+" · "+player+" VS "+Display(opponent);
        }

        void CampaignBoard(CampaignRun run)
        {
            var page=skin.Page("campaign")?[run.Mode] as JObject;if(page==null)return;
            boardRun=run;LeaveIntegrationPages();
            var opponent=run.Next();
            skin.Show("campaign",(string)page["background"],()=>
            {
                if(run.Mode=="tournament")BracketPaint(page,run);else ArcadePaint(page,run,opponent);
                var style=page["status"];
                if(style!=null)
                {
                    var r=style["rect"];var right=run.Mode=="tournament";
                    var text=right?skin.Label("Stan",new JArray((float)r[0]+(float)r[2]-600,(float)r[1],600,(float)r[3]),style,TextAnchor.MiddleRight)
                        :skin.Label("Stan",r,style,TextAnchor.MiddleCenter);
                    text.horizontalOverflow=HorizontalWrapMode.Overflow;text.text=CampaignStatus(run,opponent);
                }
                if(run.Finished&&page["again"]!=null)skin.Patch("Zagraj od nowa",page["again"]);
                var hits=page["hits"];
                skin.Hit("Wybór zawodnika",hits?["campaignBack"]?["rect"],()=>{if(loading)return;menuAudio?.Cue();ShowSelection();ShowMenuPage(menuRoster);});
                skin.Hit("Walcz",hits?["campaignStart"]?["rect"],()=>{if(loading)return;menuAudio?.Cue(true);CampaignStartFight(run.Finished?null:run);});
            });
        }

        // Drabinka ośmiu zawodników: te same współrzędne co eightFighterView() w oryginale.
        void BracketPaint(JObject page,CampaignRun run)
        {
            var tree=page["tree"];if(tree==null)return;
            var scale=Mathf.Min((float)tree[2]/1260f,(float)tree[3]/468f);
            var rows=page["rows"];var pending=page["pending"];
            for(var r=0;r<3;r++)
                for(var i=0;i<4>>r;i++)
                {
                    var index=r==0?BracketOrder[i]:i;
                    var bout=r<run.Rounds.Count&&index<run.Rounds[r].Count?run.Rounds[r][index]:null;
                    var boxX=(BracketX[r]-12)*scale;var boxY=(BracketY[r][i]-44)*scale;
                    if(bout!=null&&bout==run.Current&&!run.Finished&&page["active"]!=null)skin.SpriteAt("Aktywna walka",page["active"],boxX,boxY);
                    for(var k=0;k<2;k++)
                    {
                        CampaignBout source=null;
                        if(r==1&&run.Rounds.Count>0&&i+k*2<run.Rounds[0].Count)source=run.Rounds[0][i+k*2];
                        if(r==2&&run.Rounds.Count>1&&k<run.Rounds[1].Count)source=run.Rounds[1][k];
                        var name=(bout!=null?(k==0?bout.A:bout.B):null)??source?.Winner;
                        var rowY=boxY+k*46*scale;
                        if(name==null){var empty=pending?[r+"-"+i+"-"+k];if(empty!=null)skin.Sprite("Miejsce "+r+i+k,empty);continue;}
                        var lost=bout?.Winner!=null&&bout.Winner!=name;var you=name==run.Player;
                        var look=rows?[name]?[you?(lost?"playerLost":"player"):lost?"lost":"normal"]??rows?[name]?["normal"];
                        if(look!=null)skin.SpriteAt(name,look,boxX,rowY);
                        var mark=you?page["you"]:bout?.Winner==name?page["won"]:null;
                        if(mark!=null)skin.SpriteAt("Znacznik "+name,mark,boxX,rowY);
                    }
                }
        }

        // ---------- WYZWANIA I REKORDY, SURVIVAL ----------
        string PlayerChipName()=>online?.Authenticated==true&&!string.IsNullOrEmpty(online.Name)?online.Name:!string.IsNullOrEmpty(progress?.Name)?progress.Name:"GRACZ";
        void ChipLabels(JToken chip)
        {
            if(chip?["name"]==null)return;
            var name=skin.Label("Gracz",chip["name"]["rect"],chip["name"],TextAnchor.MiddleLeft);name.horizontalOverflow=HorizontalWrapMode.Overflow;name.text=PlayerChipName();
            if(chip["you"]!=null){var you=skin.Label("TY",chip["you"]["rect"],chip["you"],TextAnchor.MiddleLeft);you.horizontalOverflow=HorizontalWrapMode.Overflow;you.text="TY";}
        }
        void OriginalHub()
        {
            var page=skin.Page("hub");if(page==null)return;LeaveIntegrationPages();hubLegacy=false;
            skin.Release(new HashSet<string>());
            skin.Show("hub",(string)page["background"],()=>
            {
                ChipLabels(page["chip"]);var hits=page["hits"];
                skin.Hit("Wstecz",hits?["hubBack"]?["rect"],()=>{menuAudio?.Cue();OriginalModes();});
                skin.Hit("Survival",hits?["survivalMode"]?["rect"],()=>{menuAudio?.Cue(true);if(skin.Page("survival")!=null)OriginalSurvival();else{modeIndex=4;hubLegacy=true;ShowMenuPage(menuSetup);hubLegacy=false;}});
                // lista wyzwań i ranking są jeszcze na dotychczasowych ekranach
                skin.Hit("Wyzwania",hits?["challengesMode"]?["rect"],()=>{menuAudio?.Cue(true);hubLegacy=true;ShowMenuPage(menuHub);hubLegacy=false;OpenChallenges();});
                skin.Hit("Ranking",hits?["achievementsMode"]?["rect"],()=>{menuAudio?.Cue(true);ShowMenuPage(menuRecords);});
            });
        }
        static readonly string[] SurvivalLevels={"survival-easy","survival-normal","survival-hard"};
        string SurvivalState(JObject page){var states=(JObject)page["states"];return (string)(states[SurvivalLevels[Mathf.Clamp(difficulty,0,2)]]??states.Properties().First().Value);}
        void OriginalSurvival()
        {
            var page=skin.Page("survival");if(page==null)return;LeaveIntegrationPages();
            modeIndex=Array.IndexOf(Modes,"survival");spectatorRequested=false;
            skin.Show("survival",SurvivalState(page),()=>
            {
                ChipLabels(page["chip"]);var hits=page["hits"];var text=page["text"];
                // rekord świata wymaga rankingu online; własny rekord z zapisanego postępu
                var player=Base(Variants[variantIndex]);var best=0;
                foreach(var fighter in Roster){var row=progress?.Fighter(fighter);if(row?["bestSurvival"]!=null)best=Mathf.Max(best,(int)row["bestSurvival"]);}
                void Put(string key,string value){if(text?[key]==null)return;var t=skin.Label(key,text[key]["rect"],text[key],TextAnchor.MiddleLeft);t.horizontalOverflow=HorizontalWrapMode.Overflow;t.text=value;}
                Put("best","—");Put("bestNote","Brak połączenia. Spróbuj ponownie.");
                Put("own",best>0?best.ToString():"—");Put("ownNote",best>0?PlayerChipName():"Brak zapisanego wyniku na tym poziomie.");
                skin.Hit("Wstecz",hits?["survivalBack"]?["rect"],()=>{menuAudio?.Cue();OriginalHub();});
                for(var i=0;i<SurvivalLevels.Length;i++)
                {
                    var value=i;
                    skin.Hit(SurvivalLevels[i],hits?[SurvivalLevels[i]]?["rect"],()=>{difficulty=value;menuAudio?.Cue();skin.SetState(SurvivalState(page),.32f);RefreshSelection();});
                }
                skin.Hit("Wybierz zawodnika",hits?["survivalStart"]?["rect"],()=>{menuAudio?.Cue(true);ShowMenuPage(menuRoster);});
            });
        }
        // Plansza między walkami survival (survivalBoard() w oryginale).
        void SurvivalBoard()
        {
            var page=skin.Page("campaign")?["survival"] as JObject;if(page==null||survival==null)return;
            var run=survival;LeaveIntegrationPages();
            var opponent=run.Next();
            skin.Show("campaign",(string)page["background"],()=>
            {
                var numbers=page["numbers"] as JArray;var hp=page["hp"] as JArray;
                if(numbers!=null&&numbers.Count>0)skin.Sprite("Pokonani",numbers[Mathf.Clamp(run.Score,0,numbers.Count-1)]);
                var health=run.Finished?page["over"]:hp!=null&&hp.Count>1?hp[Mathf.Clamp(Mathf.RoundToInt((float)run.Hp),1,hp.Count-1)]:null;
                if(health!=null&&health.Type!=JTokenType.Null)skin.Sprite("Zdrowie",health);
                var versus=skin.Page("campaign")?["arcade"]?["versus"]?[run.Player]?[opponent??"END"];
                if(versus!=null)skin.Sprite("Para",versus);
                var style=page["status"];
                if(style!=null)
                {
                    var record=progress?.Fighter(run.Player)?["bestSurvival"];
                    var text=skin.Label("Stan",style["rect"],style,TextAnchor.MiddleCenter);text.horizontalOverflow=HorizontalWrapMode.Overflow;
                    text.text="ZWYCIĘSTWA: "+run.Score+" · REKORD: "+(record!=null?(int)record:0);
                }
                if(run.Finished&&page["again"]!=null)skin.Patch("Nowa seria",page["again"]);
                var hits=page["hits"];
                skin.Hit("Wybór zawodnika",hits?["campaignBack"]?["rect"],()=>{if(loading)return;menuAudio?.Cue();ShowSelection();ShowMenuPage(menuRoster);});
                skin.Hit("Kolejna walka",hits?["campaignStart"]?["rect"],()=>
                {
                    if(loading)return;menuAudio?.Cue(true);CampaignRandomArena();skin.Freeze();
                    if(run.Finished||match==null)BeginSession();else ContinueSession();
                    if(!loading&&match==null)ShowMenuPage(menuRoster);
                });
            });
        }

        // Ścieżka arcade: siedem kart rywali, nagłówek „X VS Y”.
        void ArcadePaint(JObject page,CampaignRun run,string opponent)
        {
            var slots=page["slots"] as JArray;var cards=page["cards"];var numbers=page["numbers"];if(slots==null||cards==null)return;
            for(var i=0;i<run.Opponents.Count&&i<slots.Count;i++)
            {
                var key=i<run.Index?"done":i==run.Index?(run.Eliminated?"lost":"current"):"upcoming";
                var card=cards[run.Opponents[i]]?[key];
                if(card!=null)skin.SpriteAt("Rywal "+(i+1),card,(float)slots[i][0]-(float)slots[0][0],(float)slots[i][1]-(float)slots[0][1]);
                var number=numbers?[key=="lost"?"current":key]?[i];
                if(number!=null)skin.Sprite("Numer "+(i+1),number);
            }
            var versus=page["versus"]?[run.Player]?[opponent??(run.Champion??"END")];
            if(versus!=null)skin.Sprite("Para",versus);
        }
    }
}
