using System;
using System.IO;
using System.Linq;
class BufferTests {
 static void Assert(bool ok,string reason){if(!ok)throw new Exception(reason);}
 static string Segment(string dir,int n){return Path.Combine(dir,n.ToString("D8")+".ts");}
 static void Main(){
  foreach(int minutes in new[]{1,2,5,20}){
   var dir=Path.Combine(Path.GetTempPath(),"LightReplay-test-"+Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(dir);
   try{
    int duration=minutes*60,limit=Engine.BufferLimit(duration);
    var e=new Engine{dir=dir};
    for(int i=0;i<=limit+17;i++)File.WriteAllText(Segment(dir,i),"");
    var snapshot=e.Available(limit);
    Assert(snapshot.Length==duration*2&&snapshot.First()==Segment(dir,17),"expiration");
    Assert(Directory.GetFiles(dir).Length==limit+1,"disk bound");
    var clip=Engine.ClipTail(snapshot,duration);
    Assert(clip.Length==duration&&clip.First()==Segment(dir,17+duration)&&clip.Last()==Segment(dir,16+limit),"wrong tail");
    Assert(Engine.ClipTail(clip.Take(9).ToArray(),duration).Length==9,"short clip");
    // Simulate another segment arriving while the selected clip is being saved.
    File.WriteAllText(Segment(dir,18+limit),"");
    e.Consume(snapshot);
    var next=e.Available(limit);
    Assert(next.Length==1&&next[0]==Segment(dir,17+limit),"lost or repeated frames");
    Assert(Directory.GetFiles(dir).Length==2,"stale segments after save");
    Console.WriteLine("OK: "+minutes+" min clip, "+limit+" seconds retained, 1 new segment preserved");
   }finally{Directory.Delete(dir,true);}
  }
 }
}
