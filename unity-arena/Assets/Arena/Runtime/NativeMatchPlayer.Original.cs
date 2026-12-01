using System;
using System.Collections.Generic;
using System.Linq;
using Braxhorn.Arena.Domain;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Braxhorn.Arena
{
    // Ekrany 1:1 z oryginalnej gry v271 (tytuł, logowanie, film, prawa autorskie, wybór trybu, ustawienia trybu).
    // Jedyna zmiana względem oryginału zlecona przez właściciela: brak trybu przygodowego.
    // Ekrany, których skórka jeszcze nie ma, nadal korzystają z menu integracyjnego.
    public sealed partial class NativeMatchPlayer
    {
        OriginalSkin skin;
        RawImage cinemaFrame;
        GameObject[] cinemaButtons=new GameObject[0];
        int modeCursor;
        string settingsMode="fightMode";
        InputField originalNick,originalPassword;
        Text originalMessage;
        bool originalLoginPending;
        string originalError="";
        static readonly Dictionary<string,string> OriginalModeIds=new Dictionary<string,string>{{"fightMode","fight"},{"arcadeMode","arcade"},{"tournamentMode","tournament"},{"mode-training","training"}};
        static readonly string[] OriginalLevels={"mode-easy","mode-normal","mode-hard"};
        // Ćwiczenia z ekranu TRENING oryginału -> zachowanie rywala w treningu Unity.
        static readonly Dictionary<string,TrainingBehavior> OriginalDrills=new Dictionary<string,TrainingBehavior>{{"training-move",TrainingBehavior.Move},{"training-block",TrainingBehavior.Block},{"training-spar",TrainingBehavior.Spar}};
        string originalDrill="training-move";

        bool OriginalReady=>skin!=null&&skin.Ready;

        void StartOriginalInterface()
        {
            skin=gameObject.AddComponent<OriginalSkin>();
            skin.Tick+=OriginalTick;
            skin.Initialize(font,ok=>{if(ok&&menuCurrent==menuTitle&&!loading&&match==null)OriginalTitle();});
        }

        // Przekierowanie stron menu integracyjnego na ekrany oryginału.
        bool OriginalRedirect(GameObject page)
        {
            if(!OriginalReady)return false;
            if(page==menuTitle){OriginalTitle();return true;}
            if(page==menuModes){OriginalModes();return true;}
            if(page==menuRoster&&skin.Page("roster")!=null){OriginalRoster();return true;}
            return false;
        }
        void LeaveIntegrationPages()
        {
            foreach(var p in menuPages)p.SetActive(false);menuCurrent=menuTitle;
            if(selection&&!selection.activeSelf)selection.SetActive(true);RefreshMenuAudio();
        }

        void SoundPatch(JObject page){skin.SetPatch(fightAudio&&fightAudio.Muted?page?["soundOff"]:null);}
        void OriginalSound(JObject page){ToggleSound();SoundPatch(page);}

        // 1. Ekran tytułowy
        void OriginalTitle()
        {
            if(!OriginalReady)return;LeaveIntegrationPages();
            var page=skin.Page("title");
            skin.Show("title",(string)page["background"],()=>
            {
                var hits=page["hits"];
                skin.Hit("ROZPOCZNIJ",hits["go"]?["rect"],OriginalStart);
                skin.Hit("Dźwięk",hits["menuSound"]?["rect"],()=>OriginalSound(page));
                SoundPatch(page);
            });
            skin.Preload(new[]{(string)skin.Page("login")?["background"],(string)skin.Page("copyright")?["background"]});
        }
        void OriginalStart()
        {
            menuAudio?.Cue(true);
            if(online?.Authenticated==true)OriginalFilm();else OriginalLogin();
        }

        // 2. Logowanie (konto jak w oryginale; rejestracja na razie w menu integracyjnym)
        void OriginalLogin()
        {
            if(!OriginalReady)return;LeaveIntegrationPages();
            var page=skin.Page("login");
            skin.Show("login",(string)(page["backgroundWithPlaceholders"]??page["background"]),()=>
            {
                var hits=page["hits"];var inputs=(JObject)page["inputs"];
                originalNick=skin.Field("Nick",(JObject)inputs["accountNick"]);
                originalPassword=skin.Field("Hasło",(JObject)inputs["accountPassword"]);
                originalPassword.onSubmit.AddListener(_=>OriginalSignIn());
                originalMessage=skin.Label("Komunikat",page["error"]["rect"],page["error"]["style"],TextAnchor.MiddleCenter);originalMessage.text="";
                skin.Hit("Zaloguj się",hits["accountSubmit"]?["rect"],OriginalSignIn);
                skin.Hit("Graj jako gość",hits["accountGuest"]?["rect"],()=>{menuAudio?.Cue(true);OriginalFilm();});
                skin.Hit("Załóż konto",hits["accountRegisterTab"]?["rect"],()=>{OpenAccount();AccountMode(true);});
                skin.Hit("Dźwięk",hits["menuSound"]?["rect"],()=>OriginalSound(page));
                SoundPatch(page);
            });
        }
        void OriginalSignIn()
        {
            if(accountBusy||originalNick==null)return;
            AccountMode(false);accountName.SetTextWithoutNotify(originalNick.text);accountPassword.SetTextWithoutNotify(originalPassword.text);
            originalPassword.SetTextWithoutNotify("");originalError="";originalLoginPending=true;SubmitAccount();
            if(!accountBusy){originalLoginPending=false;originalError=accountMessage.text;}
        }

        // 3. Film startowy (pełny ekran, object-fit: cover) i 4. prawa autorskie przez 4 s
        void OriginalFilm()
        {
            if(!OriginalReady||loading)return;
            var page=skin.Page("film");
            if(cinema.Active)cinema.Stop();
            foreach(var b in cinemaButtons)if(b)b.transform.localScale=Vector3.zero;
            skin.ShowFilm("film",()=>
            {
                skin.Overlay("Pomiń film",page?["skip"]);
                skin.Hit("Pomiń film",page?["hits"]?["startFilmSkip"]?["rect"],()=>cinema.Skip());
            });
            PlayCinema("start",false,OriginalCopyright);
        }
        void OriginalCopyright()
        {
            foreach(var b in cinemaButtons)if(b)b.transform.localScale=Vector3.one;
            skin.SetVideo(null);
            var page=skin.Page("film");var copyright=skin.Page("copyright");
            var seconds=(page?["noticeMs"]!=null?(float)page["noticeMs"]:4000)/1000f;
            skin.Show("copyright",(string)copyright?["background"],()=>skin.After(seconds,OriginalModes));
            skin.Preload(new[]{ModeState()});
        }

        // 5. Wybór trybu: karuzela 8 kart (bez Drogi Wojownika)
        string[] ModeOrder=>((JArray)skin.Page("modes")["order"]).Values<string>().ToArray();
        string ModeState()=>(string)((JArray)skin.Page("modes")["states"])[modeCursor];
        void OriginalModes()
        {
            if(!OriginalReady)return;LeaveIntegrationPages();
            var page=skin.Page("modes");var order=ModeOrder;modeCursor=(modeCursor%order.Length+order.Length)%order.Length;
            skin.Show("modes",ModeState(),()=>
            {
                var hits=page["hits"];var slots=page["slots"];
                skin.Hit("Wstecz",hits["setupBack"]?["rect"],OriginalTitle);
                skin.Hit("Poprzedni tryb",hits["modePrevious"]?["rect"],()=>ModeStep(-1));
                skin.Hit("Następny tryb",hits["modeFollowing"]?["rect"],()=>ModeStep(1));
                skin.Hit("GRAJ",hits["modePlay"]?["rect"],()=>OriginalLaunch(ModeOrder[modeCursor]));
                foreach(var (slot,step) in new[]{("left",-1),("right",1),("center",0)})
                {
                    var s=step;var hit=skin.Hit("Karta "+slot,slots[slot],()=>{if(s==0)OriginalLaunch(ModeOrder[modeCursor]);else ModeStep(s);});
                    if(hit)hit.Swiped=ModeStep;
                }
                skin.Hit("Dźwięk",hits["menuSound"]?["rect"],()=>OriginalSound(page));
                SoundPatch(page);
            });
            PreloadModes();
        }
        void ModeStep(int step)
        {
            var page=skin.Page("modes");var order=ModeOrder;
            modeCursor=((modeCursor+step)%order.Length+order.Length)%order.Length;menuAudio?.Cue();
            var ms=page["transitionMs"]!=null?(float)page["transitionMs"]:320;
            skin.SetState(ModeState(),ms/1000f);PreloadModes();
        }
        void PreloadModes()
        {
            var states=((JArray)skin.Page("modes")["states"]).Values<string>().ToArray();var n=states.Length;
            var keep=new HashSet<string>{states[modeCursor],states[(modeCursor+1)%n],states[(modeCursor+n-1)%n]};
            skin.Release(keep);skin.Preload(keep);
        }
        void OriginalLaunch(string id)
        {
            menuAudio?.Cue(true);spectatorRequested=false;
            if(OriginalModeIds.ContainsKey(id)){OriginalSettings(id);return;}
            switch(id)
            {
                case "shopMode":OpenShop();break;
                case "hubMode":ShowMenuPage(menuHub);break;
                case "multiplayerMode":OpenDuel();break;
                case "onlineTournamentMode":OpenTournaments(null);break;
                default:Debug.LogWarning("Unknown original mode "+id);break;
            }
        }

        // 6. Ustawienia trybu (poziom trudności / ćwiczenie)
        void OriginalSettings(string id)
        {
            if(!OriginalReady)return;LeaveIntegrationPages();
            settingsMode=id;modeIndex=Array.IndexOf(Modes,OriginalModeIds[id]);
            var page=skin.Page("settings:"+id);if(page==null){ShowMenuPage(menuRoster);return;}
            skin.Release(new HashSet<string>());
            skin.Show("settings:"+id,SettingsState(page),()=>
            {
                var hits=page["hits"];
                skin.Hit("Wstecz",hits["closeModeSettings"]?["rect"],OriginalModes);
                foreach(var level in OriginalLevels)
                {
                    var value=Array.IndexOf(OriginalLevels,level);
                    skin.Hit(level,hits[level]?["rect"],()=>{difficulty=value;menuAudio?.Cue();skin.SetState(SettingsState(page),.32f);RefreshSelection();});
                }
                foreach(var drill in OriginalDrills)
                {
                    var key=drill.Key;var behavior=drill.Value;
                    skin.Hit(key,hits[key]?["rect"],()=>{originalDrill=key;trainingMode=Array.IndexOf(TrainingModes,behavior);menuAudio?.Cue();skin.SetState(SettingsState(page),.32f);});
                }
                skin.Hit("Podgląd",hits["spectatorMode"]?["rect"],()=>{spectatorRequested=true;menuAudio?.Cue(true);ShowMenuPage(menuRoster);});
                skin.Hit("Wybierz zawodnika",hits["setupNext"]?["rect"],()=>{spectatorRequested=false;menuAudio?.Cue(true);ShowMenuPage(menuRoster);});
                skin.Preload(new[]{(string)skin.Page("roster")?["roles"]?["player"]?["background"]});
                skin.Hit("Dźwięk",hits["menuSound"]?["rect"],()=>OriginalSound(page));
                SoundPatch(page);
            });
        }
        string SettingsState(JObject page)
        {
            var states=(JObject)page["states"];
            var level=OriginalLevels[Mathf.Clamp(difficulty,0,2)];
            return (string)(states[level]??states[originalDrill]??states["only"]??states.Properties().First().Value);
        }
        void OriginalBack()
        {
            switch(skin.Current)
            {
                case "login":OriginalTitle();break;
                case "modes":OriginalTitle();break;
                case "film":cinema.Skip();break;
                case "roster":if(rosterSide=="opponent"&&!RosterAutomatic)RosterRole("player");else BackFromRoster();break;
                default:if(skin.Current!=null&&skin.Current.StartsWith("settings:"))OriginalModes();break;
            }
        }
        // Z menu integracyjnego z powrotem do oryginału (zawodnicy -> ustawienia trybu, reszta -> wybór trybu).
        void BackFromRoster()
        {
            if(!OriginalReady){ShowMenuPage(menuTitle);return;}
            if(OriginalModeIds.ContainsKey(settingsMode)&&Modes[modeIndex]==OriginalModeIds[settingsMode])OriginalSettings(settingsMode);else OriginalModes();
        }

        // 7. Wybór zawodnika jak w oryginale: przeglądanie nie zatwierdza; dotknięcie karty na środku
        // (lub sąsiedniej) wybiera Ciebie, potem rywala; karty z brzegu tylko przewijają.
        string rosterSide="player";
        Text rosterChipName,rosterChipYou;
        bool RosterAutomatic=>Modes[modeIndex]=="arcade"||Modes[modeIndex]=="tournament"||Modes[modeIndex]=="survival";
        int RosterPlayer=>Mathf.Max(0,Array.IndexOf(Roster,Base(Variants[variantIndex])));
        int RosterCurrent=>rosterSide=="player"?RosterPlayer:opponentIndex;
        void OriginalRoster()
        {
            var page=skin.Page("roster");if(!OriginalReady||page==null)return;
            LeaveIntegrationPages();menuCurrent=menuRoster;RefreshMenuAudio();rosterSide="player";
            skin.Release(new HashSet<string>());
            skin.Show("roster",(string)page["roles"]["player"]["background"],()=>
            {
                var hits=page["roles"]["player"]["hits"];
                skin.Hit("Wstecz",hits["rosterBack"]?["rect"],BackFromRoster);
                skin.Hit("01 TY",hits["rosterPlayer"]?["rect"],()=>RosterRole("player"));
                skin.Hit("02 RYWAL",hits["rosterOpponent"]?["rect"],()=>RosterRole("opponent"));
                foreach(var off in new[]{-2,-1,0,1,2})
                {
                    var o=off;var hit=skin.Hit("Karta "+off,page["slots"][off.ToString()],()=>RosterTap(o));
                    if(hit)hit.Swiped=RosterStep;
                }
                skin.Hit("Dźwięk",page["soundRect"],()=>{ToggleSound();RosterPaint(0);});
                var chip=page["chip"];
                rosterChipName=skin.Label("Gracz",chip["name"]["rect"],chip["name"]["style"],TextAnchor.MiddleLeft);
                rosterChipYou=skin.Label("TY",chip["you"]["rect"],chip["you"]["style"],TextAnchor.MiddleLeft);
                RosterPaint(0);
            });
        }
        void RosterPaint(float fade)
        {
            var page=skin.Page("roster");if(page==null||skin.Current!="roster")return;
            var role=rosterSide;var current=RosterCurrent;var cards=page["cards"][role];
            foreach(var off in new[]{-2,-1,0,1,2})skin.Patch("card"+off,cards[off.ToString()]?[(current+off+8)%8],fade);
            skin.Patch("tabs",page["tabs"][role]?[RosterPlayer]?[opponentIndex]);
            skin.Patch("count",page["counts"][current]);skin.Patch("dots",page["dots"][current]);
            skin.Patch("chip",page["chip"]["blank"]);
            skin.Patch("sound",fightAudio&&fightAudio.Muted?page["soundOff"]:null);
            if(rosterChipName){rosterChipName.text=online?.Authenticated==true&&!string.IsNullOrEmpty(online.Name)?online.Name:"GRACZ";rosterChipName.transform.SetAsLastSibling();}
            if(rosterChipYou){rosterChipYou.text="TY";rosterChipYou.transform.SetAsLastSibling();}
        }
        void RosterChoose(int fighter)
        {
            if(rosterSide=="player"){var v=Array.IndexOf(Variants,Roster[fighter]);if(v>=0)variantIndex=v;}else opponentIndex=fighter;
            menuAudio?.Cue();RefreshSelection();
        }
        void RosterStep(int direction){RosterChoose((RosterCurrent+direction+8)%8);RosterPaint(.25f);}
        void RosterRole(string role)
        {
            if(role=="opponent"&&RosterAutomatic||role==rosterSide)return;
            rosterSide=role;skin.SetState((string)skin.Page("roster")["roles"][role]["background"],.2f);RosterPaint(.2f);
        }
        void RosterTap(int offset)
        {
            RosterChoose((RosterCurrent+offset+8)%8);
            if(Mathf.Abs(offset)==2){RosterPaint(.25f);return;}
            if(rosterSide=="player"&&!RosterAutomatic){menuAudio?.Cue(true);RosterRole("opponent");if(offset!=0)RosterPaint(.25f);return;}
            menuAudio?.Cue(true);RosterPaint(0);ShowMenuPage(menuArena);
        }

        void OriginalTick()
        {
            if(skin==null)return;
            // Gdy widać ekran oryginału, menu integracyjne pod spodem nie może przejmować dotyku.
            if(canvas){var ray=canvas.GetComponent<GraphicRaycaster>();if(ray&&ray.enabled==skin.Visible)ray.enabled=!skin.Visible;}
            if(!skin.Visible)return;
            if(skin.Current=="film")skin.SetVideo(cinema&&cinema.Active&&cinemaFrame&&cinemaFrame.enabled?cinemaFrame.texture:null);
            if(skin.Current=="login"&&originalMessage)
            {
                if(originalLoginPending&&!accountBusy){originalLoginPending=false;if(online?.Authenticated==true){originalError="";OriginalFilm();}else originalError=accountMessage.text;}
                originalMessage.text=accountBusy?accountMessage.text:originalError;
            }
            if(Input.GetKeyDown(KeyCode.Escape))OriginalBack();
        }
    }
}
