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
    for(int i=0;i<limit;i++)File.WriteAllText(Segment(dir,i),"");
    Assert(e.Available(duration).Length==limit-1,"early deletion");
    Assert(Engine.DisplaySeconds(limit-1,duration)==duration&&Engine.DisplaySeconds(9,duration)==9,"timer");
    File.WriteAllText(Segment(dir,limit),"");
    var snapshot=e.Available(duration);
    Assert(snapshot.Length==duration&&snapshot.First()==Segment(dir,duration),"batch at threshold");
    Assert(Directory.GetFiles(dir).Length==duration+1,"disk after batch");
    for(int i=limit+1;i<limit+duration;i++)File.WriteAllText(Segment(dir,i),"");
    Assert(e.Available(duration).Length==limit-1,"second cycle");
    File.WriteAllText(Segment(dir,limit+duration),"");
    snapshot=e.Available(duration);
    Assert(snapshot.Length==duration&&snapshot.First()==Segment(dir,limit),"second batch");
    File.WriteAllText(Segment(dir,limit+duration+1),"");
    e.Consume(snapshot);
    var next=e.Available(duration);
    Assert(next.Length==1&&next[0]==Segment(dir,limit+duration),"lost or repeated frames");
    Assert(Directory.GetFiles(dir).Length==2,"stale segments after save");
    int retained=-1;
    var across=e.Available(duration,limit-1,n=>retained=n);
    Assert(retained==duration-1&&across.Length==1,"mode switch across history");
    for(int i=2;i<=duration+5;i++)File.WriteAllText(Segment(dir,limit+duration+i),"");
    across=e.Available(duration,duration-1,n=>retained=n);
    Assert(retained==0&&across.Length==duration&&across.First()==Segment(dir,limit+duration+5),"mode switch across active files");
    Console.WriteLine("OK "+minutes+" min: two batches, timer, save, mode changes");
   }finally{Directory.Delete(dir,true);}
  }
 }
}
