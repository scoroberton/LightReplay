using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Diagnostics;
using System.Web.Script.Serialization;
[assembly:AssemblyVersion("1.1.1.0")]
[assembly:AssemblyFileVersion("1.1.1.0")]
public sealed class ReleaseInfo {
 public string version {get;set;}
 public string sha256 {get;set;}
 public long bytes {get;set;}
 public static readonly Version Current=typeof(ReleaseInfo).Assembly.GetName().Version;
 const string Root="https://github.com/scoroberton/LightReplay/releases/";
 sealed class Client:WebClient {
  static Client(){if(ServicePointManager.SecurityProtocol!=(SecurityProtocolType)0)ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;}
  protected override WebRequest GetWebRequest(Uri uri){
   var r=(HttpWebRequest)base.GetWebRequest(uri);
   r.Timeout=60000;r.ReadWriteTimeout=60000;r.UserAgent="LightReplay/"+Current.ToString(3);
   return r;
  }
 }
 public static ReleaseInfo Latest(){
  using(var client=new Client()){
   var data=client.DownloadString(Root+"latest/download/update.json");
   var info=new JavaScriptSerializer().Deserialize<ReleaseInfo>(data);
   Version parsed;
   if(info==null||!Version.TryParse(info.version,out parsed)||parsed.Build<0||parsed.Revision!=-1||parsed.ToString(3)!=info.version||info.sha256==null||info.sha256.Length!=64||info.bytes<1||info.bytes>300000000)throw new InvalidDataException("Некорректное описание релиза.");
   return info;
  }
 }
 public bool Newer(){return new Version(version)>Current;}
 public bool Valid(string path){
  using(var f=File.OpenRead(path))using(var h=SHA256.Create()){
   return f.Length==bytes&&String.Equals(BitConverter.ToString(h.ComputeHash(f)).Replace("-",""),sha256,StringComparison.OrdinalIgnoreCase);
  }
 }
 public string Download(){
  string dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"LightReplay-"+Guid.NewGuid().ToString("N"))).FullName;
  string path=Path.Combine(dir,"LightReplay-Setup.exe");
  try{
   using(var c=new Client())c.DownloadFile(Root+"download/v"+version+"/LightReplay-Setup.exe",path);
   if(!Valid(path))throw new InvalidDataException("Контрольная сумма установщика не совпала.");
   return path;
  }catch{if(File.Exists(path))File.Delete(path);throw;}
 }
}

partial class App {
 LinkLabel update;
 ReleaseInfo available;
 bool checking;
 Timer updateClock=new Timer{Interval=6*60*60*1000};
 void SetupUpdates(){
  update=new LinkLabel{Left=79,Top=49,Width=194,Height=23,Text="v"+ReleaseInfo.Current.ToString(3)+"  •  Обновления",Font=Face(14,true),LinkColor=Glass.C(0xD4C9FF),ActiveLinkColor=mint,LinkBehavior=LinkBehavior.HoverUnderline,BackColor=BackColor};
  update.BackgroundImage=backdrop.Clone(update.Bounds,backdrop.PixelFormat);
  update.LinkClicked+=(s,e)=>CheckUpdate(true);
  Controls.Add(update);update.BringToFront();
  hint.SetToolTip(update,"Проверить обновления на GitHub");
  updateClock.Tick+=(s,e)=>CheckUpdate(false);
  FormClosed+=(s,e)=>updateClock.Dispose();
 }
 async void CheckUpdate(bool interactive){
  if(test||IsDisposed)return;
  if(checking){if(interactive)Notify("Проверка обновлений уже выполняется.");return;}
  checking=true;
  try{
   if(interactive)update.Text="Проверяю…";
   var release=await Task.Run(()=>ReleaseInfo.Latest());
   if(IsDisposed)return;
   bool first=available==null||available.version!=release.version;
   available=release.Newer()?release:null;
   if(available==null){
    if(interactive)Notify("Установлена актуальная версия "+ReleaseInfo.Current.ToString(3)+".");
    return;
   }
   if(!interactive){
    if(first)tray.ShowBalloonTip(4500,"LightReplay","Доступна версия "+release.version+". Нажмите «Обновить» в окне приложения.",ToolTipIcon.Info);
    return;
   }
   if(engine!=null||manual!=null||busy){Notify("Остановите буфер и запись перед обновлением.");return;}
   if(MessageBox.Show(this,"Скачать версию "+release.version+" с GitHub и открыть установщик? LightReplay закроется. Настройки останутся в папке программы.","Обновление LightReplay",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
   update.Text="Загружаю…";
   string file=await Task.Run(()=>release.Download());
   if(IsDisposed)return;
   if(engine!=null||manual!=null||busy){File.Delete(file);Notify("Запись продолжается. Повторите обновление после остановки.");return;}
   Process.Start(new ProcessStartInfo(file,"/D="+Application.StartupPath){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(file)});
   ExitApp();
  }catch(Exception ex){if(interactive&&!IsDisposed)MessageBox.Show(this,"Не удалось проверить или загрузить обновление.\n"+ex.Message,"LightReplay");}
  finally{
   checking=false;
   if(!IsDisposed){
    update.LinkColor=available==null?Glass.C(0xD4C9FF):mint;
    update.Text=available==null?"v"+ReleaseInfo.Current.ToString(3)+"  •  Обновления":"● Обновить до "+available.version;
   }
  }
 }
}
