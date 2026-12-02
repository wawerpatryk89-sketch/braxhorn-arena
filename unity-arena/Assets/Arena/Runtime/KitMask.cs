using UnityEngine;

namespace Braxhorn.Arena
{
    // Maska stroju (próba strojów, właściciel 2.12): które piksele tekstury to materiał stroju, a gdzie wolno zmienić akcent.
    // Atlas z Tripo to setki małych wysp - sam kolor nie odróżni czarnej sierści głowy od czarnego materiału
    // (przebieg 15: głowa i ogon przemalowane, plamki na białym). Dlatego:
    //  - głowa, szyja nad kołnierzem i ogon wykluczone po trójkątach siatki (dominująca kość + położenie),
    //  - materiał = ciemny, mało nasycony piksel, którego sąsiedztwo 9x9 też jest materiałem, a nie skórą,
    //  - białe logo (spójny jasny kształt) zostaje.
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
            var px=read.GetPixels32();Object.Destroy(read);
            // kości: głowa / szyja
            var kind=new byte[bones.Length];
            for(var i=0;i<bones.Length;i++){var n=bones[i]?bones[i].name:"";kind[i]=(byte)(n.EndsWith("Head")||n.EndsWith("HeadTop_End")?1:n.EndsWith("Neck")?2:0);}
            var b=mesh.bounds;var H=b.size.y;var y0=b.min.y;var xc=b.center.x;
            var covered=new bool[N*N];var excluded=new bool[N*N];
            var sum=new float[bones.Length];var touched=new int[12];
            for(var t=0;t+2<tris.Length;t+=3)
            {
                int i0=tris[t],i1=tris[t+1],i2=tris[t+2];
                // dominująca kość trójkąta (suma wag 3 wierzchołków)
                var n=0;var best=-1;
                void Add(int bone,float weight){if(bone<0||bone>=sum.Length||weight<=0)return;if(sum[bone]==0)touched[n++]=bone;sum[bone]+=weight;if(best<0||sum[bone]>sum[best])best=bone;}
                foreach(var v in new[]{i0,i1,i2}){var w=weights[v];Add(w.boneIndex0,w.weight0);Add(w.boneIndex1,w.weight1);Add(w.boneIndex2,w.weight2);Add(w.boneIndex3,w.weight3);}
                for(var k=0;k<n;k++)sum[touched[k]]=0;
                var c=(pos[i0]+pos[i1]+pos[i2])/3;
                var head=best>=0&&kind[best]==1;var neck=best>=0&&kind[best]==2;
                var tail=Mathf.Abs(c.x-xc)<.035f*H&&c.y>y0+.08f*H&&c.y<y0+.36f*H;
                Raster(uv[i0]*N,uv[i1]*N,uv[i2]*N,head||neck&&c.y>y0+.84f*H||tail?excluded:covered,N);
            }
            // klasy pikseli (wartości gamma)
            var acc=new bool[N*N];var skin=new bool[N*N];var dark=new bool[N*N];var bright=new bool[N*N];
            for(var i=0;i<px.Length;i++)
            {
                var p=px[i];float r=p.r/255f,g=p.g/255f,bl=p.b/255f;var mx=Mathf.Max(r,Mathf.Max(g,bl));var mn=Mathf.Min(r,Mathf.Min(g,bl));
                var s=mx>0?(mx-mn)/mx:0;var d=Mathf.Max(mx-mn,1e-6f);
                var h=(mx==r?((g-bl)/d+6)%6:mx==g?(bl-r)/d+2:(r-g)/d+4)/6;
                acc[i]=h>.17f&&h<.5f&&s>.35f&&mx>.2f;
                skin[i]=h<.12f&&s>.22f&&mx>.12f;
                dark[i]=s<.3f&&mx<.45f&&!skin[i];
                bright[i]=mx>.55f&&s<.18f;
            }
            var logo=Dilate(Erode(bright,N),N);
            var nearDark=Box(dark,N,4);var nearSkin=Box(skin,N,4);
            var mask=new Color32[N*N];
            for(var i=0;i<mask.Length;i++)
            {
                var region=covered[i]&&!excluded[i];if(!region)continue;
                var fabric=!acc[i]&&!logo[i]&&nearDark[i]>.5f&&nearSkin[i]<.35f;
                mask[i]=new Color32((byte)(fabric?255:0),255,0,255);
            }
            var tex=new Texture2D(N,N,TextureFormat.RGBA32,false,true){name="Kit mask",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            tex.SetPixels32(mask);tex.Apply(false,false);return tex;
        }
        static void Raster(Vector2 a,Vector2 b,Vector2 c,bool[] target,int N)
        {
            var minX=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,Mathf.Min(b.x,c.x))));var maxX=Mathf.Min(N-1,Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x))));
            var minY=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,Mathf.Min(b.y,c.y))));var maxY=Mathf.Min(N-1,Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y))));
            var area=(b.x-a.x)*(c.y-a.y)-(c.x-a.x)*(b.y-a.y);if(Mathf.Abs(area)<1e-9f)return;
            for(var y=minY;y<=maxY;y++)for(var x=minX;x<=maxX;x++)
            {
                float px=x+.5f,py=y+.5f;
                var w0=((b.x-px)*(c.y-py)-(c.x-px)*(b.y-py))/area;var w1=((c.x-px)*(a.y-py)-(a.x-px)*(c.y-py))/area;var w2=1-w0-w1;
                // lekki zapas na krawędzi, żeby szwy wysp nie zostały dziurawe
                if(w0>=-.02f&&w1>=-.02f&&w2>=-.02f)target[y*N+x]=true;
            }
        }
        static bool[] Erode(bool[] m,int N){var o=new bool[m.Length];for(var y=1;y<N-1;y++)for(var x=1;x<N-1;x++){var all=true;for(var dy=-1;dy<=1&&all;dy++)for(var dx=-1;dx<=1;dx++)if(!m[(y+dy)*N+x+dx]){all=false;break;}o[y*N+x]=all;}return o;}
        static bool[] Dilate(bool[] m,int N){var o=new bool[m.Length];for(var y=1;y<N-1;y++)for(var x=1;x<N-1;x++){var any=false;for(var dy=-1;dy<=1&&!any;dy++)for(var dx=-1;dx<=1;dx++)if(m[(y+dy)*N+x+dx]){any=true;break;}o[y*N+x]=any;}return o;}
        // średnia w oknie (2r+1)^2 przez obraz całkowy
        static float[] Box(bool[] m,int N,int r)
        {
            var I=new int[(N+1)*(N+1)];
            for(var y=0;y<N;y++){var row=0;for(var x=0;x<N;x++){row+=m[y*N+x]?1:0;I[(y+1)*(N+1)+x+1]=I[y*(N+1)+x+1]+row;}}
            var o=new float[N*N];
            for(var y=0;y<N;y++)for(var x=0;x<N;x++)
            {
                int x0=Mathf.Max(0,x-r),x1=Mathf.Min(N,x+r+1),y0=Mathf.Max(0,y-r),y1=Mathf.Min(N,y+r+1);
                o[y*N+x]=(I[y1*(N+1)+x1]-I[y0*(N+1)+x1]-I[y1*(N+1)+x0]+I[y0*(N+1)+x0])/(float)((x1-x0)*(y1-y0));
            }
            return o;
        }
    }
}
