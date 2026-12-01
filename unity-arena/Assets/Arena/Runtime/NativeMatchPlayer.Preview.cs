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
            for(var i=0;i<args.Length-1;i++)if(args[i]=="-arena-ui-preview")previewDirectory=args[i+1];
            if(previewDirectory==null)return;
            Directory.CreateDirectory(previewDirectory);
            Application.runInBackground=true;QualitySettings.vSyncCount=0;Application.targetFrameRate=30;
            Debug.Log("ARENA_UI_PREVIEW start "+Screen.width+"x"+Screen.height+" gamma="+(skin&&skin.GammaExact)+" error="+error);
            new GameObject("UI preview").AddComponent<PreviewHost>().StartCoroutine(PreviewRun());
        }
        IEnumerator PreviewShot(string name)
        {
            yield return new WaitForEndOfFrame();
            // Bez modułu ScreenCapture: odczyt bufora ekranu po narysowaniu całej klatki (z interfejsem).
            var texture=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            texture.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0,false);texture.Apply(false);
            File.WriteAllBytes(Path.Combine(previewDirectory,name+".png"),texture.EncodeToPNG());Destroy(texture);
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
    }
}
