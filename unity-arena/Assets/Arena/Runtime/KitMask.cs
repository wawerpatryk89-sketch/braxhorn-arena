using System;
using System.Collections.Generic;
using UnityEngine;

namespace Braxhorn.Arena
{
    // Maska stroju (próba strojów, właściciel 2.12: „wystarczy, że kolor się zmieni ciuchów. Każdego”).
    // Które piksele tekstury to materiał stroju, a gdzie wolno zmienić akcent. Działa dla każdego zawodnika z Tripo.
    // Atlas z Tripo to setki małych wysp UV; sam kolor nie odróżni ciemnej sierści/skóry od czarnego materiału:
    //  - przebieg 15: głowa i ogon przemalowane; przebieg 19: czarne plamy na spodenkach i ochraniaczach
    //    (ciemny materiał z ciepłym odcieniem brany za skórę).
    // Teraz:
    //  1. głowa, szyja nad kołnierzem i ogon wykluczone po trójkątach siatki (dominująca kość + położenie);
    //  2. wyspy UV (zgrzane po UV) z małym udziałem skóry uczą „kolor materiału”, wyspy skórne uczą „kolor skóry”
    //     (histogram RGB 16^3 tej samej tekstury);
    //  3. piksel = materiał, gdy pół na pół: jego wygładzona (5x5) ocena i średnia ocena całej jego wyspy mówią „materiał”;
    //  4. akcenty (zielone) i białe logo osobno; maska rozlana 2 px w szczeliny między wyspami (bez ciemnych szwów).
    // Sprawdzone przed wdrożeniem renderem programowym pozy wiązania (scratchpad kittools/classify6.py, render.py).
    // Wynik: R = materiał (0/1), G = obszar stroju (akcenty dozwolone). 1024x1024, shader próbkuje liniowo.
    public static class KitMask
    {
        public const int Size=1024;
        public static Texture2D Build(Texture source,SkinnedMeshRenderer renderer)
        {
            var mesh=renderer?renderer.sharedMesh:null;
            if(!mesh||!source||!mesh.isReadable){Debug.Log("ARENA_KITS maska: brak siatki do odczytu");return null;}
            var uv=mesh.uv;var tris=mesh.triangles;var pos=mesh.vertices;var weights=mesh.boneWeights;var bones=renderer.bones;
            if(uv==null||uv.Length!=pos.Length||weights==null||weights.Length!=pos.Length)return null;
            const int N=Size;
            var rt=RenderTexture.GetTemporary(N,N,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            Graphics.Blit(source,rt);
            var previous=RenderTexture.active;RenderTexture.active=rt;
            var read=new Texture2D(N,N,TextureFormat.RGBA32,false,false);read.ReadPixels(new Rect(0,0,N,N),0,0);read.Apply(false);
            RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);
            var px=read.GetPixels32();UnityEngine.Object.Destroy(read);
            var names=new string[bones.Length];for(var i=0;i<bones.Length;i++)names[i]=bones[i]?bones[i].name:"";
            var mask=Compute(px,uv,tris,pos,weights,names,mesh.bounds);
            var tex=new Texture2D(N,N,TextureFormat.RGBA32,false,true){name="Kit mask",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            tex.SetPixels32(mask);tex.Apply(false,false);return tex;
        }
        // Czysta część (bez API silnika) - do sprawdzania poza Unity.
        public static Color32[] Compute(Color32[] px,Vector2[] uv,int[] tris,Vector3[] pos,BoneWeight[] weights,string[] boneNames,Bounds b)
        {
            const int N=Size;
            // wyspy UV: wierzchołki zgrzane po UV (szwy UV rozdzielają wyspy)
            var weld=new Dictionary<long,int>(uv.Length);var vid=new int[uv.Length];
            for(var i=0;i<uv.Length;i++){var key=((long)Mathf.RoundToInt(uv[i].x*1e5f)<<32)^(uint)Mathf.RoundToInt(uv[i].y*1e5f);if(!weld.TryGetValue(key,out var id)){id=weld.Count;weld.Add(key,id);}vid[i]=id;}
            var parent=new int[weld.Count];for(var i=0;i<parent.Length;i++)parent[i]=i;
            int Find(int x){while(parent[x]!=x){parent[x]=parent[parent[x]];x=parent[x];}return x;}
            for(var t=0;t+2<tris.Length;t+=3){var a=Find(vid[tris[t]]);foreach(var o in new[]{vid[tris[t+1]],vid[tris[t+2]]}){var r=Find(o);if(r!=a)parent[r]=a;}}
            var chartOf=new Dictionary<int,int>();

            // kości: głowa / szyja
            var kind=new byte[boneNames.Length];
            for(var i=0;i<boneNames.Length;i++){var n=boneNames[i]??"";kind[i]=(byte)(n.EndsWith("Head")||n.EndsWith("HeadTop_End")?1:n.EndsWith("Neck")?2:0);}
            var H=b.size.y;var y0=b.min.y;var xc=b.center.x;
            var label=new int[N*N];for(var i=0;i<label.Length;i++)label[i]=-1;
            var excluded=new bool[N*N];
            var sum=new float[boneNames.Length];var touched=new int[12];
            for(var t=0;t+2<tris.Length;t+=3)
            {
                int i0=tris[t],i1=tris[t+1],i2=tris[t+2];
                var n=0;var best=-1;
                void Add(int bone,float weight){if(bone<0||bone>=sum.Length||weight<=0)return;if(sum[bone]==0)touched[n++]=bone;sum[bone]+=weight;if(best<0||sum[bone]>sum[best])best=bone;}
                foreach(var v in new[]{i0,i1,i2}){var w=weights[v];Add(w.boneIndex0,w.weight0);Add(w.boneIndex1,w.weight1);Add(w.boneIndex2,w.weight2);Add(w.boneIndex3,w.weight3);}
                for(var k=0;k<n;k++)sum[touched[k]]=0;
                var c=(pos[i0]+pos[i1]+pos[i2])/3;
                var head=best>=0&&kind[best]==1;var neck=best>=0&&kind[best]==2;
                var tail=Mathf.Abs(c.x-xc)<.035f*H&&c.y>y0+.08f*H&&c.y<y0+.36f*H;
                var root=Find(vid[i0]);if(!chartOf.TryGetValue(root,out var chart)){chart=chartOf.Count;chartOf.Add(root,chart);}
                var ex=head||neck&&c.y>y0+.84f*H||tail;
                Raster(uv[i0]*N,uv[i1]*N,uv[i2]*N,N,p=>{label[p]=chart;if(ex)excluded[p]=true;});
            }
            var charts=chartOf.Count;

            // cechy pikseli (wartości gamma)
            var acc=new bool[N*N];var skin=new bool[N*N];var bright=new bool[N*N];var bin=new int[N*N];
            for(var i=0;i<px.Length;i++)
            {
                var p=px[i];float r=p.r/255f,g=p.g/255f,bl=p.b/255f;var mx=Mathf.Max(r,Mathf.Max(g,bl));var mn=Mathf.Min(r,Mathf.Min(g,bl));
                var s=mx>0?(mx-mn)/mx:0;var d=Mathf.Max(mx-mn,1e-6f);
                var h=(mx==r?((g-bl)/d+6)%6:mx==g?(bl-r)/d+2:(r-g)/d+4)/6;
                acc[i]=h>.17f&&h<.5f&&s>.35f&&mx>.2f;
                skin[i]=h<.12f&&s>.22f&&mx>.12f;
                bright[i]=mx>.55f&&s<.18f;
                bin[i]=Mathf.Min(15,p.r*16/255)*256+Mathf.Min(15,p.g*16/255)*16+Mathf.Min(15,p.b*16/255);
            }
            var logo=Dilate(Erode(bright,N),N);
            bool Region(int i)=>label[i]>=0&&!excluded[i];
            bool Other(int i)=>!acc[i]&&!logo[i];
            // udział skóry w wyspie
            var count=new float[charts];var skinCount=new float[charts];
            for(var i=0;i<label.Length;i++)if(Region(i)){count[label[i]]++;if(skin[i])skinCount[label[i]]++;}
            var share=new float[charts];for(var c=0;c<charts;c++)share[c]=count[c]>0?skinCount[c]/count[c]:0;
            // model kolorów: pewne wyspy materiałowe (<10% skóry) i skórne (>60%)
            var hf=new double[4096];var hs=new double[4096];
            for(var i=0;i<label.Length;i++)if(Region(i)&&Other(i)){var sh=share[label[i]];if(sh<.1f)hf[bin[i]]++;else if(sh>.6f)hs[bin[i]]++;}
            double tf=0,ts=0;for(var k=0;k<4096;k++){hf[k]+=.5;hs[k]+=.5;tf+=hf[k];ts+=hs[k];}
            var post=new float[N*N];
            for(var i=0;i<post.Length;i++){var pf=hf[bin[i]]/tf;var ps=hs[bin[i]]/ts;post[i]=(float)(pf/(pf+ps));}
            post=BoxF(post,N,2);
            var chartPost=new float[charts];
            for(var i=0;i<label.Length;i++)if(Region(i))chartPost[label[i]]+=post[i];
            for(var c=0;c<charts;c++)chartPost[c]=count[c]>0?chartPost[c]/count[c]:0;
            var fabric=new bool[N*N];var area=new bool[N*N];
            for(var i=0;i<label.Length;i++)
            {
                if(!Region(i))continue;area[i]=true;
                fabric[i]=Other(i)&&.5f*post[i]+.5f*chartPost[label[i]]>.5f;
            }
            // rozlanie 2 px w szczeliny (tylko tam, gdzie nie ma żadnej wyspy)
            for(var pass=0;pass<2;pass++){var f2=(bool[])fabric.Clone();var a2=(bool[])area.Clone();
                for(var y=1;y<N-1;y++)for(var x=1;x<N-1;x++){var i=y*N+x;if(label[i]>=0)continue;
                    for(var dy=-1;dy<=1;dy++)for(var dx=-1;dx<=1;dx++){var j=i+dy*N+dx;if(fabric[j])f2[i]=true;if(area[j])a2[i]=true;}}
                fabric=f2;area=a2;}
            var mask=new Color32[N*N];
            for(var i=0;i<mask.Length;i++)if(area[i]||fabric[i])mask[i]=new Color32((byte)(fabric[i]?255:0),(byte)(area[i]?255:0),0,255);
            return mask;
        }
        static void Raster(Vector2 a,Vector2 b,Vector2 c,int N,Action<int> set)
        {
            var minX=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x))));var maxX=Mathf.Min(N-1,Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x))));
            var minY=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y))));var maxY=Mathf.Min(N-1,Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y))));
            var area=(b.x-a.x)*(c.y-a.y)-(c.x-a.x)*(b.y-a.y);if(Mathf.Abs(area)<1e-9f)return;
            for(var y=minY;y<=maxY;y++)for(var x=minX;x<=maxX;x++)
            {
                float px=x+.5f,py=y+.5f;
                var w0=((b.x-px)*(c.y-py)-(c.x-px)*(b.y-py))/area;var w1=((c.x-px)*(a.y-py)-(a.x-px)*(c.y-py))/area;var w2=1-w0-w1;
                // lekki zapas na krawędzi, żeby szwy wysp nie zostały dziurawe
                if(w0>=-.02f&&w1>=-.02f&&w2>=-.02f)set(y*N+x);
            }
        }
        static bool[] Erode(bool[] m,int N){var o=new bool[m.Length];for(var y=1;y<N-1;y++)for(var x=1;x<N-1;x++){var all=true;for(var dy=-1;dy<=1&&all;dy++)for(var dx=-1;dx<=1;dx++)if(!m[(y+dy)*N+x+dx]){all=false;break;}o[y*N+x]=all;}return o;}
        static bool[] Dilate(bool[] m,int N){var o=new bool[m.Length];for(var y=1;y<N-1;y++)for(var x=1;x<N-1;x++){var any=false;for(var dy=-1;dy<=1&&!any;dy++)for(var dx=-1;dx<=1;dx++)if(m[(y+dy)*N+x+dx]){any=true;break;}o[y*N+x]=any;}return o;}
        // średnia w oknie (2r+1)^2 przez obraz całkowy
        static float[] BoxF(float[] m,int N,int r)
        {
            var I=new double[(N+1)*(N+1)];
            for(var y=0;y<N;y++){double row=0;for(var x=0;x<N;x++){row+=m[y*N+x];I[(y+1)*(N+1)+x+1]=I[y*(N+1)+x+1]+row;}}
            var o=new float[N*N];
            for(var y=0;y<N;y++)for(var x=0;x<N;x++)
            {
                int x0=Mathf.Max(0,x-r),x1=Mathf.Min(N,x+r+1),ya=Mathf.Max(0,y-r),yb=Mathf.Min(N,y+r+1);
                o[y*N+x]=(float)((I[yb*(N+1)+x1]-I[ya*(N+1)+x1]-I[yb*(N+1)+x0]+I[ya*(N+1)+x0])/((x1-x0)*(yb-ya)));
            }
            return o;
        }
    }
}
