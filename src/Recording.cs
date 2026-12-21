using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
partial class App {
 Engine manual;
 Button startRecord,endRecord;
 Timer recordTimer=new Timer(){Interval=500};
 string recording,bufferText="Выключено";
 DateTime began;
 Icon red;
 void SetupRecording(){
  red=LibraryIcon(Glyph.Red);
  startRecord=ActionButton("Начать запись",28,613,(s,e)=>BeginRecord());
  endRecord=ActionButton("Завершить запись",249,613,(s,e)=>EndRecord(false));
  startRecord.ForeColor=Color.LightSalmon;
  recordTimer.Tick+=(s,e)=>{
   if(manual==null)return;
   try{
    if(manual.proc.HasExited||manual.error!=null){EndRecord(true);return;}
    var root=Path.GetPathRoot(recording);
    if(root.Length==3&&new DriveInfo(root).AvailableFreeSpace<300000000){EndRecord(true);return;}
    State(bufferText);
   }catch{EndRecord(true);}
  };
 }
 void BeginRecord(){
  if(!ready||manual!=null||editing>=0)return;
  try{
   Directory.CreateDirectory(folder);
   recording=Path.Combine(folder,"Record-"+DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff")+".mp4");
   manual=new Engine();
   manual.Start(fps.SelectedIndex==0?30:60,rates[quality.SelectedIndex],size.SelectedIndex==1,test,Selected(),recording);
   began=DateTime.Now;recordTimer.Start();State(bufferText);
   Notify("Идёт запись. Остановить — "+KeyText(3)+".");
  }catch(Exception ex){if(manual!=null)EndRecord(true);Notify(ex.Message);}
 }
 void EndRecord(bool interrupted){
  if(manual==null)return;
  recordTimer.Stop();
  var rec=manual;manual=null;
  rec.Stop(true);
  try{
   bool ok=!interrupted&&rec.proc!=null&&rec.proc.HasExited&&rec.proc.ExitCode==0&&File.Exists(recording)&&new FileInfo(recording).Length>1500;
   Notify(ok?"Запись сохранена • "+Path.GetFileName(recording):"Запись прервана. Проверьте файл в папке записи.");
  }catch{Notify("Не удалось проверить файл записи.");}
  Cleanup(rec.dir);State(bufferText);
 }
}

