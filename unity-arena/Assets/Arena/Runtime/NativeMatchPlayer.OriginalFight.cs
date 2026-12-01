using System;
using System.Collections.Generic;
using System.Linq;
using Braxhorn.Arena.Domain;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Braxhorn.Arena
{
    // Ekran walki 1:1 z oryginału v271: film zawodnika z przyciskami oryginału, ekran STEROWANIE
    // (DOTYK / CIOSY / KLAWIATURA), HUD (nazwy, paski życia, runda, zegar, wynik, COMBO), okrągłe
    // przyciski dotykowe i karta pauzy. Wartości na żywo pochodzą z ArenaMatch; wygląd z wycinków oryginału.
    // Pojedynek online zostaje na razie przy poprzednim HUD (dane gościa nie idą przez ArenaMatch).
    public sealed partial class NativeMatchPlayer
    {
        bool FightSkin=>OriginalReady&&skin.Page("fight")?["hud"]!=null;
        OriginalBar hudPlayerHp,hudOpponentHp,hudEnergy;
        Text hudPlayerName,hudOpponentName,hudRound,hudClock,hudScore,hudCombo;
        Image hudComboPlate;
        JToken hudComboStyle;
        OriginalPress hudSpecial;
        RawImage hudSpecialCharging;
        TouchFightButton stockLeft,stockRight,stockBlock,stockGrab;
        readonly List<TouchFightButton> hudButtons=new List<TouchFightButton>();
        readonly List<GameObject> hudPauseObjects=new List<GameObject>();
        bool hudStockHidden,hudPaused,hudPreview;
        string guideTab="touch";
        RawImage hudCall;
        float hudCallAt;
        MatchPhase hudPhase;
        int hudCount=-1;
        bool hudPhaseKnown,hudWasPaused;
        int hudStreak;
        float hudStreakLeft,hudStreakAt=-10;
        Vector3 hudScoreScale=Vector3.one;
        Color hudScoreColor=Color.white;
        int hudResult; // 0 = brak, 1 = ekran wyniku oryginału zlecony, 2 = brak grafiki (zostaje poprzedni panel)
        static readonly Dictionary<string,FightButton> OriginalTaps=new Dictionary<string,FightButton>
        {{"evade",FightButton.Evade},{"punch",FightButton.Punch},{"heavy",FightButton.Heavy},{"kick",FightButton.Kick},{"kick2",FightButton.HeavyKick},{"special",FightButton.Combo},{"jump",FightButton.Jump},{"energy",FightButton.Energy}};

        JObject FightPlayerPage()
        {
            var players=skin.Page("fight")?["players"] as JObject;if(players==null)return null;
            return (players[Base(Variants[variantIndex])]??players.Properties().FirstOrDefault()?.Value) as JObject;
        }

        // Po wczytaniu meczu: film zawodnika -> ekran sterowania -> walka (jak finishFilmNow/showFighterHelp w oryginale).
        void OriginalFightStart(bool intro,Action ready)
        {
            StopArenaLoop();
            if(!intro){skin.Hide();ready();return;}
            match.SetPaused(true);arenaMedia.SetPaused(true);fightAudio.SetPaused(true);Present();
            var boss=campaignOpponent=="BOSS"&&(survival!=null||campaign?.Mode=="tournament");
            var key=boss?"boss":"fighter-"+Base(Variants[variantIndex]);
            if(!mediaCatalog.Cinematics.ContainsKey(key)){OriginalGuide(ready);return;}
            var film=skin.Page("fight")?["film"];
            foreach(var b in cinemaButtons)if(b)b.transform.localScale=Vector3.zero;
            skin.ShowFilm("fightFilm",()=>
            {
                if(film==null)return;
                skin.Overlay("Wyjdź do menu",film["exit"]);skin.Overlay("Pomiń film",film["skip"]);
                skin.Hit("Wyjdź do menu",film["exit"]?["box"],()=>{cinema.Stop();RestoreCinemaButtons();ShowSelection();});
                skin.Hit("Pomiń film",film["skip"]?["box"],()=>cinema.Skip());
            });
            PlayCinema(key,false,()=>{RestoreCinemaButtons();skin.SetVideo(null);OriginalGuide(ready);});
        }
        void RestoreCinemaButtons(){foreach(var b in cinemaButtons)if(b)b.transform.localScale=Vector3.one;}

        // revisit = otwarte z pauzy: przycisk „WRÓĆ DO PAUZY →” zamiast „ROZPOCZNIJ WALKĘ →”.
        void OriginalGuide(Action done,bool revisit=false)
        {
            var player=FightPlayerPage();var guide=player?["guide"] as JObject;
            if(guide==null||guide.Count==0){skin.Hide();done();return;}
            guideTab=guide["touch"]!=null?"touch":guide.Properties().First().Name;
            var back=revisit?skin.Page("fight")?["guideBack"]:null;
            skin.Show("guide",(string)guide[guideTab],()=>
            {
                var hits=player["guideHits"];
                skin.Hit("DOTYK",hits?["helpTouchTab"]?["rect"],()=>GuideTab(guide,"touch"));
                skin.Hit("CIOSY",hits?["helpMovesTab"]?["rect"],()=>GuideTab(guide,"moves"));
                skin.Hit("KLAWIATURA",hits?["helpKeyboardTab"]?["rect"],()=>GuideTab(guide,"keyboard"));
                if(back!=null){skin.Patch("Wróć do pauzy",back);skin.Hit("Wróć do pauzy",back["hit"],()=>{menuAudio?.Cue(true);skin.Hide();done();});}
                else skin.Hit("ROZPOCZNIJ WALKĘ",hits?["helpContinue"]?["rect"],()=>{menuAudio?.Cue(true);skin.Hide();done();});
            });
        }
        void GuideTab(JObject guide,string tab)
        {if(guide[tab]==null||tab==guideTab)return;guideTab=tab;menuAudio?.Cue();skin.SetState((string)guide[tab],.15f);}

        static JToken Shifted(JToken item,float dx,float dy)
        {
            var copy=(JObject)item.DeepClone();var r=(JArray)copy["rect"];r[0]=(float)r[0]+dx;r[1]=(float)r[1]+dy;
            if(copy["box"] is JArray b){b[0]=(float)b[0]+dx;b[1]=(float)b[1]+dy;}
            return copy;
        }
        Text HudText(string name,JToken hud,string key,TextAnchor anchor,float left,float width)
        {
            var style=hud["text"]?[key];if(style==null)return null;var r=style["rect"];
            var text=skin.Label(name,new JArray(left,(float)r[1],width,(float)r[3]),style,anchor);
            text.horizontalOverflow=HorizontalWrapMode.Overflow;return text;
        }

        // HUD i sterowanie nad sceną walki.
        void OriginalHud()
        {
            var fight=skin.Page("fight");var hud=fight?["hud"];if(hud==null)return;
            var playerId=definitions[0]!=null?Base(definitions[0].id):Base(Variants[variantIndex]);
            var opponentId=definitions[1]!=null?Base(definitions[1].id):Roster[opponentIndex];
            HudRelease();
            skin.ShowOverlay("hud",()=>
            {
                // przed walką zwalniamy obrazy menu i ekranu sterowania (po kilkanaście MB każdy)
                skin.Release(new HashSet<string>());
                skin.Patch("chrome",hud["chrome"]);
                hudPlayerHp=skin.Bar("Życie gracza",hud["playerHp"],false);hudOpponentHp=skin.Bar("Życie rywala",hud["opponentHp"],true);hudEnergy=skin.Bar("Energia",hud["energy"],false);
                var portraits=hud["portraits"];var boxes=hud["portraitBox"];
                if(portraits?[playerId]!=null)skin.Sprite("Portret gracza",portraits[playerId]);
                if(portraits?[opponentId]!=null&&boxes!=null)skin.Sprite("Portret rywala",Shifted(portraits[opponentId],(float)boxes["opponent"][0]-(float)boxes["player"][0],(float)boxes["opponent"][1]-(float)boxes["player"][1]));
                var labels=hud["labels"];var mid=hud["mid"];
                float Right(string key)=>(float)hud["text"][key]["rect"][0]+(float)hud["text"][key]["rect"][2];
                hudPlayerName=HudText("Gracz",hud,"playerName",TextAnchor.MiddleRight,(float)labels["player"][0],Right("playerName")-(float)labels["player"][0]);
                hudOpponentName=HudText("Rywal",hud,"opponentName",TextAnchor.MiddleRight,(float)labels["opponent"][0],Right("opponentName")-(float)labels["opponent"][0]);
                hudRound=HudText("Runda",hud,"round",TextAnchor.MiddleCenter,(float)mid[0],(float)mid[2]);
                hudClock=HudText("Zegar",hud,"clock",TextAnchor.MiddleCenter,(float)mid[0],(float)mid[2]);
                hudScore=HudText("Wynik",hud,"score",TextAnchor.MiddleCenter,(float)mid[0],(float)mid[2]);
                if(hudScore){hudScoreScale=hudScore.rectTransform.localScale;hudScoreColor=hudScore.color;}
                hudComboStyle=hud["text"]?["combo"];
                if(hudComboStyle!=null)
                {
                    var r=hudComboStyle["rect"];var pad=(float)(hudComboStyle["paddingLeft"]??4);
                    hudComboPlate=skin.Plate("Plakietka COMBO",r,OriginalSkin.CssColor((string)hudComboStyle["background"],new Color(.01f,.035f,.024f,.91f)));
                    hudCombo=skin.Label("COMBO",new JArray((float)r[0]+pad,(float)r[1],300,(float)r[3]),hudComboStyle,TextAnchor.MiddleLeft);hudCombo.horizontalOverflow=HorizontalWrapMode.Overflow;
                }
                if(hud["menu"]!=null)
                {
                    skin.Sprite("Wróć do zawodników",hud["menu"]);
                    skin.Hit("Wróć do zawodników",hud["menu"]["box"],()=>{menuAudio?.Cue();ShowSelection();ShowMenuPage(menuRoster);});
                }
                // trening: „ĆWICZENIE” otwiera wybór ćwiczenia i ataku rywala
                if(match!=null&&match.Training&&fight["training"]!=null)
                {
                    skin.Sprite("Ćwiczenie",fight["training"]);
                    skin.Hit("Ćwiczenie",fight["training"]["box"],()=>{menuAudio?.Cue();OpenTraining();});
                }
                HudControls(FightPlayerPage());
                HudPaint();
            });
        }
        void HudControls(JObject player)
        {
            hudButtons.Clear();hudSpecial=null;hudSpecialCharging=null;
            if(player?["controls"] is not JArray list)return;
            if(stockLeft==null){stockLeft=left;stockRight=right;stockBlock=block;stockGrab=grab;}
            foreach(var entry in list)
            {
                var key=(string)entry["key"];var special=key=="special";
                if(special&&entry["charging"]!=null)hudSpecialCharging=skin.Sprite("COMBO ładuje się",entry["charging"]);
                var button=skin.FightButton(string.IsNullOrEmpty(key)?(string)entry["label"]:key,entry["idle"],entry["active"]);
                hudButtons.Add(button);buttons.Add(button);
                if(special)hudSpecial=button.GetComponent<OriginalPress>();
                switch(key)
                {
                    case "left":left=button;button.Pressed=()=>DirectionPressed(-1);button.Released=()=>directionTap.Release(-1);break;
                    case "right":right=button;button.Pressed=()=>DirectionPressed(1);button.Released=()=>directionTap.Release(1);break;
                    case "block":block=button;button.Pressed=()=>{if(match?.Fighter(DuelSide).Configuration.Character=="NINA")PressLocal(FightButton.Evade);};break;
                    case "grab":grab=button;button.Pressed=()=>{ReadInput();PressLocal(FightButton.Grab);};break;
                    default:
                        if(OriginalTaps.TryGetValue(key??"",out var action))button.Pressed=()=>{ReadInput();PressLocal(action);};
                        else Debug.LogWarning("Original fight control without native action: "+key+" / "+entry["label"]);
                        break;
                }
            }
        }
        // Przywraca przyciski menu integracyjnego jako źródło wejścia (gdy HUD oryginału znika).
        void HudRelease()
        {
            foreach(var b in hudButtons)buttons.Remove(b);hudButtons.Clear();
            if(stockLeft!=null){left=stockLeft;right=stockRight;block=stockBlock;grab=stockGrab;}
            hudPlayerHp=hudOpponentHp=hudEnergy=null;hudSpecial=null;hudSpecialCharging=null;hudPauseObjects.Clear();hudPaused=false;
            hudCall=null;hudPhaseKnown=false;hudCount=-1;hudWasPaused=false;hudStreak=0;hudStreakAt=-10;
        }
        void HudStock(bool hide)
        {
            if(hudStockHidden==hide)return;hudStockHidden=hide;var scale=hide?Vector3.zero:Vector3.one;
            if(hud)hud.enabled=!hide;if(status)status.enabled=!hide;
            if(controls)controls.transform.localScale=scale;if(pauseControl)pauseControl.transform.localScale=scale;
            if(soundControl)soundControl.transform.localScale=scale;if(pausePanel)pausePanel.transform.localScale=scale;
            if(replaySkip)replaySkip.transform.localScale=scale;if(trainingOpen)trainingOpen.transform.localScale=scale;
        }
        void HudPaint()
        {
            if(skin.Current!="hud")return;
            if(match==null)return;
            var player=match.Player;var opponent=match.Opponent;
            hudPlayerHp?.Set((float)(player.Hp/100));hudOpponentHp?.Set((float)(opponent.Hp/100));hudEnergy?.Set((float)(player.Energy/100));
            var playerId=definitions[0]!=null?Base(definitions[0].id):Base(Variants[variantIndex]);
            var opponentId=definitions[1]!=null?Base(definitions[1].id):Roster[opponentIndex];
            HudSet(hudPlayerName,(Display(playerId)+(spectating?" · CPU 1":" · TY")).ToUpperInvariant());
            HudSet(hudOpponentName,(Display(opponentId)+(spectating?" · CPU 2":" · CPU")).ToUpperInvariant());
            HudSet(hudClock,match.Training?"∞":Math.Ceiling(match.RemainingSeconds).ToString("00"));
            HudSet(hudRound,match.Training?"TRENING":"RUNDA "+match.Round+"/3");
            // seria trafień gracza jak S.combo w oryginale: „TRAFIENIA n” zamiast wyniku, gaśnie po 1,4 s bez trafienia
            if(hudStreak>0&&!match.Paused){hudStreakLeft-=Time.unscaledDeltaTime;if(hudStreakLeft<=0)hudStreak=0;}
            HudSet(hudScore,hudStreak>1?"TRAFIENIA "+hudStreak:match.PlayerWins+" : "+match.OpponentWins);
            if(hudScore)
            {
                var pulse=Mathf.Clamp01((Time.unscaledTime-hudStreakAt)/.18f);pulse=1-(1-pulse)*(1-pulse);
                hudScore.rectTransform.localScale=hudScoreScale*Mathf.Lerp(1.18f,1,pulse);hudScore.color=Color.Lerp(Color.white,hudScoreColor,pulse);
            }
            var ready=match.Training||player.Energy>=100&&player.ComboUses<2;
            HudSet(hudCombo,match.Training?"COMBO · BEZ LIMITU":player.ComboUses>=2?"COMBO 2/2":(player.Energy>=100?"COMBO GOTOWE":"COMBO "+Math.Floor(player.Energy)+"%")+" · "+player.ComboUses+"/2");
            HudComboPlate();
            if(hudSpecial)
            {
                // jak .special.charging / .special.ready w oryginale
                if(hudSpecialCharging)hudSpecialCharging.gameObject.SetActive(!ready);
                if(hudSpecial.Idle)hudSpecial.Idle.gameObject.SetActive(ready);
            }
        }
        // Wywoływane dla każdego zdarzenia meczu: trafienia gracza budują serię.
        void HudEvent(MatchEvent e)
        {
            if(e.Actor!=0||e.Kind!="hit"&&e.Kind!="slam")return;
            hudStreak++;hudStreakLeft=1.4f;if(hudStreak>1)hudStreakAt=Time.unscaledTime;
        }
        static void HudSet(Text text,string value){if(text&&text.text!=value)text.text=value;}
        void HudComboPlate()
        {
            if(!hudComboPlate||!hudCombo||hudComboStyle==null)return;
            var spacing=hudComboStyle["letterSpacing"]!=null?(float)hudComboStyle["letterSpacing"]:0;
            var pad=(float)(hudComboStyle["paddingLeft"]??4)+(float)(hudComboStyle["paddingRight"]??4);
            var k=hudCombo.rectTransform.localScale.x;
            var width=hudCombo.preferredWidth*k+spacing*hudCombo.text.Length+pad;
            var size=hudComboPlate.rectTransform.sizeDelta;if(Mathf.Abs(size.x-width)>.2f)hudComboPlate.rectTransform.sizeDelta=new Vector2(width,size.y);
        }

        // Karta pauzy z oryginału („CHWILA ODDECHU”).
        void HudPause(bool show)
        {
            if(hudPaused==show)return;hudPaused=show;
            foreach(var o in hudPauseObjects)if(o)Destroy(o);hudPauseObjects.Clear();
            var pause=skin.Page("fight")?["pause"];if(!show||pause==null)return;
            void Add(Component c){if(c)hudPauseObjects.Add(c.gameObject);}
            Add(skin.Sprite("Pauza",pause["layer"]));
            var block=skin.Hit("Tło pauzy",new JArray(0,0,skin.Size.x,skin.Size.y),null);Add(block);
            var audio=skin.Sprite("Dźwięk",fightAudio&&fightAudio.Muted?pause["audioOff"]:pause["audioOn"]);Add(audio);
            var hits=pause["hits"];
            Add(skin.Hit("Wróć do walki",hits["pauseResume"]?["rect"],()=>Pause(false)));
            Add(skin.Hit("Sterowanie",hits["pauseHelp"]?["rect"],()=>OriginalGuide(()=>{},true)));
            Add(skin.Hit("Dźwięk",hits["pauseAudio"]?["rect"],()=>{ToggleSound();skin.Fill(audio,(string)(fightAudio&&fightAudio.Muted?pause["audioOff"]:pause["audioOn"])["file"]);}));
            Add(skin.Hit("Wybór zawodnika",hits["pauseSelection"]?["rect"],()=>{ShowSelection();ShowMenuPage(menuRoster);}));
            Add(skin.Hit("Wyjdź do menu",hits["pauseExit"]?["rect"],ShowSelection));
        }

        // Komunikat na środku ekranu („3”, „2”, „1”, „FIGHT”, zwycięzca rundy) - obraz z oryginału, animacja jak @keyframes call.
        void HudCall(string key)
        {
            var fight=skin.Page("fight");var item=fight?["callouts"]?[key];if(item==null||skin.Current!="hud")return;
            if(hudCall)Destroy(hudCall.gameObject);
            hudCall=skin.Sprite("Komunikat "+key,item);hudCallAt=Time.unscaledTime;hudCall.color=new Color(1,1,1,0);
            // skalowanie wokół środka #callout (środek ekranu), nie wokół rogu wycinka
            var r=hudCall.rectTransform;var rect=item["rect"];var box=fight["calloutBox"];
            var cx=box!=null?(float)box[0]+(float)box[2]/2:skin.Size.x/2;var cy=box!=null?(float)box[1]+(float)box[3]/2:skin.Size.y/2;
            r.pivot=new Vector2((cx-(float)rect[0])/(float)rect[2],1-(cy-(float)rect[1])/(float)rect[3]);r.anchoredPosition=new Vector2(cx,-cy);
            HudCallPaint();
        }
        void HudCallPaint()
        {
            if(!hudCall)return;var t=Time.unscaledTime-hudCallAt;
            if(t>=1){Destroy(hudCall.gameObject);hudCall=null;return;}
            float alpha,scale;
            if(t<.18f){var k=CallEase(t/.18f);alpha=k;scale=Mathf.Lerp(.35f,1.07f,k);}
            else if(t<.6f){var k=CallEase((t-.18f)/.42f);alpha=1;scale=Mathf.Lerp(1.07f,1,k);}
            else{var k=CallEase((t-.6f)/.4f);alpha=1-k;scale=Mathf.Lerp(1,1.22f,k);}
            hudCall.color=new Color(1,1,1,alpha);hudCall.rectTransform.localScale=new Vector3(scale,scale,1);
        }
        // cubic-bezier(.2,.8,.2,1) z oryginału
        static float CallEase(float x)
        {
            x=Mathf.Clamp01(x);float lo=0,hi=1,u=x;
            for(var i=0;i<18;i++){u=(lo+hi)/2;var bx=3*(1-u)*(1-u)*u*.2f+3*(1-u)*u*u*.2f+u*u*u;if(bx<x)lo=u;else hi=u;}
            return 3*(1-u)*(1-u)*u*.8f+3*(1-u)*u*u+u*u*u;
        }
        void HudCallouts()
        {
            if(match==null)return;
            var phase=match.Phase;var count=phase==MatchPhase.Countdown?match.Countdown:0;
            if(match.Paused){hudWasPaused=hudPhaseKnown;return;}
            if(!hudPhaseKnown){hudPhaseKnown=true;hudPhase=phase;hudCount=-1;hudWasPaused=false;}
            if(phase==MatchPhase.Countdown){if(count!=hudCount)HudCall(count.ToString());}
            else if(phase!=hudPhase)
            {
                if(phase==MatchPhase.Fighting)HudCall("FIGHT");
                else if(hudPhase==MatchPhase.Fighting||hudPhase==MatchPhase.Countdown)HudCall(match.RoundWinner<0||definitions[match.RoundWinner]==null?"REMIS":Base(definitions[match.RoundWinner].id));
            }
            else if(hudWasPaused&&phase==MatchPhase.Fighting)HudCall("FIGHT");
            hudPhase=phase;hudCount=count;hudWasPaused=false;
        }

        // Ekran wyniku walki z oryginału (#matchEnd): portret zwycięzcy, plakietka, wynik, REWANŻ / WYBÓR ZAWODNIKA.
        bool OriginalResult()
        {
            var page=skin.Page("fight")?["result"];if(page==null||match==null||definitions[0]==null||definitions[1]==null)return false;
            var playerId=Base(definitions[0].id);var opponentId=Base(definitions[1].id);
            var draw=match.Winner<0;var champion=match.Winner==0?playerId:opponentId;
            var kicker=draw?"WYRÓWNANA WALKA":match.Winner==0?"WYGRYWASZ":"WYGRYWA PRZECIWNIK";
            if(campaign!=null&&campaign.Finished&&campaign.Champion==campaign.Player)kicker=campaign.Mode=="arcade"?"ARCADE UKOŃCZONE":"MISTRZ TURNIEJU";
            var next=campaign!=null?(campaign.Mode=="tournament"?"bracket":campaign.Finished?"summary":"next"):survival!=null?(survival.Finished?"survivalResult":"survivalNext"):null;
            // survival: plakietka „SURVIVAL · ZWYCIĘSTWA n”
            var survivalKickers=page["survivalKickers"] as JArray;
            if(survival!=null&&survivalKickers!=null&&survivalKickers.Count>0)
                return OriginalResultShow(draw?null:champion,null,match.PlayerWins+" : "+match.OpponentWins,(Display(playerId)+" — "+Display(opponentId)).ToUpperInvariant(),next,survivalKickers[Mathf.Clamp(survival.Score,0,survivalKickers.Count-1)]);
            return OriginalResultShow(draw?null:champion,kicker,match.PlayerWins+" : "+match.OpponentWins,(Display(playerId)+" — "+Display(opponentId)).ToUpperInvariant(),next);
        }
        bool OriginalResultShow(string champion,string kicker,string score,string names,string next,JToken kickerItem=null)
        {
            var page=skin.Page("fight")?["result"];if(page==null)return false;
            var file=champion==null?(string)page["draw"]:(string)page["champions"]?[champion];if(file==null)return false;
            skin.Show("result",file,()=>
            {
                if(kickerItem!=null)skin.Sprite("Plakietka",kickerItem);
                else if(kicker!=null&&page["kickers"]?[kicker]!=null)skin.Sprite("Plakietka",page["kickers"][kicker]);
                if(page["scores"]?[score]!=null)skin.Sprite("Wynik",page["scores"][score]);
                var style=page["names"];
                if(style!=null){var text=skin.Label("Zawodnicy",style["rect"],style,TextAnchor.MiddleLeft);text.horizontalOverflow=HorizontalWrapMode.Overflow;text.text=names;}
                if(next!=null&&page["rematch"]?[next]!=null)skin.Sprite("Dalej",page["rematch"][next]);
                var hits=page["hits"];
                skin.Hit("Rewanż",hits?["rematch"]?["rect"],()=>
                {
                    if(loading)return;menuAudio?.Cue(true);
                    // w arcade i turnieju „DALEJ → / DRABINKA →” otwiera planszę kampanii (jak campaignBoard w oryginale)
                    if(campaign!=null&&CampaignBoardReady(campaign.Mode)){CampaignBoard(campaign);return;}
                    if(survival!=null&&CampaignBoardReady("survival")){SurvivalBoard();return;}
                    skin.Freeze();ContinueSession();
                });
                skin.Hit("Wybór zawodnika",hits?["returnSelection"]?["rect"],()=>{if(loading)return;menuAudio?.Cue();ShowSelection();ShowMenuPage(menuRoster);});
            },false);
            return true;
        }

        void ReplayOverlay(JToken page)
        {
            skin.ShowOverlay("replay",()=>
            {
                skin.Sprite("Decydujący cios",page["label"]);skin.Sprite("Pomiń",page["skip"]);
                skin.Hit("Pomiń powtórkę",page["skip"]["box"],FinishReplay);
            });
        }

        // Co klatkę: kiedy pokazać/schować HUD oryginału i odświeżyć wartości.
        void OriginalFightTick()
        {
            if(!FightSkin)return;
            var inFight=duel==null&&match!=null&&!loading&&selection&&!selection.activeSelf&&cinema?.Active!=true;
            if(hudPreview)inFight=true;
            // po walce: ekran wyniku oryginału zamiast HUD
            if(!resultApplied&&!loading)hudResult=0;
            // powtórka nokautu: tylko napis „DECYDUJĄCY CIOS” i „POMIŃ →” z oryginału
            var replayPage=skin.Page("fight")?["replay"];
            if(inFight&&!hudPreview&&replay.Active&&replayPage!=null)
            {
                if(skin.Current!="replay"){HudRelease();ReplayOverlay(replayPage);}
                HudStock(true);return;
            }
            if(skin.Current=="replay"&&!hudPreview)skin.Hide();
            if(inFight&&!hudPreview&&resultApplied&&!replay.Active&&hudResult!=2&&skin.Page("fight")?["result"]!=null)
            {
                // także ponownie po filmie zwycięstwa, który na swój czas chowa interfejs
                if(hudResult==0||hudResult==1&&!skin.Visible){hudResult=OriginalResult()?1:2;if(hudResult==1)HudRelease();}
                if(hudResult==1){HudStock(true);return;}
            }
            if(skin.Current=="result"&&!hudPreview){if(loading)return;if(!inFight){skin.Hide();HudStock(false);return;}}
            if(inFight&&!skin.Visible)OriginalHud();
            else if(!inFight&&skin.Current=="hud"){skin.Hide();HudRelease();}
            var shown=skin.Current=="hud";
            HudStock(shown);
            if(!shown)return;
            HudPaint();
            if(!hudPreview)HudCallouts();
            HudCallPaint();
            if(match!=null)HudPause(match.Paused&&!resultApplied&&!applicationSuspended&&match.Phase!=MatchPhase.Complete&&!(trainingPanel&&trainingPanel.activeSelf)&&!replay.Active);
        }
    }
}
