using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
partial class App:Form {
 [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mod,uint key);
 [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
 const string RevealName="LightReplay_7B832F_Reveal";
 static readonly int RevealMessage=RegisterWindowMessage(RevealName);
 delegate bool WindowVisitor(IntPtr hwnd,IntPtr data);
 [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor,IntPtr data);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetProp(IntPtr hwnd,string name,IntPtr value);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr hwnd,string name);
 [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hwnd,out int pid);
 [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l);
 protected override void OnHandleCreated(EventArgs e){
  base.OnHandleCreated(e);
  SetProp(Handle,RevealName,new IntPtr(1));
 }
 static void RequestReveal(){
  for(int n=0;n<50;n++){
   bool sent=false;
   EnumWindows((hwnd,data)=>{
    if(GetProp(hwnd,RevealName)==IntPtr.Zero)return true;
    int pid;GetWindowThreadProcessId(hwnd,out pid);
    AllowSetForegroundWindow(pid);
    sent=PostMessage(hwnd,RevealMessage,IntPtr.Zero,IntPtr.Zero);
    return !sent;
   },IntPtr.Zero);
   if(sent)return;
   System.Threading.Thread.Sleep(60);
  }
  MessageBox.Show("Не удалось открыть окно LightReplay. Попробуйте открыть его из трея.","LightReplay");
 }
 [STAThread] static void Main(string[] args){
  SetProcessDPIAware();Application.EnableVisualStyles();
  bool first;
  using(var mutex=new System.Threading.Mutex(true,"LightReplay_7B832F",out first)){
   if(!first && args.Contains("--upgrade")){Application.Run(new App(false,true));return;}
   if(!first){RequestReveal();return;}
   Application.Run(new App(args.Contains("--test")));
  }
 }
 Engine engine;
 System.Threading.Mutex held;
 bool test,busy,quit,ready;
 volatile bool pinning;
 string pending,last;
 DateTime changed;
 Timer timer=new Timer(){Interval=500};
 NotifyIcon tray=new NotifyIcon();
 Label status,detail;
 ComboBox duration,size,quality,fps;
 Button toggle,save;
 Color mint=Color.FromArgb(95,231,194),slate=Color.FromArgb(40,50,68);
 Icon on,off;
 int[] minutes={1,2,5,20}, rates={8,12,20,30,40,60,80,100};
 int clipSeconds {get{return 60*minutes[duration.SelectedIndex];}}
 int keep {get{return Engine.BufferLimit(clipSeconds);}}
 Icon LibraryIcon(Bitmap b){
  var h=b.GetHicon();try{return (Icon)Icon.FromHandle(h).Clone();}finally{DestroyIcon(h);}
 } Label Caption(string text,int x,int y,int w,int h,float pt){
  var c=new Label(){Text=text,Left=x,Top=y,Width=w,Height=h,Font=new Font("Segoe UI",pt),TextAlign=ContentAlignment.MiddleLeft};
  Controls.Add(c);return c;
 }
 ComboBox Choice(string title,int x,int y,int index,params string[] items){
  Caption(title,x,y,205,26,10).ForeColor=Color.LightSteelBlue;
  var c=new GlassSelect(){Left=x,Top=y+30,Width=207,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=slate,ForeColor=Color.White};
  c.Items.AddRange(items);c.SelectedIndex=index;Controls.Add(c);return c;
 }
 Button ActionButton(string title,int x,int y,EventHandler click){
  var b=new GlassButton(){Text=title,Left=x,Top=y,Width=207,Height=46,BackColor=slate,FlatStyle=FlatStyle.Flat};
  b.FlatAppearance.BorderSize=0;b.Click+=click;Controls.Add(b);return b;
 }
 string folder=Engine.Root;
 string config=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"folder.txt");
 LinkLabel location;
 ToolTip hint=new ToolTip();
 void DisplayFolder(){
  location.Text=folder.Length>25?folder.Substring(0,3)+"…"+folder.Substring(folder.Length-20):folder;
  hint.SetToolTip(location,folder);
 }
 void ChooseFolder(){
  using(var dlg=new FolderBrowserDialog()){
   dlg.Description="Папка для сохранения клипов";
   if(Directory.Exists(folder))dlg.SelectedPath=folder;
   if(dlg.ShowDialog(this)!=DialogResult.OK)return;
   try{
    string path=dlg.SelectedPath;
    if(path.StartsWith(Engine.Root+@"\.buffer-",StringComparison.OrdinalIgnoreCase))throw new IOException("Выберите папку вне временного буфера.");
    using(var probe=new FileStream(Path.Combine(path,Path.GetRandomFileName()),FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){}
    File.WriteAllText(config,path);
    folder=path;DisplayFolder();detail.Text="Новые клипы будут сохранены в "+folder;
   }catch(Exception ex){Notify("Не удалось выбрать папку. "+ex.Message);}
  }
 }
 App(bool testing,bool upgrade=false){
  test=testing;
  Font=new Font("Segoe UI",11);BackColor=Color.FromArgb(17,24,38);ForeColor=Color.White;
  Text="LightReplay";ClientSize=new Size(484,764);StartPosition=FormStartPosition.CenterScreen;
  AutoScroll=true;Height=Math.Min(Height,Screen.PrimaryScreen.WorkingArea.Height);
  FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
  off=LibraryIcon(Glyph.Off);on=LibraryIcon(Glyph.On);
  Caption("LightReplay",26,15,222,48,22);
  status=Caption("",250,23,208,34,11);status.TextAlign=ContentAlignment.MiddleRight;
  Caption("Весь выбранный экран",29,65,435,26,10).ForeColor=Color.LightSteelBlue;
  duration=Choice("Длительность",28,106,2,"1 мин","2 мин","5 мин","20 мин");
  size=Choice("Разрешение",249,106,0,"Как на экране","1920 × 1080");
  quality=Choice("Качество",28,185,1,"8 Мбит/с","12 Мбит/с","20 Мбит/с","30 Мбит/с","40 Мбит/с","60 Мбит/с","80 Мбит/с","100 Мбит/с");
  fps=Choice("Кадров в секунду",249,185,0,"30 FPS","60 FPS");
  toggle=ActionButton("",28,272,(s,e)=>Toggle());toggle.BackColor=mint;toggle.ForeColor=BackColor;
  save=ActionButton("F11    Сохранить",249,272,(s,e)=>Request());
  detail=Caption("Home включает буфер. Закрытие окна свернёт его в трей.",28,322,435,50,10);
  try{if(!test&&File.Exists(config)){string path=File.ReadAllText(config);if(Path.IsPathRooted(path))folder=path;}}catch{}
  var link=new LinkLabel(){Left=28,Top=378,Width=247,Height=32,LinkColor=mint,UseMnemonic=false,AutoEllipsis=true};
  location=link;DisplayFolder();
  var change=new GlassButton(){Text="Изменить",Left=278,Top=372,Width=106,Height=34,BackColor=slate,FlatStyle=FlatStyle.Flat};
  change.FlatAppearance.BorderSize=0;change.Click+=(s,e)=>ChooseFolder();Controls.Add(change);
  link.LinkClicked+=(s,e)=>{try{Directory.CreateDirectory(folder);System.Diagnostics.Process.Start("explorer.exe","\""+folder+"\"");}catch(Exception ex){Notify(ex.Message);}};
  Controls.Add(link);
  var exit=new LinkLabel(){Text="Выход",Left=398,Top=378,Width=65,LinkColor=Color.LightSteelBlue};
  exit.LinkClicked+=(s,e)=>ExitApp();Controls.Add(exit);
  foreach(Control ctrl in Controls)if(ctrl.Top>=272)ctrl.Top+=250;
  foreach(Control ctrl in Controls)if(ctrl.Top>=572)ctrl.Top+=94;
  Options();SetupRecording();Theme(change,exit);SetupExtra();SetupUpdates();
  tray.ContextMenu=new ContextMenu(new MenuItem[]{new MenuItem("Открыть",(s,e)=>Reveal()),new MenuItem("Выход",(s,e)=>ExitApp())});
  tray.DoubleClick+=(s,e)=>Reveal();
  timer.Tick+=(s,e)=>Tick();
  EventHandler enable=(s,e)=>{
   ApplyKeys();tray.Visible=true;if(!test){updateClock.Start();CheckUpdate(false);}if(test&&!ready){Finish(2);return;}
   if(test){File.WriteAllText("check.log","Home + F11 registered\r\n");Hot(1);}
  };
  Shown+=(s,e)=>{
   if(!upgrade){enable(s,e);return;}
   State("Ожидание");tray.Visible=true;
   detail.Text="В старой версии идёт запись. Сохраните клип F11 и выберите «Выход» в её меню в трее.";
   var wait=new Timer(){Interval=600};
   var lockOld=new System.Threading.Mutex(false,"LightReplay_7B832F");
   wait.Tick+=(a,b)=>{
    try{if(!lockOld.WaitOne(0))return;}catch(System.Threading.AbandonedMutexException){}
    wait.Stop();wait.Dispose();held=lockOld;
    detail.Text="Home включает буфер. F11 сохраняет клип.";enable(s,e);
   };
   wait.Start();
  };

  FormClosing+=(s,e)=>{
   if(!quit && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();return;}
   if(manual!=null)EndRecord(false);
   if(engine!=null)Stop();
   for(int h=1;h<=4;h++)UnregisterHotKey(Handle,h);tray.Dispose();if(held!=null)held.Dispose();
  };
 }
 void Reveal(){Show();WindowState=FormWindowState.Normal;Activate();}
 void ExitApp(){if(busy){Notify("Дождитесь сохранения.");return;}quit=true;Close();}
 void Notify(string msg){detail.Text=msg;if(!Visible||WindowState==FormWindowState.Minimized)tray.ShowBalloonTip(2200,"LightReplay",msg,ToolTipIcon.Info);}
 void State(string msg){
  bufferText=msg;
  bool active=engine!=null,rec=manual!=null;
  if(rec)msg=(active?"Буфер + REC ":"Запись ")+(DateTime.Now-began).ToString(@"hh\:mm\:ss");
  startRecord.Enabled=ready&&!rec;endRecord.Enabled=rec;
  status.Text=msg;status.ForeColor=rec?Color.LightSalmon:active?mint:Color.LightSteelBlue;
  if(Icon!=on)Icon=on;
  var next=rec?red:active?on:off;if(tray.Icon!=next)tray.Icon=next;
  if(tray.Text!="LightReplay • "+msg)tray.Text="LightReplay • "+msg;
  ((GlassButton)toggle).Mark=active?Glyph.Stop:Glyph.Start;
  foreach(var reset in resets)reset.Enabled=!active&&!rec&&!busy&&msg!="Ожидание";
  extraSettings.Enabled=!active&&!rec&&!busy;
  duration.Enabled=size.Enabled=quality.Enabled=fps.Enabled=!active&&!rec&&!busy;
  bind[2].Enabled=bind[3].Enabled=bind[0].Enabled=bind[1].Enabled=mic.Enabled=outputs.Enabled=!active&&!rec&&!busy&&msg!="Ожидание";
  toggle.Text=active?"Выключить буфер":"Включить буфер";save.Text="Сохранить откат";toggle.Enabled=ready&&(active||!busy);
  save.Enabled=active&&!busy&&pending==null;
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==RevealMessage && RevealMessage!=0){Reveal();return;}
  if(m.Msg==0x7e && engine!=null&&!test)displayChange=DateTime.UtcNow;
  if(m.Msg==0x312){if(!test&&Enabled&&editing<0)Hot(m.WParam.ToInt32());return;}base.WndProc(ref m);
 }
 void Hot(int id){if(id==1)Toggle();if(id==2)Request();if(id==3)BeginRecord();if(id==4)EndRecord(false);}
 readonly System.Collections.Generic.List<string> history=new System.Collections.Generic.List<string>();
 void Trim(int limit){
  while(history.Count>limit){
   var f=history[0];var dir=Path.GetDirectoryName(f);
   history.RemoveAt(0);
   if(history.Count==0||Path.GetDirectoryName(history[0])!=dir)Cleanup(dir);
   else File.Delete(f);
  }
 }
 int retries;
 DateTime retryAt,stable,displayChange;
 void Reconnect(){
  if(busy)return;
  if(++retries>8){Fail("Захват прерван. Проверьте монитор и устройства. Попробуйте отключить камеру или выбрать оконный режим.");return;}
  if(retries>=2)Engine.forceCpu=true;
  if(retries>=4)Engine.forceGdi=true;
  engine.Stop();
  if(engine.dir!=null&&Directory.Exists(engine.dir)){
   var closed=engine.Available(keep);
   if(closed.Length>0){
    history.AddRange(closed);
    // The final open segment is incomplete after a mode switch.
    var partial=Directory.GetFiles(engine.dir,"????????.ts").OrderBy(x=>x).LastOrDefault();
    if(partial!=null&&!closed.Contains(partial))File.Delete(partial);
   }else Cleanup(engine.dir);
   Trim(keep);
  }
  engine=new Engine();last=null;stable=DateTime.MinValue;
  retryAt=DateTime.UtcNow.AddMilliseconds(1200);
  State("Восстановление");
  detail.Text="Переключение экрана. Готовые фрагменты остаются в буфере.";
 }
 void Toggle(){
  if(!ready)return;
  if(engine!=null){Stop();Signal(false);return;}
  if(busy)return;
  try{
   if(new DriveInfo(Path.GetPathRoot(Engine.Root)).AvailableFreeSpace<1024L*1024*1024)throw new Exception("Недостаточно места на диске буфера.");
   Engine.forceCpu=Engine.forceGdi=false;retries=0;retryAt=stable=displayChange=DateTime.MinValue;engine=new Engine();State("Запуск");detail.Text=KeyText(1)+" сохранит клип. Микрофон "+(mic.SelectedIndex>0?"включён.":"выключен.");
   engine.Start(fps.SelectedIndex==0?30:60,rates[quality.SelectedIndex],size.SelectedIndex==1,test,Selected());
   if(engine.software)detail.Text="Кодирование на процессоре. При нагрузке выберите 30 FPS.";
   pendingOn=true;last=null;changed=DateTime.Now;timer.Start();
  }catch(Exception e){Fail(e.Message);}
 }
 void Cleanup(string dir){if(dir!=null)try{Directory.Delete(dir,true);}catch{detail.Text="Остались временные файлы в "+dir;}}
 void Stop(){
  timer.Stop();pending=null;var old=engine;engine=null;
  old.Stop();State("Выключено");detail.Text=busy?"Сохранение…":"Буфер остановлен. Сохранённые клипы остались в папке.";
  if(!busy){Cleanup(old.dir);Trim(0);}
 }
 void Fail(string message){
  if(engine!=null)Stop();Notify(message);
  if(test){File.AppendAllText("check.log",message);Finish(1);}
 }
 void Request(){
  if(engine==null||busy||pending!=null)return;
  if(last==null&&history.Count>0){WriteClip(history.ToArray());return;}
  pending=last??"";detail.Text="Сохранение…";save.Enabled=false;
 }
 void Tick(){
  try{
   if(!test && retryAt!=DateTime.MinValue){
    if(busy)return;
    if(DateTime.UtcNow<retryAt)return;
    try{
     engine.Start(fps.SelectedIndex==0?30:60,rates[quality.SelectedIndex],size.SelectedIndex==1,false,Selected());
     retryAt=DateTime.MinValue;changed=DateTime.Now;displayChange=DateTime.MinValue;
    }catch{Reconnect();}
    return;
   }
   if(!test && (engine.proc.HasExited||engine.error!=null||(DateTime.Now-changed).TotalSeconds>10||
      (displayChange!=DateTime.MinValue&&(DateTime.UtcNow-displayChange).TotalMilliseconds>600))){
    Reconnect();return;
   }
   if(engine.error!=null||engine.proc.HasExited)throw new Exception("Захват прерван.");
   if(new DriveInfo(Path.GetPathRoot(Engine.Root)).AvailableFreeSpace<512L*1024*1024)throw new Exception("На диске буфера осталось мало места.");
   if(pinning)return;
   string[] files=engine.Available(keep);
   string current=files.LastOrDefault();
   Trim(keep-files.Length);
   files=history.Concat(files).ToArray();
   if(current!=null&&pendingOn){pendingOn=false;Signal(true);}
   if(current!=null){if(stable==DateTime.MinValue)stable=DateTime.UtcNow;if((DateTime.UtcNow-stable).TotalSeconds>15)retries=0;}
   if(last!=current){last=current;changed=DateTime.Now;State("Буфер   "+TimeSpan.FromSeconds(files.Length).ToString(@"mm\:ss"));}
   if((DateTime.Now-changed).TotalSeconds>12)throw new Exception("Нет новых кадров. Захват остановлен.");
   if(test&&files.Length>=3&&!busy)Hot(2);
   if(pending!=null&&current!=null&&pending!=current)WriteClip(files);
  }catch(Exception e){Fail(e.Message);}
 }
 ReplayNotice notice;
 async void WriteClip(string[] snapshot){
  var files=Engine.ClipTail(snapshot,clipSeconds);
  var old=engine;busy=true;pending=null;save.Enabled=false;
  string dest=Path.Combine(folder,(test?"check-"+size.SelectedIndex:"Replay-"+DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff"))+".mp4");
  string err=null;
  var parts=files.GroupBy(x=>Path.GetDirectoryName(x)).Select(g=>g.ToArray()).ToArray();
  pinning=true;
  try{await Task.Run(()=>{Directory.CreateDirectory(Path.GetDirectoryName(dest));for(int i=0;i<parts.Length;i++){
 string name=parts.Length==1?dest:Path.Combine(Path.GetDirectoryName(dest),Path.GetFileNameWithoutExtension(dest)+"-"+(i+1).ToString("00")+".mp4");
 Engine.Save(parts[i],name,i==parts.Length-1&&Path.GetDirectoryName(parts[i][0])==old.dir?(Action)(()=>pinning=false):null);
}});}catch(Exception e){err=e.Message;}finally{pinning=false;}
  busy=false;
  if(err==null&&engine==old){
   old.Consume(snapshot);
   Trim(0);
   last=null;changed=DateTime.Now;
   State("Буфер   00:00");
  }
  if(engine==null){Cleanup(old.dir);Trim(0);State("Выключено");}else save.Enabled=true;
  string saved=parts.Length==1?Path.GetFileName(dest):"Файлов: "+parts.Length;
  detail.Text=err??("Сохранено • "+saved);
  if(!test){
   if(notice!=null&&!notice.IsDisposed)notice.Close();
   if(err==null)ConfirmationSound();
   notice=new ReplayNotice(err==null,err??(TimeSpan.FromSeconds(files.Length).ToString(@"mm\:ss")+"   •   "+saved));
   notice.Show();
  }
  if(test){
   if(err!=null){Fail(err);return;}
   File.AppendAllText("check.log",dest+"\r\n");Hot(1);
   if(size.SelectedIndex==0){size.SelectedIndex=1;fps.SelectedIndex=1;Hot(1);}else Finish(0);
  }
 }
 void Finish(int code){Environment.ExitCode=code;ExitApp();}
}




sealed class ReplayNotice:Form {
 readonly Timer clock=new Timer{Interval=16};
 readonly System.Diagnostics.Stopwatch age=new System.Diagnostics.Stopwatch();
 protected override bool ShowWithoutActivation {get{return true;}}
 protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20|0x80000;return p;}}
 [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h,uint mode);
 public ReplayNotice(bool ok,string info,string title=null){
  FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;
  StartPosition=FormStartPosition.Manual;ClientSize=new Size(360,84);
  BackColor=Color.FromArgb(17,24,38);
  var accent=ok?Color.FromArgb(95,231,194):Color.Salmon;
  Controls.Add(new Panel{Dock=DockStyle.Left,Width=5,BackColor=accent});
  Controls.Add(new Label{Left=20,Top=12,Width=330,Height=30,Text=title??(ok?"Откат сохранён":"Не удалось сохранить откат"),Font=new Font("Segoe UI",13,FontStyle.Bold),ForeColor=accent});
  Controls.Add(new Label{Left=21,Top=46,Width=322,Height=25,AutoEllipsis=true,UseMnemonic=false,Text=info,Font=new Font("Segoe UI",10),ForeColor=Color.White});
  var area=(Screen.AllScreens.FirstOrDefault(x=>x.DeviceName==Engine.Monitor)??Screen.PrimaryScreen).WorkingArea;
  int bottom=area.Bottom-Height-18;
  Location=new Point(area.Right-Width-18,bottom+24);Opacity=.05;
  Shown+=(s,e)=>{SetWindowDisplayAffinity(Handle,17);age.Start();clock.Start();};
  clock.Tick+=(s,e)=>{
   double t=age.Elapsed.TotalMilliseconds;
   if(t>=3300){Close();return;}
   double a=Math.Min(1,Math.Min(t/170,(3300-t)/250));
   Top=bottom+(int)(24*(1-a)*(1-a));Opacity=Math.Max(.05,a*.98);
  };
  FormClosed+=(s,e)=>clock.Dispose();
 }
}












