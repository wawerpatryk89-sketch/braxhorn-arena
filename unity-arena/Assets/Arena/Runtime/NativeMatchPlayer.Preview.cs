using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Braxhorn.Arena
{
    // Podgląd w CI (bez telefonu): gracz Linux uruchomiony z "-arena-ui-preview <katalog>"
    // przechodzi ekrany oryginału i zapisuje zrzuty do porównania z grą właściciela.
    // W zwykłej grze nic się tu nie uruchamia.
    public sealed partial class NativeMatchPlayer
    {
        sealed class PreviewHost : MonoBehaviour {}
        string previewDirectory;

        void StartPreviewIfRequested()
        {
            var args=Environment.GetCommandLineArgs();
            var fight=false;
            for(var i=0;i<args.Length-1;i++)if(args[i]=="-arena-ui-preview")previewDirectory=args[i+1];else if(args[i]=="-arena-fight-preview"){previewDirectory=args[i+1];fight=true;}
            if(previewDirectory==null)return;
            if(fight)
            {
                Directory.CreateDirectory(previewDirectory);Application.runInBackground=true;QualitySettings.vSyncCount=0;Application.targetFrameRate=30;
                Debug.Log("ARENA_FIGHT_PREVIEW start "+Screen.width+"x"+Screen.height+" error="+error);
                new GameObject("Fight preview").AddComponent<PreviewHost>().StartCoroutine(FightPreviewRun());return;
            }
            Directory.CreateDirectory(previewDirectory);
            Application.runInBackground=true;QualitySettings.vSyncCount=0;Application.targetFrameRate=30;
            Debug.Log("ARENA_UI_PREVIEW start "+Screen.width+"x"+Screen.height+" gamma="+(skin&&skin.GammaExact)+" error="+error);
            new GameObject("UI preview").AddComponent<PreviewHost>().StartCoroutine(PreviewRun());
        }
        // > 0: walka w podglądzie idzie stałym krokiem (ms na klatkę), żeby klatki filmu dało się złożyć w prawdziwym tempie.
        double previewStepMs;
        IEnumerator PreviewShot(string name)
        {
            yield return new WaitForEndOfFrame();
            // Bez modułu ScreenCapture: odczyt bufora ekranu po narysowaniu całej klatki (z interfejsem).
            var texture=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            texture.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0,false);texture.Apply(false);
            File.WriteAllBytes(Path.Combine(previewDirectory,name+(name.StartsWith("fx-")?".jpg":".png")),name.StartsWith("fx-")?texture.EncodeToJPG(88):texture.EncodeToPNG());Destroy(texture);
            Debug.Log("ARENA_UI_PREVIEW "+name+" "+Screen.width+"x"+Screen.height+" screen="+(skin?skin.Current:"-"));
        }
        IEnumerator PreviewWait(float seconds){for(var t=0f;t<seconds;t+=Time.unscaledDeltaTime)yield return null;}
        IEnumerator PreviewRun()
        {
            for(var t=0f;t<40&&(skin==null||!skin.Ready||skin.Current!="title");t+=Time.unscaledDeltaTime)yield return null;
            Debug.Log("ARENA_UI_PREVIEW ready="+(skin&&skin.Ready)+" screen="+(skin?skin.Current:"-")+" gamma="+(skin&&skin.GammaExact));
            yield return PreviewWait(2);yield return PreviewShot("01-tytul");
            OriginalStart();yield return PreviewWait(2);yield return PreviewShot("02-logowanie");
            if(originalNick){originalNick.text="GRACZ";originalPassword.text="haslo123";}
            yield return PreviewWait(.5f);yield return PreviewShot("03-logowanie-wpisane");
            OriginalFilm();yield return PreviewWait(3);yield return PreviewShot("04-film");
            if(cinema.Active)cinema.Skip();yield return PreviewWait(1.2f);yield return PreviewShot("05-prawa-autorskie");
            for(var t=0f;t<10&&skin.Current!="modes";t+=Time.unscaledDeltaTime)yield return null;
            yield return PreviewWait(1.5f);
            var count=ModeOrder.Length;
            for(var i=0;i<count;i++){yield return PreviewShot("06-tryb-"+(i+1).ToString("D2"));ModeStep(1);yield return PreviewWait(1);}
            OriginalLaunch("fightMode");yield return PreviewWait(1.5f);yield return PreviewShot("07-walka-sredni");
            difficulty=2;skin.SetState(SettingsState(skin.Page("settings:fightMode")),.32f);yield return PreviewWait(1);yield return PreviewShot("08-walka-trudny");
            ToggleSound();SoundPatch(skin.Page("settings:fightMode"));yield return PreviewWait(.6f);yield return PreviewShot("09-dzwiek-wylaczony");ToggleSound();
            OriginalSettings("mode-training");yield return PreviewWait(1.5f);yield return PreviewShot("10-trening");
            OriginalSettings("fightMode");yield return PreviewWait(1.2f);
            ShowMenuPage(menuRoster);yield return PreviewWait(2f);yield return PreviewShot("11-zawodnicy-ty");
            RosterStep(1);yield return PreviewWait(1f);yield return PreviewShot("12-zawodnicy-przewiniete");
            RosterTap(0);yield return PreviewWait(1f);yield return PreviewShot("13-zawodnicy-rywal");
            RosterStep(2);yield return PreviewWait(1f);yield return PreviewShot("14-rywal-przewiniety");
            RosterTap(0);yield return PreviewWait(2.5f);yield return PreviewShot("15-arena");
            ArenaAdvance(1);yield return PreviewWait(1.5f);yield return PreviewShot("16-arena-nastepna");
            ArenaFilter("nature");yield return PreviewWait(1.5f);yield return PreviewShot("17-arena-natura");
            ArenaFilter("all");ArenaSelect("winter-station",true);yield return PreviewWait(1.5f);
            skin.Patch("hold",skin.Page("arena")?["hold"]?[6]);yield return PreviewWait(.5f);yield return PreviewShot("18-arena-koniec-listy-przytrzymanie");
            // Ekran walki bez prawdziwego meczu: układ HUD, przycisków i pauzy z przykładowymi wartościami.
            if(FightSkin)
            {
                hudPreview=true;OriginalHud();yield return PreviewWait(2f);
                HudSet(hudPlayerName,"BRAX · TY");HudSet(hudOpponentName,"NYXA · CPU");HudSet(hudClock,"54");HudSet(hudRound,"RUNDA 1/3");HudSet(hudScore,"0 : 0");HudSet(hudCombo,"COMBO 33% · 0/2");HudComboPlate();
                hudPlayerHp?.Set(.67f);hudOpponentHp?.Set(1f);hudEnergy?.Set(.33f);
                if(hudSpecial&&hudSpecial.Idle)hudSpecial.Idle.gameObject.SetActive(false);
                yield return PreviewWait(.5f);yield return PreviewShot("20-walka-hud");
                HudSet(hudClock,"07");HudSet(hudRound,"RUNDA 3/3");HudSet(hudScore,"1 : 1");HudSet(hudCombo,"COMBO GOTOWE · 1/2");HudComboPlate();hudPlayerHp?.Set(.2f);hudOpponentHp?.Set(.45f);hudEnergy?.Set(1f);
                if(hudSpecial&&hudSpecial.Idle){hudSpecial.Idle.gameObject.SetActive(true);if(hudSpecialCharging)hudSpecialCharging.gameObject.SetActive(false);}
                if(hudButtons.Count>5)hudButtons[5].GetComponent<OriginalPress>().Forced=true;
                yield return PreviewWait(.5f);yield return PreviewShot("21-walka-hud-combo-gotowe");
                HudPause(true);yield return PreviewWait(1f);yield return PreviewShot("22-walka-pauza");HudPause(false);
                HudCall("FIGHT");yield return PreviewWait(.3f);yield return PreviewShot("22a-walka-komunikat-fight");
                HudCall("BRAX");yield return PreviewWait(.3f);yield return PreviewShot("22b-walka-komunikat-zwyciezca");
                hudPreview=false;skin.Hide();HudRelease();yield return PreviewWait(.3f);
                OriginalGuide(()=>{});yield return PreviewWait(1.5f);yield return PreviewShot("23-sterowanie-dotyk");
                var guidePage=FightPlayerPage()?["guide"] as Newtonsoft.Json.Linq.JObject;
                if(guidePage!=null){GuideTab(guidePage,"moves");yield return PreviewWait(.8f);yield return PreviewShot("24-sterowanie-ciosy");GuideTab(guidePage,"keyboard");yield return PreviewWait(.8f);yield return PreviewShot("25-sterowanie-klawiatura");}
                OriginalGuide(()=>{},true);yield return PreviewWait(1.2f);yield return PreviewShot("25a-sterowanie-z-pauzy");
                var replayPreview=skin.Page("fight")?["replay"];
                if(replayPreview!=null){hudPreview=true;ReplayOverlay(replayPreview);yield return PreviewWait(.8f);yield return PreviewShot("25b-powtorka-nokautu");skin.Hide();hudPreview=false;yield return PreviewWait(.2f);}
                hudPreview=true;
                if(OriginalResultShow("BRAX","WYGRYWASZ","2 : 1","BRAX — NYXA",null)){yield return PreviewWait(1.5f);yield return PreviewShot("26-wynik-wygrana");}
                if(OriginalResultShow("NYXA","WYGRYWA PRZECIWNIK","0 : 2","BRAX — NYXA",null)){yield return PreviewWait(1.5f);yield return PreviewShot("27-wynik-przegrana");}
                if(OriginalResultShow(null,"WYRÓWNANA WALKA","1 : 1","BRAX — NYXA",null)){yield return PreviewWait(1.5f);yield return PreviewShot("28-wynik-remis");}
                if(OriginalResultShow("KROV","MISTRZ TURNIEJU","2 : 0","KROV — DANNY","bracket")){yield return PreviewWait(1.5f);yield return PreviewShot("29-wynik-turniej");}
                // plansze kampanii: turniej przed pierwszą walką i po wygranym ćwierćfinale, arcade po dwóch wygranych
                if(CampaignBoardReady("tournament"))
                {
                    var seed=new System.Random(7);var run=new Braxhorn.Arena.Domain.CampaignRun("tournament","BRAX",Roster,seed.NextDouble);run.Next();
                    CampaignBoard(run);yield return PreviewWait(1.5f);yield return PreviewShot("30-turniej-drabinka");
                    run.Result(Braxhorn.Arena.Domain.BoutOutcome.Win);CampaignBoard(run);yield return PreviewWait(1.5f);yield return PreviewShot("31-turniej-po-wygranej");
                    run.Result(Braxhorn.Arena.Domain.BoutOutcome.Loss);CampaignBoard(run);yield return PreviewWait(1.5f);yield return PreviewShot("32-turniej-koniec");
                }
                if(CampaignBoardReady("arcade"))
                {
                    var seed=new System.Random(7);var run=new Braxhorn.Arena.Domain.CampaignRun("arcade","BRAX",Roster,seed.NextDouble);
                    run.Result(Braxhorn.Arena.Domain.BoutOutcome.Win);run.Result(Braxhorn.Arena.Domain.BoutOutcome.Win);
                    CampaignBoard(run);yield return PreviewWait(1.5f);yield return PreviewShot("33-arcade-sciezka");
                    run.Result(Braxhorn.Arena.Domain.BoutOutcome.Loss);CampaignBoard(run);yield return PreviewWait(1.5f);yield return PreviewShot("34-arcade-przegrana");
                }
                if(CampaignBoardReady("survival"))
                {
                    var seed=new System.Random(5);survival=new Braxhorn.Arena.Domain.SurvivalRun("BRAX",seed.NextDouble,10);
                    survival.Result(Braxhorn.Arena.Domain.BoutOutcome.Win,47);
                    var kickers=skin.Page("fight")?["result"]?["survivalKickers"] as Newtonsoft.Json.Linq.JArray;
                    if(kickers!=null&&kickers.Count>1&&OriginalResultShow("BRAX",null,"1 : 0","BRAX — VEXA","survivalNext",kickers[1])){yield return PreviewWait(1.5f);yield return PreviewShot("35-survival-wynik");}
                    SurvivalBoard();yield return PreviewWait(1.5f);yield return PreviewShot("36-survival-plansza");
                    survival=null;
                }
                if(skin.Page("login")?["register"]!=null){OriginalRegister();yield return PreviewWait(1.5f);registerNick.text="Patryk";yield return PreviewWait(.5f);yield return PreviewShot("40-zaloz-konto");femaleAvatar=true;OriginalRegister();yield return PreviewWait(1.2f);yield return PreviewShot("41-zaloz-konto-awatar-zenski");femaleAvatar=false;}
                if(skin.Page("hub")!=null){OriginalHub();yield return PreviewWait(1.5f);yield return PreviewShot("37-wyzwania-i-rekordy");}
                if(skin.Page("survival")!=null){OriginalSurvival();yield return PreviewWait(1.5f);yield return PreviewShot("38-survival-ustawienia");difficulty=2;skin.SetState(SurvivalState(skin.Page("survival")),0);yield return PreviewWait(1f);yield return PreviewShot("39-survival-trudny");difficulty=1;modeIndex=0;}
                hudPreview=false;
                ShowMenuPage(menuArena);yield return PreviewWait(1.5f);
            }
            ArenaBack();yield return PreviewWait(1.5f);
            BackFromRoster();yield return PreviewWait(1.2f);yield return PreviewShot("19-powrot-do-ustawien");
            Debug.Log("ARENA_UI_PREVIEW_DONE");
            Application.Quit(0);
        }

        // ---- Podgląd WALKI w CI ("-arena-fight-preview <katalog>") ----
        // Każdy zawodnik w treningu przeciw stojącemu rywalowi: postawa, każdy cios w klatce trafienia, COMBO.
        // Do tego raport (czy cios trafił, obrażenia) i porównanie wyglądu przed / po kalibracji światła.
        Braxhorn.Arena.Domain.FightInput? fightPreviewInput;
        int previewHits,previewBlocks;double previewDamage;string previewRegions="";
        readonly System.Collections.Generic.List<string> previewReport=new System.Collections.Generic.List<string>();
        void FightPreviewEvent(Braxhorn.Arena.Domain.MatchEvent e)
        {
            if(e.Actor!=0)return;
            if(e.Kind=="hit"||e.Kind=="slam"){previewHits++;previewDamage+=e.Damage;previewRegions+=(previewRegions.Length>0?",":"")+e.Region;}
            else if(e.Kind=="block")previewBlocks++;
        }
        IEnumerator FightPreviewUntil(Func<bool> done,float seconds){for(var t=0f;t<seconds&&!done();t+=Time.unscaledDeltaTime)yield return null;}
        bool FightPreviewFree=>match!=null&&match.Phase==Braxhorn.Arena.Domain.MatchPhase.Fighting&&!match.Player.Locked&&match.Player.StunMs<=0&&match.Player.DownPhase==null&&match.Opponent.DownPhase==null&&match.Opponent.StunMs<=0;
        // Próba strojów (właściciel 2.12 19:38): te same modele i animacje, tylko przemalowana tekstura.
        // (nazwa, odcień akcentu 0-1, nasycenie akcentu ×, jasność akcentu ×, kolor materiału, siła, rozjaśnienie)
        // metal: złoto jako prawdziwy metal z połyskiem (mapa metal/gładkość), żeby wyglądało premium, a nie jak żółta farba
        static readonly (string name,float hue,float sat,float val,Color baseColour,float amount,float lift,float metal)[] PreviewKitList={
            // przebieg 15: złoto metal ,5 (przy ,95 w ciemnej arenie wyszło oliwkowe), odcień ,13 i mniej nasycony = złoto, nie żółć
            ("czerwono-zloty",.13f,.75f,1.25f,new Color(.78f,.06f,.08f),1,0,.5f),
            ("bialo-niebieski",.6f,1.1f,1,new Color(.92f,.92f,.94f),1,0,0),
            ("czarno-zloty",.13f,.75f,1.3f,new Color(0,0,0),0,0,.5f),
            ("granat-pomarancz",.07f,1.1f,1.1f,new Color(.1f,.17f,.55f),1,0,0)};
        // Zdjęcie stroju do akceptacji (właściciel 22:18: „najlepsza jakość, jaka może być”): zawodnik z bliska, bez interfejsu,
        // kamera walki renderowana 3000x4000 z MSAA i zmniejszona do 1500x2000 (wygładzone krawędzie, tekstura z pełną ostrością).
        IEnumerator PreviewStudioShot(string name,GameObject actor)
        {
            yield return new WaitForEndOfFrame();
            var cam=matchCamera;if(!cam||!actor)yield break;
            var skins=actor.GetComponentsInChildren<SkinnedMeshRenderer>();if(skins.Length==0)yield break;
            var b=skins[0].bounds;foreach(var r in skins)b.Encapsulate(r.bounds);
            const int W=1500,H=2000;
            var big=new RenderTexture(W*2,H*2,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};
            var small=new RenderTexture(W,H,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var pos=cam.transform.position;var size=cam.orthographicSize;var target=cam.targetTexture;
            cam.targetTexture=big;cam.orthographicSize=b.size.y*.56f;cam.transform.position=new Vector3(b.center.x,b.center.y,pos.z);cam.ResetAspect();cam.ResetProjectionMatrix();
            cam.Render();
            cam.targetTexture=target;cam.orthographicSize=size;cam.transform.position=pos;cam.ResetAspect();cam.ResetProjectionMatrix();
            Graphics.Blit(big,small);
            var previous=RenderTexture.active;RenderTexture.active=small;
            var tex=new Texture2D(W,H,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,W,H),0,0,false);tex.Apply(false);
            RenderTexture.active=previous;
            File.WriteAllBytes(Path.Combine(previewDirectory,name+".png"),tex.EncodeToPNG());
            Destroy(tex);big.Release();small.Release();Destroy(big);Destroy(small);
            Debug.Log("ARENA_KITS zdjecie "+name+" bounds="+b.size);
        }
        IEnumerator PreviewKits(string who)
        {
            var shader=Resources.Load<Shader>("ComboFx/KitRecolor");var actor=actors[0];
            if(!shader||!actor){Debug.Log("ARENA_KITS brak shadera albo zawodnika");yield break;}
            yield return PreviewStudioShot("00-stroj-zblizenie-"+who+"-0-oryginal",actor);
            var blit=new Material(shader);var renderers=actor.GetComponentsInChildren<Renderer>(true);
            var originals=new System.Collections.Generic.List<(Material mat,Texture tex,Texture metal,Texture2D mask)>();
            var masks=new System.Collections.Generic.Dictionary<Texture,Texture2D>();
            foreach(var r in renderers)foreach(var m in r.materials)if(m.HasProperty("_MainTex")&&m.mainTexture)
            {
                // maska wg siatki tego zawodnika (głowa/szyja/ogon wykluczone) - KitMask.cs
                if(!masks.TryGetValue(m.mainTexture,out var mask)){var t0=Time.realtimeSinceStartup;mask=r is SkinnedMeshRenderer sk?KitMask.Build(m.mainTexture,sk):null;masks[m.mainTexture]=mask;if(mask)File.WriteAllBytes(Path.Combine(previewDirectory,"00-maska-"+who+".png"),mask.EncodeToPNG());Debug.Log("ARENA_KITS maska "+(mask?"jest":"BRAK")+" "+((Time.realtimeSinceStartup-t0)*1000).ToString("0")+" ms");}
                originals.Add((m,m.mainTexture,m.HasProperty("_MetallicGlossMap")?m.GetTexture("_MetallicGlossMap"):null,mask));
            }
            var made=new System.Collections.Generic.List<RenderTexture>();
            foreach(var kit in PreviewKitList)
            {
                blit.SetFloat("_AccentHue",kit.hue);blit.SetFloat("_AccentSat",kit.sat);blit.SetFloat("_AccentVal",kit.val);
                var b=kit.baseColour;b.a=kit.amount;blit.SetColor("_Base",b);blit.SetFloat("_BaseLift",kit.lift);
                foreach(var (mat,tex,metal,mask) in originals)
                {
                    if(!mask)continue;blit.SetTexture("_Mask",mask);
                    var rt=new RenderTexture(tex.width,tex.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){useMipMap=true,autoGenerateMips=true,anisoLevel=4};
                    Graphics.Blit(tex,rt,blit,0);mat.mainTexture=rt;made.Add(rt);
                    if(metal!=null)
                    {
                        if(kit.metal>0)
                        {
                            blit.SetTexture("_ColorTex",tex);blit.SetFloat("_AccentMetal",kit.metal);blit.SetFloat("_AccentGloss",.7f);
                            var mt=new RenderTexture(metal.width,metal.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear){useMipMap=true,autoGenerateMips=true};
                            Graphics.Blit(metal,mt,blit,1);mat.SetTexture("_MetallicGlossMap",mt);made.Add(mt);
                        }
                        else mat.SetTexture("_MetallicGlossMap",metal);
                    }
                }
                yield return PreviewWait(.4f);yield return PreviewShot("00-stroj-"+who+"-"+kit.name);yield return PreviewStudioShot("00-stroj-zblizenie-"+who+"-"+kit.name,actor);
                // ten sam strój w ruchu (kopnięcie)
                if(match!=null&&match.Press(0,Braxhorn.Arena.Domain.FightButton.HeavyKick)){yield return PreviewWait(.35f);yield return PreviewShot("00-stroj-"+who+"-"+kit.name+"-kopniecie");yield return FightPreviewUntil(()=>FightPreviewFree,4);}
            }
            foreach(var (mat,tex,metal,_) in originals){mat.mainTexture=tex;if(metal!=null)mat.SetTexture("_MetallicGlossMap",metal);}
            foreach(var rt in made)rt.Release();foreach(var mk in masks.Values)if(mk)Destroy(mk);Destroy(blit);
            Debug.Log("ARENA_KITS "+who+" "+PreviewKitList.Length+" strojow, tekstur "+originals.Count);
        }
        IEnumerator FightPreviewRun()
        {
            for(var t=0f;t<40&&(mediaCatalog==null||skin==null||!skin.Ready);t+=Time.unscaledDeltaTime)yield return null;
            yield return PreviewWait(1);
            modeIndex=Array.IndexOf(Modes,"training");trainingMode=Array.IndexOf(TrainingModes,Braxhorn.Arena.Domain.TrainingBehavior.Bag);difficulty=0;
            var buttons=new[]{(Braxhorn.Arena.Domain.FightButton.Punch,"P1"),(Braxhorn.Arena.Domain.FightButton.Heavy,"P2"),(Braxhorn.Arena.Domain.FightButton.Kick,"K1"),(Braxhorn.Arena.Domain.FightButton.HeavyKick,"K2")};
            // "-arena-fight-only BRAX,NYXA": tylko ci zawodnicy (rywalem jest następny z listy)
            var list=Roster;var all=Environment.GetCommandLineArgs();
            for(var a=0;a<all.Length-1;a++)if(all[a]=="-arena-fight-only"&&all[a+1]!="all")list=all[a+1].Split(',');
            for(var i=0;i<list.Length;i++)
            {
                var who=list[i];var rival=list[(i+1)%list.Length];var tag=(i+1).ToString("D2")+"-"+who+"-";var step=0;
                string Name(string label)=>tag+(step++).ToString("D2")+"-"+label;
                variantIndex=Math.Max(0,Array.IndexOf(Variants,who));opponentIndex=Math.Max(0,Array.IndexOf(Roster,rival));arenaIndex=mediaCatalog.Arenas.Length==0?0:i%mediaCatalog.Arenas.Length;
                campaign=null;survival=null;challengeRun=null;pendingChallenge=null;campaignOpponent=rival;spectating=false;fightPreviewInput=null;
                StartCoroutine(LoadMatch(who,rival,100,false));
                yield return null;
                yield return FightPreviewUntil(()=>!loading&&(match!=null||error!=null),180);
                if(match==null){previewReport.Add(who+";WCZYTANIE;BŁĄD;"+error);Debug.Log("ARENA_FIGHT_PREVIEW "+who+" load failed: "+error);continue;}
                applicationPaused=false;applicationFocused=true;RefreshApplicationState();if(match.Paused)Pause(false);
                yield return FightPreviewUntil(()=>match.Phase==Braxhorn.Arena.Domain.MatchPhase.Fighting,20);
                Debug.Log("ARENA_FIGHT_PREVIEW "+who+" phase="+match.Phase+" paused="+match.Paused+" loading="+loading+" gap="+(Math.Abs(match.Opponent.X-match.Player.X)/match.Width).ToString("0.000"));
                yield return PreviewWait(.6f);
                if(i==0)
                {
                    FighterLook.Apply(false,studioReflection);yield return PreviewWait(.5f);yield return PreviewShot("00-wyglad-przed-"+who);
                    FighterLook.Apply(true,studioReflection);yield return PreviewWait(.5f);yield return PreviewShot("00-wyglad-po-"+who);
                    yield return PreviewKits(who);
                }
                yield return PreviewShot(Name("start"));
                // Film combo (prezentacja jak w oryginale v271): od pozycji startowych, stały krok 1/30 s - film w prawdziwym tempie.
                if(i<2&&match.Player.Configuration.Has("COMBO"))
                {
                    previewStepMs=1000/30d;previewHits=0;
                    fightPreviewInput=new Braxhorn.Arena.Domain.FightInput(0);yield return null;
                    var sounds=new System.Collections.Generic.List<string>();var soundFrame=0;
                    NativeFightAudio.PreviewSound=(k,f,v,p)=>sounds.Add(who+";"+soundFrame+";"+k+";"+f+";"+v.ToString(System.Globalization.CultureInfo.InvariantCulture)+";"+p.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    if(match.Press(0,Braxhorn.Arena.Domain.FightButton.Combo))
                    {
                        var frame=0;var after=0;
                        // nagrywaj do końca rzutu kończącego serię i jeszcze 2 s (wstrząs, kurz, wstawanie)
                        while(frame<420&&after<60)
                        {
                            yield return PreviewShot("fx-"+who+"-"+(frame++).ToString("D3"));soundFrame=frame;
                            var busy=match.Player.ActionId=="COMBO"||match.Player.ComboApproach||match.ComboFinishing||match.Opponent.DownPhase!=null||match.Opponent.Height>0;
                            if(!busy)after++;yield return null;
                        }
                        previewReport.Add(who+";COMBO Z EFEKTEM;klatki="+frame+";trafienia="+previewHits+";rywal_x_koniec="+(match.Opponent.X/match.Width).ToString("0.000",System.Globalization.CultureInfo.InvariantCulture));
                    }
                    else previewReport.Add(who+";COMBO Z EFEKTEM;nie ruszyło");
                    NativeFightAudio.PreviewSound=null;File.AppendAllLines(Path.Combine(previewDirectory,"dzwieki.csv"),sounds);
                    previewStepMs=0;
                    yield return FightPreviewUntil(()=>FightPreviewFree,10);
                }
                // podejście na dystans ciosu
                var face=match.Player.Face;fightPreviewInput=new Braxhorn.Arena.Domain.FightInput(face);
                yield return FightPreviewUntil(()=>Math.Abs(match.Opponent.X-match.Player.X)<match.Width*.16,6);
                fightPreviewInput=new Braxhorn.Arena.Domain.FightInput(0);yield return PreviewWait(.5f);
                var gap=Math.Abs(match.Opponent.X-match.Player.X)/match.Width;
                yield return PreviewShot(Name("postawa"));
                foreach(var forward in new[]{false,true})
                    foreach(var (button,label) in buttons)
                    {
                        yield return FightPreviewUntil(()=>FightPreviewFree,8);
                        // wróć na dystans, gdyby cios odepchnął rywala
                        fightPreviewInput=new Braxhorn.Arena.Domain.FightInput(match.Player.Face);
                        yield return FightPreviewUntil(()=>Math.Abs(match.Opponent.X-match.Player.X)<match.Width*.16,3);
                        fightPreviewInput=new Braxhorn.Arena.Domain.FightInput(forward?match.Player.Face:0);yield return null;yield return null;
                        previewHits=0;previewBlocks=0;previewDamage=0;previewRegions="";
                        var pressed=match.Press(0,button);yield return null;
                        if(!pressed)Debug.Log("ARENA_FIGHT_PREVIEW "+who+" "+label+" odrzucony: phase="+match.Phase+" paused="+match.Paused+" locked="+match.Player.Locked+" stun="+match.Player.StunMs+" action="+match.Player.ActionId);
                        var id=match.Player.ActionId;var action=match.Player.Action;
                        if(!pressed||!action.Attack){previewReport.Add(who+";"+label+(forward?"+PRZÓD":"")+";BRAK;"+id);fightPreviewInput=new Braxhorn.Arena.Domain.FightInput(0);continue;}
                        yield return FightPreviewUntil(()=>match.Player.Action!=action||match.Player.Clock.Frame>=action.FirstHit||previewHits>0,4);
                        yield return PreviewShot(Name(label+(forward?"-przod":"")+"-"+id));
                        fightPreviewInput=new Braxhorn.Arena.Domain.FightInput(0);
                        yield return FightPreviewUntil(()=>match.Player.Action!=action||!match.Player.Locked,6);
                        previewReport.Add(who+";"+label+(forward?"+PRZÓD":"")+";"+id+";trafienia="+previewHits+";bloki="+previewBlocks+";obrażenia="+previewDamage.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+";strefy="+previewRegions+";ciosy_w_animacji="+action.Hits.Count);
                    }
                // COMBO z bliska (klatki przy każdym trafieniu)
                var has=match.Player.Configuration.Has("COMBO");var combo=false;
                yield return FightPreviewUntil(()=>FightPreviewFree,10);
                fightPreviewInput=new Braxhorn.Arena.Domain.FightInput(0);yield return null;
                previewHits=0;previewBlocks=0;previewDamage=0;previewRegions="";
                combo=has&&match.Press(0,Braxhorn.Arena.Domain.FightButton.Combo);
                if(combo)
                {
                    yield return FightPreviewUntil(()=>match.Player.ActionId=="COMBO",5);
                    var shots=0;var last=-1;
                    for(var t=0f;t<14&&match.Player.ActionId=="COMBO";t+=Time.unscaledDeltaTime)
                    {if(previewHits!=last&&shots<8){last=previewHits;shots++;yield return PreviewShot(Name("COMBO-"+previewHits));}yield return null;}
                    yield return PreviewWait(.4f);yield return PreviewShot(Name("COMBO-koniec"));
                }
                previewReport.Add(who+";COMBO;"+(has?(combo?"jest":"nie ruszyło"):"BRAK W DANYCH")+";trafienia="+previewHits+";obrażenia="+previewDamage.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+";ciosy_w_animacji="+(has?match.Player.Configuration["COMBO"].Hits.Count:0)+";rodzaje="+(has?string.Join(",",System.Linq.Enumerable.Select(System.Linq.Enumerable.OrderBy(match.Player.Configuration["COMBO"].Hits,h=>h.Key),h=>h.Value.Group+":"+((string)h.Value.Source?["reactionStyle"]??"-")+(h.Value.Bone!=null?"/"+h.Value.Bone:""))):"")+";dystans_startowy="+gap.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture));
                Debug.Log("ARENA_FIGHT_PREVIEW "+who+" done, report lines "+previewReport.Count);
                File.WriteAllLines(Path.Combine(previewDirectory,"raport.csv"),previewReport);
                yield return FightPreviewUntil(()=>FightPreviewFree,8);
            }
            File.WriteAllLines(Path.Combine(previewDirectory,"raport.csv"),previewReport);
            Debug.Log("ARENA_FIGHT_PREVIEW_DONE");
            Application.Quit(0);
        }
    }
}
