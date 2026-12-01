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
            ArenaBack();yield return PreviewWait(1.5f);
            BackFromRoster();yield return PreviewWait(1.2f);yield return PreviewShot("19-powrot-do-ustawien");
            Debug.Log("ARENA_UI_PREVIEW_DONE");
            Application.Quit(0);
        }
    }
}
