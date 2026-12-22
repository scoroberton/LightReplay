using System;
using System.IO;
using System.Threading.Tasks;
class Test {
 static void Main(){
 Console.WriteLine("DXGI index "+Engine.Primary());
 var audio=new NAudio.Wave.WasapiLoopbackCapture();
 Console.WriteLine(audio.WaveFormat.Encoding+" "+audio.WaveFormat);audio.Dispose();
 string dir=Path.Combine(Engine.Root,"test-"+Guid.NewGuid().ToString("N"));
 Directory.CreateDirectory(dir); Console.WriteLine(dir);
 using(var p=Engine.Run(dir,Engine.Args("testsrc2=size=2560x1080:rate=30",96000,8,30,12))){
 var errs=p.StandardError.ReadToEndAsync();
 var b=new byte[3072000];
 for(int i=0;i<96000;i++)Buffer.BlockCopy(BitConverter.GetBytes((float)(.25*Math.Sin(2*Math.PI*440*i/96000))),0,b,i*32,4);
 try{for(int j=0;j<65;j++)p.StandardInput.BaseStream.Write(b,0,b.Length);}catch(IOException){}
 p.StandardInput.Close();p.WaitForExit();Console.WriteLine(errs.Result);
 if(p.ExitCode!=0)Environment.Exit(1);
 }
 var files=Engine.ClipTail(new Engine{dir=dir}.Available(60),60);Console.WriteLine(files.Length+" "+files[0]);
 Engine.Save(files,Path.Combine(dir,"result.mp4"));
 }
}
