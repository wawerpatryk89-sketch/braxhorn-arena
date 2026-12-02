using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace Braxhorn.Arena
{
    // Interfejs 1:1 z oryginalnej gry v271 (decyzja właściciela 1.12.2026).
    // Każdy stan ekranu to obraz złożony przez przeglądarkę z oryginału (unity-tools/ui-reference/skin-export.mjs),
    // więc wygląda piksel w piksel jak gra właściciela. Unity dokłada tylko obszary dotyku, pola tekstowe i przejścia.
    // Współrzędne w manifeście są w pikselach CSS widoku oryginału (np. 915×412), początek w lewym górnym rogu.
    public sealed class OriginalSkin : MonoBehaviour
    {
        public bool Ready { get; private set; }
        public bool Visible => canvas && canvas.enabled;
        // Składanie w przestrzeni gamma (jak przeglądarka): interfejs rysuje osobna kamera do tekstury bez sRGB,
        // obrazy oryginału są wczytane bez zamiany na liniowe, a wynik trafia na ekran przez shader Composite.
        public bool GammaExact => gamma;
        public string Current { get; private set; }
        public JObject Manifest { get; private set; }
        public Vector2 Size { get; private set; }
        public float Units => scaler ? scaler.scaleFactor : 1;
        public bool OverScene { get; private set; }
        public event Action Tick;

        readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
        readonly Dictionary<string,UnityWebRequest> pending=new Dictionary<string,UnityWebRequest>();
        readonly List<GameObject> hits=new List<GameObject>();
        readonly List<GameObject> extras=new List<GameObject>();
        Canvas canvas,screenCanvas;
        Camera eye;
        RenderTexture target;
        RawImage output;
        Material videoMaterial,listMaterial,compositeMaterial,overlayMaterial;
        CanvasScaler scaler;
        readonly Dictionary<string,Font> fonts=new Dictionary<string,Font>();
        float listFade=22;
        bool gamma;
        const int UiLayer=5;
        RectTransform viewport,root,layer;
        Image backdrop,fade;
        RawImage picture,incoming,patch,video,poster;
        string posterUrl;
        string folder,shownFile;
        Font font;
        Rect lastSafe;
        Vector2 lastScreen;
        int generation;

        public static string Url(string relative)
        {
            if(string.IsNullOrEmpty(relative)||relative.Contains(".."))throw new ArgumentException("Invalid skin file");
            var rootPath=Application.streamingAssetsPath;
            return rootPath.Contains("://")?rootPath+"/UiSkin/"+relative:new Uri(System.IO.Path.Combine(rootPath,"UiSkin",relative)).AbsoluteUri;
        }

        public void Initialize(Font fallback,Action<bool> done)
        {
            font=Resources.Load<Font>("UiSkinFonts/ui-0");if(!font)font=fallback;
            // Czcionki oryginału: Inter 400/500/600/700 (ui-0..3), Teko 500/600/700 (ui-4..6).
            foreach(var entry in new[]{("Inter",400,0),("Inter",500,1),("Inter",600,2),("Inter",700,3),("Teko",500,4),("Teko",600,5),("Teko",700,6)})
            {var loaded=Resources.Load<Font>("UiSkinFonts/ui-"+entry.Item3);if(loaded)fonts[entry.Item1+entry.Item2]=loaded;}
            BuildCanvas();
            StartCoroutine(LoadManifest(done));
        }

        IEnumerator LoadManifest(Action<bool> done)
        {
            string indexText=null;
            using(var request=UnityWebRequest.Get(Url("index.json")))
            {
                request.timeout=20;yield return request.SendWebRequest();
                if(request.result==UnityWebRequest.Result.Success)indexText=request.downloadHandler.text;
            }
            if(indexText==null){Debug.LogWarning("Original interface skin missing; native integration menu stays.");SetVisible(false);done(false);yield break;}
            JObject index;try{index=JObject.Parse(indexText);}catch(Exception){SetVisible(false);done(false);yield break;}
            var safe=Screen.safeArea;var aspect=safe.width/Mathf.Max(1,safe.height);string best=null;var bestDelta=float.MaxValue;
            foreach(var entry in (JArray)index["viewports"])
            {
                var parts=((string)entry).Split('x');var a=float.Parse(parts[0],System.Globalization.CultureInfo.InvariantCulture)/float.Parse(parts[1],System.Globalization.CultureInfo.InvariantCulture);
                if(Mathf.Abs(a-aspect)<bestDelta){bestDelta=Mathf.Abs(a-aspect);best=(string)entry;}
            }
            if(best==null){SetVisible(false);done(false);yield break;}
            folder=best;string manifestText=null;
            using(var request=UnityWebRequest.Get(Url(folder+"/manifest.json")))
            {
                request.timeout=20;yield return request.SendWebRequest();
                if(request.result==UnityWebRequest.Result.Success)manifestText=request.downloadHandler.text;
            }
            if(manifestText==null){SetVisible(false);done(false);yield break;}
            Manifest=JObject.Parse(manifestText);var view=(JArray)Manifest["viewport"];Size=new Vector2((float)view[0],(float)view[1]);
            root.sizeDelta=Size;Ready=true;Fit(true);done(true);
        }

        void BuildCanvas()
        {
            var composite=Resources.Load<Shader>("OriginalInterface/OriginalInterfaceComposite");var film=Resources.Load<Shader>("OriginalInterface/OriginalInterfaceVideo");
            var list=Resources.Load<Shader>("OriginalInterface/OriginalInterfaceList");if(list&&list.isSupported)listMaterial=new Material(list);
            gamma=composite&&film&&composite.isSupported&&QualitySettings.activeColorSpace==ColorSpace.Linear;
            canvas=new GameObject("Original interface v271",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster)).GetComponent<Canvas>();
            if(gamma)
            {
                canvas.gameObject.layer=UiLayer;
                eye=new GameObject("Original interface camera").AddComponent<Camera>();
                eye.clearFlags=CameraClearFlags.SolidColor;eye.backgroundColor=Color.black;eye.cullingMask=1<<UiLayer;eye.orthographic=true;eye.depth=-50;
                eye.allowHDR=false;eye.allowMSAA=false;eye.useOcclusionCulling=false;eye.transform.position=new Vector3(0,-500,-10);
                canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=eye;canvas.planeDistance=1;
                screenCanvas=new GameObject("Original interface on screen",typeof(Canvas)).GetComponent<Canvas>();screenCanvas.renderMode=RenderMode.ScreenSpaceOverlay;screenCanvas.sortingOrder=40;
                compositeMaterial=new Material(composite);var over=Resources.Load<Shader>("OriginalInterface/OriginalInterfaceOverlay");if(over&&over.isSupported)overlayMaterial=new Material(over);
                output=NewRaw("Gamma composite",screenCanvas.transform);Stretch(output.rectTransform);output.material=compositeMaterial;
                videoMaterial=new Material(film);EnsureTarget();
            }
            else {canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=40;}
            scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;scaler.scaleFactor=1;
            backdrop=NewImage("Backdrop",canvas.transform,Color.black);Stretch(backdrop.rectTransform);
            viewport=new GameObject("Original viewport (safe area)",typeof(RectTransform),typeof(RectMask2D)).GetComponent<RectTransform>();viewport.SetParent(canvas.transform,false);
            root=new GameObject("Original page",typeof(RectTransform)).GetComponent<RectTransform>();root.SetParent(viewport,false);
            root.anchorMin=root.anchorMax=root.pivot=new Vector2(.5f,.5f);root.anchoredPosition=Vector2.zero;
            poster=NewRaw("Poster",viewport);Stretch(poster.rectTransform);poster.enabled=false;
            video=NewRaw("Film",viewport);Stretch(video.rectTransform);video.enabled=false;if(videoMaterial)video.material=videoMaterial;
            poster.transform.SetSiblingIndex(0);video.transform.SetSiblingIndex(1); // pod stroną: plakat, wideo, dopiero potem elementy oryginału
            picture=NewRaw("Screen",root);Stretch(picture.rectTransform);
            incoming=NewRaw("Next screen state",root);Stretch(incoming.rectTransform);incoming.enabled=false;
            patch=NewRaw("State patch",root);patch.enabled=false;
            layer=new GameObject("Touch and text",typeof(RectTransform)).GetComponent<RectTransform>();layer.SetParent(root,false);Stretch(layer);
            fade=NewImage("Scene fade",canvas.transform,new Color(0,0,0,0));Stretch(fade.rectTransform);fade.raycastTarget=false;
            SetVisible(true);
        }
        void SetVisible(bool value)
        {
            if(canvas)canvas.enabled=value;if(screenCanvas)screenCanvas.enabled=value;if(eye)eye.enabled=value;
        }
        void EnsureTarget()
        {
            if(!gamma)return;var w=Mathf.Max(8,Screen.width);var h=Mathf.Max(8,Screen.height);
            if(target&&target.width==w&&target.height==h)return;
            if(target){eye.targetTexture=null;target.Release();Destroy(target);}
            target=new RenderTexture(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear){name="Original interface (gamma)",filterMode=FilterMode.Bilinear,useMipMap=false,antiAliasing=1};
            target.Create();eye.targetTexture=target;output.texture=target;
        }
        static void Stretch(RectTransform r){r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;r.pivot=new Vector2(.5f,.5f);}
        static Image NewImage(string name,Transform parent,Color color){var image=new GameObject(name,typeof(RectTransform),typeof(Image)).GetComponent<Image>();image.gameObject.layer=UiLayer;image.transform.SetParent(parent,false);image.color=color;return image;}
        static RawImage NewRaw(string name,Transform parent){var image=new GameObject(name,typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();image.gameObject.layer=UiLayer;image.transform.SetParent(parent,false);image.raycastTarget=false;return image;}
        public void Place(RectTransform r,JToken rect)
        {
            r.SetParent(layer,false);r.gameObject.layer=UiLayer;r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
            r.anchoredPosition=new Vector2((float)rect[0],-(float)rect[1]);r.sizeDelta=new Vector2((float)rect[2],(float)rect[3]);
        }

        void Update()
        {
            if(Visible)EnsureTarget();
            Fit(false);
            Tick?.Invoke();
        }
        void Fit(bool force)
        {
            if(!Ready)return;
            var screen=new Vector2(Screen.width,Screen.height);var safe=Screen.safeArea;
            if(!force&&safe==lastSafe&&screen==lastScreen)return;lastSafe=safe;lastScreen=screen;
            viewport.anchorMin=new Vector2(safe.xMin/screen.x,safe.yMin/screen.y);viewport.anchorMax=new Vector2(safe.xMax/screen.x,safe.yMax/screen.y);viewport.offsetMin=viewport.offsetMax=Vector2.zero;
            // Jak w przeglądarce: strona wypełnia cały widok (object-fit: cover dla obrazu ekranu).
            // Skala na płótnie (nie na obiekcie), żeby tekst rysowany przez Unity był ostry w pełnej rozdzielczości.
            var scale=Mathf.Max(safe.width/Size.x,safe.height/Size.y);scaler.scaleFactor=scale;root.localScale=Vector3.one;
            if(listMaterial)listMaterial.SetFloat("_Fade",Mathf.Max(.001f,listFade));
            if(video.enabled&&video.texture)CoverVideo();
            if(poster.enabled&&poster.texture)Cover(poster);
        }

        // ---------- obrazy ----------
        public void Preload(IEnumerable<string> files){foreach(var f in files)if(!string.IsNullOrEmpty(f))StartCoroutine(Fetch(f,null));}
        IEnumerator Fetch(string file,Action<Texture2D> done)
        {
            if(textures.TryGetValue(file,out var ready)){done?.Invoke(ready);yield break;}
            if(pending.ContainsKey(file)){while(pending.ContainsKey(file))yield return null;textures.TryGetValue(file,out ready);done?.Invoke(ready);yield break;}
            var request=UnityWebRequest.Get(Url(folder+"/"+file));request.timeout=30;pending[file]=request;
            yield return request.SendWebRequest();
            pending.Remove(file);
            Texture2D texture=null;
            if(request.result==UnityWebRequest.Result.Success)
            {
                // W trybie gamma tekstura jest "liniowa", czyli bez zamiany kolorów: piksele oryginału trafiają do składania bez zmian.
                texture=new Texture2D(2,2,TextureFormat.RGBA32,false,gamma);
                if(texture.LoadImage(request.downloadHandler.data,true)){texture.wrapMode=TextureWrapMode.Clamp;texture.filterMode=FilterMode.Bilinear;textures[file]=texture;}
                else {Destroy(texture);texture=null;Debug.LogWarning("Original interface image unreadable: "+file);}
            }
            else Debug.LogWarning("Original interface image unavailable: "+file+" ("+request.error+")");
            request.Dispose();done?.Invoke(texture);
        }
        public void Release(ICollection<string> keep)
        {
            var drop=new List<string>();foreach(var k in textures.Keys)if(!keep.Contains(k)&&k!=shownFile)drop.Add(k);
            foreach(var k in drop){Destroy(textures[k]);textures.Remove(k);}
        }

        // ---------- ekrany ----------
        public JObject Page(string name)=>Manifest?["screens"]?[name] as JObject;
        public void Show(string screen,string file,Action built,bool transition=true)
        {
            if(!Ready)return;var token=++generation;
            StartCoroutine(ShowRoutine(screen,file,built,transition,token));
        }
        IEnumerator ShowRoutine(string screen,string file,Action built,bool transition,int token)
        {
            SetVisible(true);backdrop.raycastTarget=true;
            Texture2D texture=null;
            if(file!=null){yield return Fetch(file,t=>texture=t);if(token!=generation)yield break;}
            var animate=transition&&Current!=screen&&Current!=null;
            if(animate){yield return Fade(1,.24f,token);if(token!=generation)yield break;}
            Current=screen;ClearHits();ClearPatches();patch.enabled=false;incoming.enabled=false;video.enabled=false;ClearPoster();SetOverlay(false);
            picture.texture=texture;picture.enabled=texture;picture.color=Color.white;shownFile=file;backdrop.enabled=true;
            built?.Invoke();
            if(animate){yield return null;yield return null;yield return Fade(0,.24f,token);}else SetFade(0);
        }
        // Stan tego samego ekranu (np. karuzela, wybór poziomu): płynne przenikanie jak transition .32s w oryginale.
        public void SetState(string file,float seconds)
        {
            if(!Ready||file==shownFile)return;var token=generation;
            StartCoroutine(StateRoutine(file,seconds,token));
        }
        IEnumerator StateRoutine(string file,float seconds,int token)
        {
            Texture2D texture=null;yield return Fetch(file,t=>texture=t);
            if(token!=generation||!texture)yield break;
            shownFile=file;
            if(seconds<=0||!picture.texture){picture.texture=texture;picture.enabled=true;yield break;}
            incoming.texture=texture;incoming.enabled=true;incoming.color=new Color(1,1,1,0);incoming.transform.SetSiblingIndex(picture.transform.GetSiblingIndex()+1);
            for(var t=0f;t<seconds;t+=Time.unscaledDeltaTime)
            {
                if(token!=generation)yield break;
                var k=t/seconds;k=k*k*(3-2*k);incoming.color=new Color(1,1,1,k);yield return null;
            }
            if(token!=generation)yield break;
            picture.texture=texture;incoming.enabled=false;
        }
        public void SetPatch(JToken item)
        {
            if(item==null||item.Type==JTokenType.Null){patch.enabled=false;return;}
            var file=(string)item["file"];var token=generation;
            StartCoroutine(Fetch(file,t=>{if(token!=generation||!t)return;patch.texture=t;patch.enabled=true;var r=patch.rectTransform;r.SetParent(root,false);layer.SetAsLastSibling();r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);var rect=item["rect"];r.anchoredPosition=new Vector2((float)rect[0],-(float)rect[1]);r.sizeDelta=new Vector2((float)rect[2],(float)rect[3]);}));
        }
        // Nazwane łaty (np. karty zawodników na miejscach karuzeli): nieprzezroczyste fragmenty oryginału,
        // przy zmianie płynne przenikanie. Łata zawiera tło spod elementu, więc składa się piksel w piksel.
        readonly Dictionary<string,RawImage> named=new Dictionary<string,RawImage>();
        readonly Dictionary<string,int> namedVersion=new Dictionary<string,int>();
        public void Patch(string key,JToken item,float fadeSeconds=0)
        {
            named.TryGetValue(key,out var image);
            namedVersion.TryGetValue(key,out var version);namedVersion[key]=++version;
            if(item==null||item.Type==JTokenType.Null){if(image)image.enabled=false;return;}
            var file=(string)item["file"];var token=generation;
            if(!image){image=NewRaw("Patch "+key,root);image.enabled=false;named[key]=image;layer.SetAsLastSibling();}
            var rect=item["rect"];var r=image.rectTransform;r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
            StartCoroutine(PatchRoutine(key,version,image,file,new Vector2((float)rect[0],-(float)rect[1]),new Vector2((float)rect[2],(float)rect[3]),fadeSeconds,token));
        }
        IEnumerator PatchRoutine(string key,int version,RawImage image,string file,Vector2 at,Vector2 size,float seconds,int token)
        {
            Texture2D texture=null;yield return Fetch(file,t=>texture=t);
            // Liczy się tylko ostatnie zlecenie dla danej łaty (szybkie zmiany nie mogą zostawić starego obrazu).
            bool Stale()=>token!=generation||!image||!namedVersion.TryGetValue(key,out var now)||now!=version;
            if(Stale()||!texture)yield break;
            var r=image.rectTransform;
            if(seconds<=0||!image.enabled||!image.texture||r.anchoredPosition!=at||r.sizeDelta!=size){r.anchoredPosition=at;r.sizeDelta=size;image.texture=texture;image.enabled=true;image.color=Color.white;yield break;}
            var over=NewRaw("Patch fade",root);over.transform.SetSiblingIndex(image.transform.GetSiblingIndex()+1);layer.SetAsLastSibling();
            var o=over.rectTransform;o.anchorMin=o.anchorMax=o.pivot=new Vector2(0,1);o.anchoredPosition=at;o.sizeDelta=size;over.texture=texture;
            for(var t=0f;t<seconds;t+=Time.unscaledDeltaTime){if(Stale()){Destroy(over.gameObject);yield break;}var k=t/seconds;over.color=new Color(1,1,1,k*k*(3-2*k));yield return null;}
            Destroy(over.gameObject);if(!Stale())image.texture=texture;
        }
        void ClearPatches(){foreach(var p in named.Values)if(p)Destroy(p.gameObject);named.Clear();namedVersion.Clear();}
        public void Hide(){generation++;Current=null;ClearHits();ClearPatches();ClearPoster();SetVisible(false);video.enabled=false;SetFade(0);SetOverlay(false);}
        // Nakładka na scenę gry (HUD walki): tło przezroczyste, pod spodem obraz z kamery meczu.
        void SetOverlay(bool value)
        {
            OverScene=value;backdrop.enabled=!value;
            if(eye)eye.backgroundColor=value?new Color(0,0,0,0):Color.black;
            if(output)output.material=value&&overlayMaterial?overlayMaterial:compositeMaterial;
        }
        public void ShowOverlay(string screen,Action built)
        {
            if(!Ready)return;generation++;SetVisible(true);Current=screen;ClearHits();ClearPatches();ClearPoster();SetFade(0);SetOverlay(true);
            picture.enabled=false;incoming.enabled=false;patch.enabled=false;video.enabled=false;
            // pełnoekranowy obraz poprzedniego ekranu nie jest już potrzebny (pamięć na czas walki)
            picture.texture=null;shownFile=null;
            built?.Invoke();
        }
        // Zdejmuje obszary dotyku bieżącego ekranu (np. po zatwierdzeniu areny, gdy trwa wczytywanie walki).
        public void Freeze(){foreach(var h in hits)if(h){var hit=h.GetComponent<OriginalHit>();if(hit)hit.enabled=false;var g=h.GetComponent<Graphic>();if(g&&hit)g.raycastTarget=false;}}

        // Film na całym ekranie (object-fit: cover), nad nim tylko przyciski oryginału.
        public void ShowFilm(string screen,Action built)
        {
            if(!Ready)return;generation++;SetVisible(true);Current=screen;ClearHits();ClearPatches();SetFade(0);SetOverlay(false);
            picture.enabled=false;incoming.enabled=false;patch.enabled=false;backdrop.enabled=true;video.enabled=false;ClearPoster();
            built?.Invoke();
        }
        public void SetVideo(Texture texture)
        {
            if(!texture){video.enabled=false;return;}
            video.texture=texture;video.enabled=true;CoverVideo();
        }
        void CoverVideo(){Cover(video);}
        void Cover(RawImage image)
        {
            var box=viewport.rect.size;var t=image.texture;if(!t||box.x<=0||box.y<=0)return;
            var target=box.x/box.y;var aspect=(float)t.width/t.height;
            var w=Mathf.Min(1,target/aspect);var h=Mathf.Min(1,aspect/target);image.uvRect=new Rect((1-w)/2,(1-h)/2,w,h);
        }
        // Nieruchomy obraz pod wideo (np. plakat areny, zanim ruszy pętla): pełny ekran, object-fit: cover.
        Texture2D posterOwned;
        public void SetPoster(string url)
        {
            if(url==posterUrl)return;posterUrl=url;var token=generation;
            if(string.IsNullOrEmpty(url)){ClearPoster();return;}
            StartCoroutine(PosterRoutine(url,token));
        }
        IEnumerator PosterRoutine(string url,int token)
        {
            var request=UnityWebRequest.Get(url);request.timeout=30;yield return request.SendWebRequest();
            if(token==generation&&url==posterUrl&&request.result==UnityWebRequest.Result.Success)
            {
                var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,gamma);
                if(texture.LoadImage(request.downloadHandler.data,true))
                {
                    texture.wrapMode=TextureWrapMode.Clamp;if(posterOwned)Destroy(posterOwned);posterOwned=texture;
                    poster.texture=texture;poster.enabled=true;Cover(poster);
                }
                else Destroy(texture);
            }
            request.Dispose();
        }
        void ClearPoster(){posterUrl=null;if(poster){poster.enabled=false;poster.texture=null;}if(posterOwned){Destroy(posterOwned);posterOwned=null;}}

        // Przewijana lista (np. areny): wiersze to obrazy oryginału, przewijanie palcem jak w przeglądarce.
        // fadeCss: zanikanie przy dolnej krawędzi listy w pikselach CSS (mask-image oryginału).
        public RectTransform Scroll(string name,JToken rect,float contentHeight,float fadeCss=0)
        {
            listFade=fadeCss;if(listMaterial)listMaterial.SetFloat("_Fade",Mathf.Max(.001f,listFade));
            var view=new GameObject("Scroll: "+name,typeof(RectTransform),typeof(Image),typeof(RectMask2D),typeof(ScrollRect));view.layer=UiLayer;
            Place((RectTransform)view.transform,rect);hits.Add(view);view.GetComponent<Image>().color=new Color(1,1,1,0);
            var content=new GameObject("Content",typeof(RectTransform)).GetComponent<RectTransform>();content.gameObject.layer=UiLayer;content.SetParent(view.transform,false);
            content.anchorMin=new Vector2(0,1);content.anchorMax=new Vector2(1,1);content.pivot=new Vector2(0,1);content.anchoredPosition=Vector2.zero;content.sizeDelta=new Vector2(0,contentHeight);
            var scroll=view.GetComponent<ScrollRect>();scroll.viewport=(RectTransform)view.transform;scroll.content=content;scroll.horizontal=false;scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;scroll.inertia=true;scroll.decelerationRate=.135f;scroll.scrollSensitivity=20;
            return content;
        }
        static void Local(RectTransform r,Transform parent,Rect box)
        {
            r.SetParent(parent,false);r.gameObject.layer=UiLayer;r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
            r.anchoredPosition=new Vector2(box.x,-box.y);r.sizeDelta=new Vector2(box.width,box.height);
        }
        public RawImage ImageIn(RectTransform parent,string file,Rect box)
        {
            var raw=NewRaw("Image",parent);Local(raw.rectTransform,parent,box);raw.enabled=false;
            if(listMaterial&&listFade>0)raw.material=listMaterial;
            Fill(raw,file);return raw;
        }
        public void Fill(RawImage raw,string file)
        {
            if(!raw||string.IsNullOrEmpty(file))return;var token=generation;
            StartCoroutine(Fetch(file,t=>{if(token==generation&&raw&&t){raw.texture=t;raw.enabled=true;}}));
        }
        public OriginalHit HitIn(RectTransform parent,string name,Rect box,Action click)
        {
            var obj=new GameObject("Touch: "+name,typeof(RectTransform),typeof(Image),typeof(OriginalHit));obj.GetComponent<Image>().color=new Color(1,1,1,0);
            Local((RectTransform)obj.transform,parent,box);var hit=obj.GetComponent<OriginalHit>();hit.Clicked=click;hit.Units=()=>Units;return hit;
        }

        // ---------- dotyk i tekst ----------
        public OriginalHit Hit(string name,JToken rect,Action click)
        {
            if(rect==null)return null;
            var obj=new GameObject("Touch: "+name,typeof(RectTransform),typeof(Image),typeof(OriginalHit));obj.layer=UiLayer;
            var image=obj.GetComponent<Image>();image.color=new Color(1,1,1,0);
            Place((RectTransform)obj.transform,rect);var hit=obj.GetComponent<OriginalHit>();hit.Clicked=click;hit.Units=()=>Units;hits.Add(obj);return hit;
        }
        public GameObject Overlay(string name,JToken item)
        {
            if(item==null)return null;
            var raw=NewRaw(name,layer);Place(raw.rectTransform,item["rect"]);hits.Add(raw.gameObject);raw.enabled=false;var token=generation;
            StartCoroutine(Fetch((string)item["file"],t=>{if(token==generation&&raw&&t){raw.texture=t;raw.enabled=true;}}));
            return raw.gameObject;
        }
        public Text Label(string name,JToken rect,JToken style,TextAnchor anchor)
        {
            var obj=new GameObject(name,typeof(RectTransform),typeof(Text));obj.layer=UiLayer;var text=obj.GetComponent<Text>();Place(text.rectTransform,rect);hits.Add(obj);
            var family=((string)style?["font"]??"Inter").Split(',')[0].Trim(' ','"','\'');var weight=style?["weight"]!=null?(int)style["weight"]:400;
            text.font=FontFor(family,weight);text.raycastTarget=false;text.alignment=anchor;text.supportRichText=false;text.horizontalOverflow=HorizontalWrapMode.Wrap;text.verticalOverflow=VerticalWrapMode.Overflow;
            var size=style?["size"]!=null?(float)style["size"]:14;text.fontSize=Mathf.Max(1,Mathf.RoundToInt(size));text.color=TextColor(CssColor((string)style?["color"],Color.white));
            // Rozmiar CSS bywa ułamkowy (np. 39,345 px): całkowity rozmiar czcionki + skala obiektu.
            if(Mathf.Abs(size-text.fontSize)>.01f){var k=size/text.fontSize;text.rectTransform.localScale=new Vector3(k,k,1);text.rectTransform.sizeDelta/=k;}
            // Kursywa: czcionki oryginału nie mają kroju pochyłego, przeglądarka pochyla litery o 1/4 (tak samo tutaj).
            if(style?["italic"]!=null&&style["italic"].Type==JTokenType.Boolean&&(bool)style["italic"])obj.AddComponent<OriginalShear>();
            var spacing=style?["letterSpacing"]!=null&&style["letterSpacing"].Type!=JTokenType.String?(float)style["letterSpacing"]:0;
            if(Mathf.Abs(spacing)>.001f)obj.AddComponent<OriginalLetterSpacing>().Spacing=spacing*text.fontSize/size;
            var shadow=(string)style?["shadow"];
            if(!string.IsNullOrEmpty(shadow)&&shadow!="none")
            {
                // "rgb(0, 0, 0) 0px 1px 2px": kolor i przesunięcie (rozmycia Unity nie robi)
                var close=shadow.IndexOf(')');var parts=close>0?shadow.Substring(close+1).Trim().Split(' '):new string[0];
                if(parts.Length>=2&&float.TryParse(parts[0].Replace("px",""),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var sx)&&float.TryParse(parts[1].Replace("px",""),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var sy))
                {var effect=obj.AddComponent<Shadow>();effect.effectColor=TextColor(CssColor(shadow.Substring(0,close+1),Color.black));effect.effectDistance=new Vector2(sx,-sy);effect.useGraphicAlpha=true;}
            }
            return text;
        }
        Font FontFor(string family,int weight)
        {
            Font best=null;var distance=int.MaxValue;
            foreach(var entry in fonts)
            {
                if(!entry.Key.StartsWith(family,StringComparison.OrdinalIgnoreCase))continue;
                var w=int.Parse(entry.Key.Substring(family.Length));var d=Mathf.Abs(w-Mathf.Min(weight,700));
                if(d<distance){distance=d;best=entry.Value;}
            }
            return best?best:font;
        }
        // Element z oryginału wycięty z przezroczystym tłem, w dowolnym rodzicu (np. przyciski walki).
        // Ten sam wycinek przesunięty o (dx,dy) jednostek CSS - części planszy składane w innym miejscu niż zdjęte.
        public RawImage SpriteAt(string name,JToken item,float dx,float dy)
        {
            var raw=Sprite(name,item);var k=Manifest?["scale"]!=null?(float)Manifest["scale"]:3f;var at=raw.rectTransform.anchoredPosition;
            raw.rectTransform.anchoredPosition=new Vector2(Mathf.Round((at.x+dx)*k)/k,Mathf.Round((at.y-dy)*k)/k);return raw;
        }
        public RawImage Sprite(string name,JToken item)
        {
            var raw=NewRaw(name,layer);Place(raw.rectTransform,item["rect"]);hits.Add(raw.gameObject);raw.enabled=false;Fill(raw,(string)item["file"]);return raw;
        }
        // Pasek (życie, energia): wycinek pełnego paska z oryginału przycinany do ułamka; fromRight = ubywa od lewej.
        public OriginalBar Bar(string name,JToken item,bool fromRight)
        {
            var mask=new GameObject("Bar: "+name,typeof(RectTransform),typeof(RectMask2D)).GetComponent<RectTransform>();mask.gameObject.layer=UiLayer;
            Place(mask,item["rect"]);hits.Add(mask.gameObject);
            var raw=NewRaw("Fill",mask);raw.enabled=false;Fill(raw,(string)item["file"]);
            var bar=mask.gameObject.AddComponent<OriginalBar>();bar.Setup(mask,raw.rectTransform,item,fromRight);return bar;
        }
        // Jednolite tło pod tekstem (np. plakietka COMBO), kolor z CSS.
        public Image Plate(string name,JToken rect,Color css)
        {
            var image=NewImage(name,layer,TextColor(css));Place(image.rectTransform,rect);image.raycastTarget=false;hits.Add(image.gameObject);return image;
        }
        public TouchFightButton FightButton(string name,JToken item,JToken active)
        {
            var box=item["box"];
            var obj=new GameObject("Fight: "+name,typeof(RectTransform),typeof(Image),typeof(TouchFightButton));obj.layer=UiLayer;obj.GetComponent<Image>().color=new Color(1,1,1,0);
            Place((RectTransform)obj.transform,box);hits.Add(obj);
            var idle=Sprite(name+" idle",item);var pressed=active!=null?Sprite(name+" active",active):null;
            var button=obj.GetComponent<TouchFightButton>();var look=obj.AddComponent<OriginalPress>();look.Setup(button,idle,pressed);
            obj.transform.SetAsLastSibling();return button;
        }
        public InputField Field(string name,JObject spec)
        {
            var style=spec["style"];var pad=style?["paddingLeft"]!=null?(float)style["paddingLeft"]:10;
            var obj=new GameObject("Field: "+name,typeof(RectTransform),typeof(Image),typeof(InputField));obj.layer=UiLayer;Place((RectTransform)obj.transform,spec["rect"]);hits.Add(obj);
            obj.GetComponent<Image>().color=new Color(1,1,1,0);
            var field=obj.GetComponent<InputField>();
            var value=Label("Value",new JArray(0,0,1,1),style,TextAnchor.MiddleLeft);Inside(value.rectTransform,obj.transform,pad);
            // Podpowiedź ("Nick", "Hasło") jest w obrazie ekranu; po wpisaniu tekstu zakrywa ją łata pola z oryginału.
            field.textComponent=value;field.lineType=InputField.LineType.SingleLine;
            var filled=spec["filled"];var key="field "+name;field.onValueChanged.AddListener(text=>Patch(key,string.IsNullOrEmpty(text)?null:filled));
            field.characterLimit=spec["maxLength"]!=null&&(int)spec["maxLength"]>0?(int)spec["maxLength"]:64;
            field.contentType=(bool?)spec["password"]==true?InputField.ContentType.Password:InputField.ContentType.Standard;
            field.caretColor=value.color;field.selectionColor=new Color(.55f,.85f,.3f,.35f);
            return field;
        }
        // Pole tekstowe leży nad ramką z obrazu oryginału; tekst zaczyna się jak padding pola w CSS.
        void Inside(RectTransform r,Transform parent,float pad)
        {
            r.SetParent(parent,false);r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.pivot=new Vector2(.5f,.5f);
            r.offsetMin=new Vector2(pad,0);r.offsetMax=new Vector2(-pad,0);
        }
        void ClearHits(){foreach(var h in hits)if(h)Destroy(h);hits.Clear();}
        // W składaniu gamma kolor wierzchołków jest po drodze zamieniany na liniowy; podajemy go więc tak,
        // żeby po tej zamianie wyszła dokładnie wartość z CSS oryginału.
        Color TextColor(Color css)=>gamma?new Color(Mathf.LinearToGammaSpace(css.r),Mathf.LinearToGammaSpace(css.g),Mathf.LinearToGammaSpace(css.b),css.a):css;
        public static Color CssColor(string css,Color fallback)
        {
            if(string.IsNullOrEmpty(css))return fallback;
            var open=css.IndexOf('(');var close=css.IndexOf(')');if(open<0||close<open)return fallback;
            var parts=css.Substring(open+1,close-open-1).Split(',');if(parts.Length<3)return fallback;
            var inv=System.Globalization.CultureInfo.InvariantCulture;
            float P(int i)=>float.Parse(parts[i].Trim(),inv);
            return new Color(P(0)/255f,P(1)/255f,P(2)/255f,parts.Length>3?P(3):1);
        }

        // ---------- przejścia (jak #sceneFade w oryginale: 240 ms do czerni i z powrotem) ----------
        IEnumerator Fade(float target,float seconds,int token)
        {
            var start=fade.color.a;fade.raycastTarget=true;
            for(var t=0f;t<seconds;t+=Time.unscaledDeltaTime){if(token!=generation)yield break;SetFade(Mathf.Lerp(start,target,t/seconds));yield return null;}
            SetFade(target);
        }
        void SetFade(float a){if(!fade)return;fade.color=new Color(0,0,0,a);fade.raycastTarget=a>.01f;}
        public void After(float seconds,Action action){var token=generation;StartCoroutine(Delay(seconds,action,token));}
        IEnumerator Delay(float seconds,Action action,int token){var left=seconds;while(left>0){if(token!=generation)yield break;left-=Time.unscaledDeltaTime;yield return null;}if(token==generation)action();}

        void OnDestroy()
        {
            foreach(var r in pending.Values)r.Abort();pending.Clear();
            foreach(var t in textures.Values)if(t)Destroy(t);textures.Clear();
            if(canvas)Destroy(canvas.gameObject);if(screenCanvas)Destroy(screenCanvas.gameObject);if(eye)Destroy(eye.gameObject);
            if(target){target.Release();Destroy(target);}if(videoMaterial)Destroy(videoMaterial);if(listMaterial)Destroy(listMaterial);
            if(compositeMaterial)Destroy(compositeMaterial);if(overlayMaterial)Destroy(overlayMaterial);
        }
    }

    // Obszar dotyku z oryginału: stuknięcie = klik, przesunięcie palcem > próg (w pikselach CSS) = gest.
    public sealed class OriginalHit : MonoBehaviour,IPointerClickHandler,IBeginDragHandler,IDragHandler,IEndDragHandler,IPointerDownHandler,IPointerUpHandler,IPointerExitHandler
    {
        public Action Clicked;
        public Action<int> Swiped;
        public float SwipeCss=35;
        public Func<float> Units;
        // Przytrzymanie (np. WALCZ w wyborze areny): postęp 0..1, po pełnym czasie Held.
        public Action Held;
        public Action<float> Holding;
        public float HoldSeconds=.5f;
        Vector2 start;
        float holdStart=-1;
        bool heldDone;
        public void OnPointerDown(PointerEventData e){if(Held==null)return;holdStart=Time.unscaledTime;heldDone=false;Holding?.Invoke(0);}
        public void OnPointerUp(PointerEventData e){CancelHold();}
        public void OnPointerExit(PointerEventData e){CancelHold();}
        void CancelHold(){if(holdStart<0)return;holdStart=-1;if(!heldDone)Holding?.Invoke(0);}
        void Update()
        {
            if(holdStart<0||Held==null)return;
            var p=Mathf.Clamp01((Time.unscaledTime-holdStart)/Mathf.Max(.01f,HoldSeconds));Holding?.Invoke(p);
            if(p>=1){holdStart=-1;heldDone=true;Held();}
        }
        void OnDisable(){holdStart=-1;}
        public void OnPointerClick(PointerEventData e){if(!e.dragging&&!heldDone)Clicked?.Invoke();}
        public void OnBeginDrag(PointerEventData e){start=e.pressPosition;if(Swiped==null)PassDrag(e,ExecuteEvents.beginDragHandler);}
        public void OnDrag(PointerEventData e){if(Swiped==null)PassDrag(e,ExecuteEvents.dragHandler);}
        public void OnEndDrag(PointerEventData e)
        {
            if(Swiped==null){PassDrag(e,ExecuteEvents.endDragHandler);return;}
            var d=(e.position-start)/Mathf.Max(.01f,Units?.Invoke()??1);
            if(Mathf.Abs(d.x)>SwipeCss&&Mathf.Abs(d.x)>Mathf.Abs(d.y))Swiped(d.x<0?1:-1);
        }
        void PassDrag<T>(PointerEventData e,ExecuteEvents.EventFunction<T> f) where T:IEventSystemHandler
        {var parent=transform.parent;if(parent)ExecuteEvents.ExecuteHierarchy(parent.gameObject,e,f);}
    }

    // Odstęp między literami jak letter-spacing w CSS (uGUI Text go nie ma).
    // Pochylenie tekstu jak syntetyczna kursywa przeglądarki: x += 0,25 * wysokość nad linią pisma.
    public sealed class OriginalShear : BaseMeshEffect
    {
        public float Shear=.25f;
        public override void ModifyMesh(VertexHelper helper)
        {
            if(!IsActive()||helper.currentVertCount==0)return;
            var text=GetComponent<Text>();if(!text||!text.font)return;
            var lines=text.cachedTextGenerator.lines;var unit=1f/text.pixelsPerUnit;
            var ascent=text.font.fontSize>0?text.font.ascent*(float)text.fontSize/text.font.fontSize:text.fontSize*.8f;
            var vertex=new UIVertex();
            for(var i=0;i<helper.currentVertCount;i++)
            {
                helper.PopulateUIVertex(ref vertex,i);
                var character=i/4;var line=0;
                for(var l=lines.Count-1;l>=0;l--)if(lines[l].startCharIdx<=character){line=l;break;}
                var baseline=(lines.Count>0?lines[line].topY*unit:0)-ascent;
                vertex.position+=new Vector3(Shear*(vertex.position.y-baseline),0,0);helper.SetUIVertex(vertex,i);
            }
        }
    }
    public sealed class OriginalLetterSpacing : BaseMeshEffect
    {
        public float Spacing;
        public override void ModifyMesh(VertexHelper helper)
        {
            if(!IsActive()||Mathf.Abs(Spacing)<.0001f)return;
            var text=GetComponent<Text>();if(!text)return;
            var count=helper.currentVertCount/4;if(count<2)return;
            var total=Spacing*count;
            float shift=text.alignment==TextAnchor.MiddleRight||text.alignment==TextAnchor.UpperRight||text.alignment==TextAnchor.LowerRight?-total:
                text.alignment==TextAnchor.MiddleCenter||text.alignment==TextAnchor.UpperCenter||text.alignment==TextAnchor.LowerCenter?-total/2:0;
            var vertex=new UIVertex();
            for(var i=0;i<helper.currentVertCount;i++)
            {
                helper.PopulateUIVertex(ref vertex,i);vertex.position+=new Vector3(shift+Spacing*(i/4),0,0);helper.SetUIVertex(vertex,i);
            }
        }
    }

    public sealed class OriginalBar : MonoBehaviour
    {
        RectTransform mask,fill;
        Vector4 full,box;
        bool right;
        float shown=-1;
        public void Setup(RectTransform maskRect,RectTransform fillRect,JToken item,bool fromRight)
        {
            mask=maskRect;fill=fillRect;right=fromRight;var r=item["rect"];var b=item["box"]??r;
            full=new Vector4((float)r[0],(float)r[1],(float)r[2],(float)r[3]);box=new Vector4((float)b[0],(float)b[1],(float)b[2],(float)b[3]);
            fill.anchorMin=fill.anchorMax=fill.pivot=new Vector2(0,1);fill.sizeDelta=new Vector2(full.z,full.w);Set(1);
        }
        public void Set(float fraction)
        {
            fraction=Mathf.Clamp01(fraction);if(Mathf.Abs(fraction-shown)<.0005f)return;shown=fraction;
            // widoczny fragment: od lewej krawędzi obrazu do końca wypełnienia (albo lustrzanie od prawej)
            var left=right?(fraction>=1?full.x:box.x+box.z*(1-fraction)):full.x;
            var end=right?full.x+full.z:(fraction>=1?full.x+full.z:box.x+box.z*fraction);
            if(fraction<=0){left=full.x;end=full.x;}
            mask.anchoredPosition=new Vector2(left,-full.y);mask.sizeDelta=new Vector2(Mathf.Max(0,end-left),full.w);
            fill.anchoredPosition=new Vector2(full.x-left,0);
        }
    }

    // Wygląd przycisku walki: obraz zwykły / wciśnięty z oryginału (klasa .active w CSS).
    public sealed class OriginalPress : MonoBehaviour
    {
        TouchFightButton button;
        RawImage idle,pressed;
        public RawImage Idle=>idle;
        public bool Forced;
        public void Setup(TouchFightButton source,RawImage normal,RawImage active){button=source;idle=normal;pressed=active;if(pressed)pressed.color=new Color(1,1,1,0);}
        void LateUpdate()
        {
            if(!pressed||!pressed.texture)return;
            var down=button&&(button.Held||Forced);pressed.color=new Color(1,1,1,down?1:0);if(idle)idle.color=new Color(1,1,1,down?0:1);
        }
        public void Show(bool value){if(idle)idle.gameObject.SetActive(value);if(pressed)pressed.gameObject.SetActive(value);gameObject.SetActive(value);}
    }
}
