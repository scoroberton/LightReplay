using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using NAudio.Wave;

class Engine {
  public static readonly string Root=Storage();
 static string Storage(){
  try{var d=new DriveInfo("D");if(d.IsReady&&d.DriveType==DriveType.Fixed&&d.DriveFormat=="NTFS")return @"D:\LightReplay";}catch{}
  return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"LightReplay");
 }
 public static string FF=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe");
 public static Process Run(string dir,string args){
  var si=new ProcessStartInfo(FF,"-hide_banner -loglevel error -nostdin "+args);
  si.WorkingDirectory=dir; si.UseShellExecute=false; si.CreateNoWindow=true;
  si.RedirectStandardInput=true; si.RedirectStandardError=true;
  return Process.Start(si);
 }
 public static string Args(string source,int hz,int channels,int fps,int rate){
  return "-probesize 32 -analyzeduration 0 -f f32le -ar "+hz+" -ac "+channels+" -i pipe:0 -filter_complex \""+source+"[v]\" -map \"[v]\" -map 0:a -c:v h264_nvenc -preset p2 -tune ll -rc cbr -b:v "+rate+"M -bufsize "+rate+"M -bf 0 -g "+fps+" -r "+fps+" -fps_mode cfr -c:a aac -ac 2 -ar 48000 -b:a 160k -shortest -f segment -segment_time 1 -segment_format mpegts %08d.ts";
 }
 public static string[] Files(string dir,int keep){
  var files=Directory.GetFiles(dir,"????????.ts").OrderBy(x=>x).ToArray();
  int drop=Math.Max(0,files.Length-keep-1);
  foreach(var file in files.Take(drop)) File.Delete(file);
  return files.Skip(drop).Take(keep).Take(Math.Max(0,files.Length-drop-1)).ToArray();
 }
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool CreateHardLink(string name,string target,IntPtr security);
 public static void Save(string[] files,string dest,Action pinned=null){
  string dir=Path.Combine(Path.GetDirectoryName(files[0]),"save");
  Directory.CreateDirectory(dir);
  try{
   foreach(string f in files) if(!CreateHardLink(Path.Combine(dir,Path.GetFileName(f)),f,IntPtr.Zero)) throw new IOException("Не удалось закрепить буфер на диске буфера");
   if(pinned!=null)pinned();
   File.WriteAllLines(Path.Combine(dir,"list.txt"),files.Select(f=>"file "+Path.GetFileName(f)),System.Text.Encoding.ASCII);
   using(var p=Run(dir,"-f concat -i list.txt -map 0:v -map 0:a -c copy -bsf:a aac_adtstoasc clip.mp4")){
    string err=p.StandardError.ReadToEnd(); p.WaitForExit();
    if(p.ExitCode!=0) throw new IOException(err);
   }
      string clip=Path.Combine(dir,"clip.mp4");
   if(String.Equals(Path.GetPathRoot(dest),Path.GetPathRoot(dir),StringComparison.OrdinalIgnoreCase)) File.Move(clip,dest);
   else{
    string temp=dest+"."+Guid.NewGuid().ToString("N")+".part";
    try{File.Copy(clip,temp);File.Move(temp,dest);}finally{if(File.Exists(temp))File.Delete(temp);}
   }
  } finally {Directory.Delete(dir,true);}
 }
 // IDXGIFactory::EnumAdapters, IDXGIAdapter::EnumOutputs, IDXGIOutput::GetDesc
 [DllImport("dxgi.dll")] static extern int CreateDXGIFactory(ref Guid iid,out IntPtr factory);
 delegate int EnumItem(IntPtr self,uint n,out IntPtr item);
 delegate int Describe(IntPtr self,IntPtr data);
 static Delegate Slot(IntPtr obj,int i,Type type){return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj),i*IntPtr.Size),type);}
 public static int Primary(){
  Guid id=new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369");
  IntPtr factory=IntPtr.Zero,adapter=IntPtr.Zero,data=Marshal.AllocHGlobal(128);
  try{
   Marshal.ThrowExceptionForHR(CreateDXGIFactory(ref id,out factory));
   Marshal.ThrowExceptionForHR(((EnumItem)Slot(factory,7,typeof(EnumItem)))(factory,0,out adapter));
   for(uint i=0;i<32;i++){
    IntPtr output;
    if(((EnumItem)Slot(adapter,7,typeof(EnumItem)))(adapter,i,out output)!=0) break;
    try{
     Marshal.ThrowExceptionForHR(((Describe)Slot(output,7,typeof(Describe)))(output,data));
     if(Marshal.PtrToStringUni(data)==Screen.PrimaryScreen.DeviceName)return (int)i;
    }finally{Marshal.Release(output);}
   }
   throw new Exception("Основной экран не найден на первом адаптере.");
  } finally {Marshal.FreeHGlobal(data);if(adapter!=IntPtr.Zero)Marshal.Release(adapter);if(factory!=IntPtr.Zero)Marshal.Release(factory);}
 }
 public Process proc;
 public volatile bool stopping;
 public volatile string error;
 public string dir;
 System.Collections.Generic.List<Track> tracks=new System.Collections.Generic.List<Track>();
 public void Start(int fps,int rate,bool fullHD,bool test,NAudio.CoreAudioApi.MMDevice[] devices,string output=null){
  int idx=Primary();
  Directory.CreateDirectory(Root);
  dir=Path.Combine(Root,".buffer-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(dir);
  if(!test)foreach(var dev in devices)tracks.Add(new Track(dev,this));
  var fmt=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);
  float[] mix=new float[1920];    string source=test?"testsrc2=size=2560x1080:rate="+fps+",format=bgra,hwupload":"ddagrab=output_idx="+idx+":framerate="+fps;
  source+=",setpts=PTS-STARTPTS";
  if(fullHD)source+=",hwdownload,format=bgra,scale=1920:1080:force_original_aspect_ratio=decrease:force_divisible_by=2:flags=fast_bilinear,format=nv12,pad=1920:1080:(ow-iw)/2:(oh-ih)/2,setsar=1";
  var args=Args(source,fmt.SampleRate,fmt.Channels,fps,rate);
  if(output!=null)args=args.Substring(0,args.IndexOf("-f segment"))+"-movflags +frag_keyframe+empty_moov+default_base_moof -f mp4 \""+output+"\"";
  proc=Run(dir,(test?"-init_hw_device d3d11va=gpu -filter_hw_device gpu ":"")+args);
  proc.ErrorDataReceived+=(s,e)=>{if(!String.IsNullOrEmpty(e.Data))try{System.IO.File.WriteAllText(Path.Combine(dir,"error.log"),e.Data);}catch{}};
  proc.BeginErrorReadLine();
  foreach(var track in tracks)track.input.StartRecording();
  new Thread(()=>{
   try{
    byte[] b=new byte[fmt.SampleRate/50*fmt.BlockAlign];
    var sw=Stopwatch.StartNew();
    var stream=proc.StandardInput.BaseStream;
    for(long t=60;!stopping;t+=20){
     long delay=t-sw.ElapsedMilliseconds;
     if(delay>0)Thread.Sleep((int)delay);
     Array.Clear(mix,0,mix.Length);
     if(test){for(int i=0;i<960;i++)mix[2*i]=mix[2*i+1]=(float)(.25*Math.Sin(2*Math.PI*500*i/48000));}
     else foreach(var track in tracks)track.Mix(mix);
     for(int i=0;i<mix.Length;i++)mix[i]=Math.Max(-1f,Math.Min(1f,mix[i]));
     Buffer.BlockCopy(mix,0,b,0,b.Length);stream.Write(b,0,b.Length);
    }
   }catch(Exception e){if(!stopping)error=e.Message;}finally{try{proc.StandardInput.Close();}catch{}}
  }){IsBackground=true}.Start();
 }
 public void Stop(bool finish=false){
  stopping=true;
  if(proc!=null)try{if(!proc.HasExited&&(!finish||!proc.WaitForExit(3500)))proc.Kill();proc.WaitForExit(2000);}catch{}
  foreach(var track in tracks)try{track.input.StopRecording();track.input.Dispose();}catch{}
 }
}







