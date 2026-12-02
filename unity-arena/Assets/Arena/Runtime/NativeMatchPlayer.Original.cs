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
            if(page==menuArena&&skin.Page("arena")!=null){OriginalArena();return true;}
            if(page==menuHub&&skin.Page("hub")!=null&&!hubLegacy){OriginalHub();return true;}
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
                skin.Hit("Załóż konto",hits["accountRegisterTab"]?["rect"],()=>{menuAudio?.Cue();OriginalRegister();});
                skin.Hit("Dźwięk",hits["menuSound"]?["rect"],()=>OriginalSound(page));
                SoundPatch(page);
            });
        }
        // 2b. Okno „Załóż konto” z oryginału: nick, hasło, powtórzenie, awatar męski / żeński.
        InputField registerNick,registerPassword,registerRepeat;
        void OriginalRegister()
        {
            var page=skin.Page("login")?["register"] as JObject;
            if(page==null||page["states"]==null){OpenAccount();AccountMode(true);return;}
            LeaveIntegrationPages();
            string State()=>(string)(page["states"][femaleAvatar?"female":"male"]??page["states"]["male"]);
            skin.Show("register",State(),()=>
            {
                var hits=page["hits"];var inputs=(JObject)page["inputs"];
                registerNick=skin.Field("Nick",(JObject)inputs["accountRegisterNick"]);
                registerPassword=skin.Field("Hasło",(JObject)inputs["accountRegisterPassword"]);
                registerRepeat=skin.Field("Powtórz hasło",(JObject)inputs["accountRegisterRepeat"]);
                registerRepeat.onSubmit.AddListener(_=>OriginalSignUp());
                originalMessage=page["error"]!=null?skin.Label("Komunikat",page["error"]["rect"],page["error"]["style"],TextAnchor.MiddleCenter):null;
                if(originalMessage)originalMessage.text="";originalError="";
                skin.Hit("Zamknij",hits?["accountRegisterClose"]?["rect"],()=>{menuAudio?.Cue();OriginalLogin();});
                skin.Hit("Męski",hits?["accountAvatarMale"]?["rect"],()=>{if(accountBusy)return;femaleAvatar=false;menuAudio?.Cue();skin.SetState(State(),.15f);});
                skin.Hit("Żeński",hits?["accountAvatarFemale"]?["rect"],()=>{if(accountBusy)return;femaleAvatar=true;menuAudio?.Cue();skin.SetState(State(),.15f);});
                skin.Hit("Załóż konto",hits?["accountRegisterSubmit"]?["rect"],OriginalSignUp);
            },false);
        }
        void OriginalSignUp()
        {
            if(accountBusy||registerNick==null)return;
            AccountMode(true);accountName.SetTextWithoutNotify(registerNick.text);accountPassword.SetTextWithoutNotify(registerPassword.text);accountRepeat.SetTextWithoutNotify(registerRepeat.text);
            originalError="";originalLoginPending=true;SubmitAccount();
            if(!accountBusy){originalLoginPending=false;originalError=accountMessage.text;}
            else{registerPassword.SetTextWithoutNotify("");registerRepeat.SetTextWithoutNotify("");}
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
            if(loading)return;
            switch(skin.Current)
            {
                case "fightFilm":cinema.Skip();break;
                case "hud":TogglePause();break;
                case "result":ShowSelection();ShowMenuPage(menuRoster);break;
                case "campaign":ShowSelection();ShowMenuPage(menuRoster);break;
                case "hub":OriginalModes();break;
                case "survival":OriginalHub();break;
                case "login":OriginalTitle();break;
                case "register":OriginalLogin();break;
                case "modes":OriginalTitle();break;
                case "film":cinema.Skip();break;
                case "roster":if(rosterSide=="opponent"&&!RosterAutomatic)RosterRole("player");else BackFromRoster();break;
                case "arena":ArenaBack();break;
                default:if(skin.Current!=null&&skin.Current.StartsWith("settings:"))OriginalModes();break;
            }
        }
        // Z menu integracyjnego z powrotem do oryginału (zawodnicy -> ustawienia trybu, reszta -> wybór trybu).
        void BackFromRoster()
        {
            if(!OriginalReady){ShowMenuPage(menuTitle);return;}
            if(Modes[modeIndex]=="survival"&&skin.Page("survival")!=null){OriginalSurvival();return;}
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
            var autoTabs=RosterAutomatic?skin.Page("campaign")?["rosterTabs"]:null;
            skin.Patch("tabs",autoTabs!=null?autoTabs[RosterPlayer]:page["tabs"][role]?[RosterPlayer]?[opponentIndex]);
            skin.Patch("count",page["counts"][current]);skin.Patch("dots",page["dots"][current]);
            skin.Patch("chip",page["chip"]["blank"]);
            skin.Patch("sound",fightAudio&&fightAudio.Muted?page["soundOff"]:null);
            if(rosterChipName){rosterChipName.text=online?.Authenticated==true&&!string.IsNullOrEmpty(online.Name)?online.Name:!string.IsNullOrEmpty(progress?.Name)?progress.Name:"GRACZ";rosterChipName.transform.SetAsLastSibling();}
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
            menuAudio?.Cue(true);RosterPaint(0);
            if(CampaignSkin){CampaignEnter();return;}
            ShowMenuPage(menuArena);
        }

        // 8. Wybór areny jak w oryginale: pętla wideo areny na całym ekranie, lista, kategorie,
        // przesunięcie palcem zmienia arenę, WALCZ trzeba przytrzymać pół sekundy.
        string arenaCategory="all";
        bool arenaChosen;
        UnityEngine.Video.VideoPlayer arenaLoop;
        RectTransform arenaList;
        readonly Dictionary<string,RawImage> arenaRows=new Dictionary<string,RawImage>();
        string ArenaId=>mediaCatalog.Arenas[arenaIndex].id;
        string[] ArenaVisible(JObject page)=>((JArray)page["categories"][arenaCategory]["ids"]).Values<string>().Where(id=>Array.FindIndex(mediaCatalog.Arenas,a=>a.id==id)>=0).ToArray();
        void OriginalArena()
        {
            var page=skin.Page("arena");if(!OriginalReady||page==null||mediaCatalog==null)return;
            LeaveIntegrationPages();arenaCategory="all";
            // Jak w oryginale: na start pierwsza arena z listy; potem ostatnio wybrana.
            if(!arenaChosen||page["rows"][ArenaId]==null){arenaChosen=true;arenaIndex=Mathf.Max(0,Array.FindIndex(mediaCatalog.Arenas,a=>a.id==(string)page["arenas"][0]["id"]));RefreshSelection();}
            skin.Release(new HashSet<string>());
            skin.Show("arena",null,()=>
            {
                var hits=page["hits"];
                var whole=skin.Hit("Przesuń, aby zmienić arenę",new JArray(0,0,skin.Size.x,skin.Size.y),null);
                if(whole){whole.SwipeCss=page["swipePx"]!=null?(float)page["swipePx"]:45;whole.Swiped=ArenaAdvance;}
                skin.Patch("chrome",page["chrome"]);
                skin.Hit("Wstecz",hits["back"],ArenaBack);
                foreach(var category in ((JObject)hits["categories"]).Properties()){var id=category.Name;skin.Hit("Kategoria "+id,category.Value,()=>ArenaFilter(id));}
                var confirm=skin.Hit("WALCZ",hits["confirm"],null);
                if(confirm)
                {
                    confirm.HoldSeconds=(page["holdMs"]!=null?(float)page["holdMs"]:500)/1000f;
                    confirm.Holding=p=>{var frames=(JArray)page["hold"];skin.Patch("hold",frames[Mathf.Clamp(Mathf.RoundToInt(p*(frames.Count-1)),0,frames.Count-1)]);};
                    confirm.Held=ArenaFight;
                }
                ArenaList(page);ArenaReveal();ArenaPaint(0);ArenaMedia();
            });
        }
        void ArenaList(JObject page)
        {
            if(arenaList)Destroy(arenaList.parent.gameObject);arenaRows.Clear();
            var ids=ArenaVisible(page);var row=(float)page["rowHeight"];var strip=page["strip"];var width=(float)strip[2];
            var padding=Mathf.Max(0,(float)page["stripContent"]-(((JArray)page["arenas"]).Count+1)*row);
            arenaList=skin.Scroll("Areny",strip,(ids.Length+1)*row+padding,page["stripFade"]!=null?(float)page["stripFade"]:22);
            skin.ImageIn(arenaList,(string)page["rows"]["random"]["file"],new Rect(0,0,width,row));
            skin.HitIn(arenaList,"Losowa arena",new Rect(0,0,width,row),ArenaRandom);
            for(var i=0;i<ids.Length;i++)
            {
                var id=ids[i];var box=new Rect(0,(i+1)*row,width,row);
                arenaRows[id]=skin.ImageIn(arenaList,(string)page["rows"][id][id==ArenaId?"on":"idle"]["file"],box);
                skin.HitIn(arenaList,id,box,()=>{if(id!=ArenaId)ArenaSelect(id,false);});
            }
        }
        void ArenaPaint(float fade)
        {
            var page=skin.Page("arena");if(page==null||skin.Current!="arena")return;
            skin.Patch("categories",page["categories"][arenaCategory]["header"]);
            skin.Patch("hero",page["hero"][ArenaId],fade);
            skin.Patch("hold",page["hold"][0]);
            foreach(var row in arenaRows)skin.Fill(row.Value,(string)page["rows"][row.Key][row.Key==ArenaId?"on":"idle"]["file"]);
        }
        void ArenaMedia()
        {
            var arena=mediaCatalog.Arenas[arenaIndex];StopArenaLoop();
            skin.SetPoster(string.IsNullOrEmpty(arena.poster)?null:ArenaMediaCatalog.Url(arena.poster));
            if(string.IsNullOrEmpty(arena.video))return;
            var host=new GameObject("Arena preview loop");host.transform.SetParent(transform,false);
            arenaLoop=host.AddComponent<UnityEngine.Video.VideoPlayer>();arenaLoop.playOnAwake=false;arenaLoop.isLooping=true;arenaLoop.waitForFirstFrame=true;
            arenaLoop.renderMode=UnityEngine.Video.VideoRenderMode.APIOnly;arenaLoop.audioOutputMode=UnityEngine.Video.VideoAudioOutputMode.None;
            arenaLoop.source=UnityEngine.Video.VideoSource.Url;arenaLoop.url=ArenaMediaCatalog.Url(arena.video);
            arenaLoop.errorReceived+=(player,reason)=>Debug.LogWarning("Arena preview video: "+reason);
            arenaLoop.prepareCompleted+=player=>{if(player==arenaLoop&&!applicationSuspended)player.Play();};
            try{arenaLoop.Prepare();}catch(Exception e){Debug.LogWarning("Arena preview video: "+e.GetType().Name);}
        }
        void StopArenaLoop(){if(!arenaLoop)return;var old=arenaLoop;arenaLoop=null;old.Stop();Destroy(old.gameObject);}
        void ArenaSelect(string id,bool reveal)
        {
            var index=Array.FindIndex(mediaCatalog.Arenas,a=>a.id==id);if(index<0)return;
            arenaIndex=index;menuAudio?.Cue();RefreshSelection();ArenaPaint(.15f);ArenaMedia();
            if(reveal)ArenaReveal();
        }
        void ArenaReveal()
        {
            if(!arenaList)return;
            var page=skin.Page("arena");var ids=ArenaVisible(page);var row=(float)page["rowHeight"];var view=(float)page["strip"][3];
            var top=(Array.IndexOf(ids,ArenaId)+1)*row;var y=arenaList.anchoredPosition.y;
            if(top<y)y=top;else if(top+row>y+view)y=top+row-view;
            arenaList.anchoredPosition=new Vector2(0,Mathf.Clamp(y,0,Mathf.Max(0,arenaList.sizeDelta.y-view)));
        }
        void ArenaAdvance(int direction)
        {
            var ids=ArenaVisible(skin.Page("arena"));if(ids.Length==0)return;
            var index=Array.IndexOf(ids,ArenaId);ArenaSelect(ids[((index+direction)%ids.Length+ids.Length)%ids.Length],true);
        }
        void ArenaRandom()
        {
            var ids=ArenaVisible(skin.Page("arena")).Where(id=>id!=ArenaId).ToArray();if(ids.Length==0)return;
            ArenaSelect(ids[random.Next(ids.Length)],true);
        }
        void ArenaFilter(string category)
        {
            var page=skin.Page("arena");if(page["categories"][category]==null)return;
            arenaCategory=category;menuAudio?.Cue();var ids=ArenaVisible(page);
            if(ids.Length>0&&Array.IndexOf(ids,ArenaId)<0){arenaIndex=Array.FindIndex(mediaCatalog.Arenas,a=>a.id==ids[0]);RefreshSelection();ArenaMedia();}
            ArenaList(page);ArenaPaint(.15f);
        }
        void ArenaBack(){StopArenaLoop();ShowMenuPage(Modes[modeIndex]=="survival"?menuSetup:menuRoster);}
        void ArenaFight()
        {
            if(loading)return;menuAudio?.Cue(true);
            foreach(var p in menuPages)p.SetActive(false);
            // Z ekranem walki oryginału arena zostaje na ekranie do końca wczytywania (potem film zawodnika).
            if(FightSkin)skin.Freeze();else{StopArenaLoop();skin.Hide();}
            BeginSession();
            if(!loading&&match==null&&skin.Current=="arena")OriginalArena();
        }

        void OriginalTick()
        {
            if(skin==null)return;
            OriginalFightTick();
            if(hudButtons.Count>0&&skin.Current!="hud")HudRelease();
            if(arenaLoop&&!skin.Visible)StopArenaLoop();
            // Gdy widać ekran oryginału, menu integracyjne pod spodem nie może przejmować dotyku.
            // Wyjątek: HUD walki jest nakładką, a panele wyniku/treningu pod nim muszą działać.
            if(canvas){var cover=skin.Visible&&!skin.OverScene;var ray=canvas.GetComponent<GraphicRaycaster>();if(ray&&ray.enabled==cover)ray.enabled=!cover;}
            if(!skin.Visible)return;
            if(skin.Current=="film"||skin.Current=="fightFilm")skin.SetVideo(cinema&&cinema.Active&&cinemaFrame&&cinemaFrame.enabled?cinemaFrame.texture:null);
            if(skin.Current=="arena")skin.SetVideo(arenaLoop&&arenaLoop.isPlaying&&arenaLoop.frame>0&&arenaLoop.texture?arenaLoop.texture:null);
            else if(arenaLoop&&skin.Current!=null)StopArenaLoop();
            if((skin.Current=="login"||skin.Current=="register")&&originalMessage)
            {
                if(originalLoginPending&&!accountBusy){originalLoginPending=false;if(online?.Authenticated==true){originalError="";OriginalFilm();}else originalError=accountMessage.text;}
                originalMessage.text=accountBusy?accountMessage.text:originalError;
            }
            if(Input.GetKeyDown(KeyCode.Escape))OriginalBack();
        }
    }
}
