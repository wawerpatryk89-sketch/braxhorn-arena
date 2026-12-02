using System;
using System.IO;
using Braxhorn.Arena.Domain;
using Newtonsoft.Json.Linq;

static class MediaParityRunner
{
    internal static void Run(string root)
    {
        var cases=JArray.Parse(File.ReadAllText(Path.Combine(root,"media-reference.json")));
        foreach(var c in cases)
        {
            var geometry=new MediaGeometry((double)c["width"],(double)c["height"],(double)c["aspect"],(double)c["ground"],(bool)c["contain"]);
            if(Math.Abs(geometry.Floor-(double)c["floor"])>1e-8)throw new Exception("Original arena floor mismatch: "+c["id"]);
            if(Math.Abs(geometry.Left*2+geometry.Width-(double)c["width"])>1e-8||Math.Abs(geometry.Top*2+geometry.Height-(double)c["height"])>1e-8)throw new Exception("Media is not centered");
        }
        if(MediaGeometry.LoopBlend(1,10)!=0||MediaGeometry.LoopBlend(10,10)!=1||Math.Abs(MediaGeometry.LoopBlend(9.775,10)-.5)>1e-8)throw new Exception("Loop cross-fade endpoints/midpoint changed");
        var rejected=false;try{new MediaGeometry(1920,1080,double.NaN,.81,false);}catch(ArgumentOutOfRangeException){rejected=true;}if(!rejected)throw new Exception("Invalid arena aspect accepted");
        Console.WriteLine("PASS "+cases.Count+" original arena floor/crop cases plus loop and invalid-input edges. Video/GPU playback remains untested.");
    }
}
