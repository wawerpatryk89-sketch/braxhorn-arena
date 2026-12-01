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

        void OriginalGuide(Action done)
        {
            var player=FightPlayerPage();var guide=player?["guide"] as JObject;
            if(guide==null||guide.Count==0){skin.Hide();done();return;}
            guideTab=guide["touch"]!=null?"touch":guide.Properties().First().Name;
            skin.Show("guide",(string)guide[guideTab],()=>
            {
                var hits=player["guideHits"];
                skin.Hit("DOTYK",hits?["helpTouchTab"]?["rect"],()=>GuideTab(guide,"touch"));
                skin.Hit("CIOSY",hits?["helpMovesTab"]?["rect"],()=>GuideTab(guide,"moves"));
                skin.Hit("KLAWIATURA",hits?["helpKeyboardTab"]?["rect"],()=>GuideTab(guide,"keyboard"));
                skin.Hit("ROZPOCZNIJ WALKĘ",hits?["helpContinue"]?["rect"],()=>{menuAudio?.Cue(true);skin.Hide();done();});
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
        }
        void HudStock(bool hide)
        {
            if(hudStockHidden==hide)return;hudStockHidden=hide;var scale=hide?Vector3.zero:Vector3.one;
            if(hud)hud.enabled=!hide;if(status)status.enabled=!hide;
            if(controls)controls.transform.localScale=scale;if(pauseControl)pauseControl.transform.localScale=scale;
            if(soundControl)soundControl.transform.localScale=scale;if(pausePanel)pausePanel.transform.localScale=scale;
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
            HudSet(hudScore,match.PlayerWins+" : "+match.OpponentWins);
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
            Add(skin.Hit("Sterowanie",hits["pauseHelp"]?["rect"],()=>OriginalGuide(()=>{})));
            Add(skin.Hit("Dźwięk",hits["pauseAudio"]?["rect"],()=>{ToggleSound();skin.Fill(audio,(string)(fightAudio&&fightAudio.Muted?pause["audioOff"]:pause["audioOn"])["file"]);}));
            Add(skin.Hit("Wybór zawodnika",hits["pauseSelection"]?["rect"],()=>{ShowSelection();ShowMenuPage(menuRoster);}));
            Add(skin.Hit("Wyjdź do menu",hits["pauseExit"]?["rect"],ShowSelection));
        }

        // Co klatkę: kiedy pokazać/schować HUD oryginału i odświeżyć wartości.
        void OriginalFightTick()
        {
            if(!FightSkin)return;
            var inFight=duel==null&&match!=null&&!loading&&selection&&!selection.activeSelf&&cinema?.Active!=true;
            if(hudPreview)inFight=true;
            if(inFight&&!skin.Visible)OriginalHud();
            else if(!inFight&&skin.Current=="hud"){skin.Hide();HudRelease();}
            var shown=skin.Current=="hud";
            HudStock(shown);
            if(!shown)return;
            HudPaint();
            if(match!=null)HudPause(match.Paused&&!resultApplied&&!applicationSuspended&&match.Phase!=MatchPhase.Complete&&!(trainingPanel&&trainingPanel.activeSelf)&&!replay.Active);
        }
    }
}
