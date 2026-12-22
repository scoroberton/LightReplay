using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Microsoft.Win32;

class Level:Control {
 public int value=74;
 public Action<int> changed;
 public Level(){DoubleBuffered=true;Cursor=Cursors.Hand;TabStop=true;BackColor=Glass.C(0x211e2b);}
 protected override void OnPaint(PaintEventArgs e){
  int w=Width-62,x=8+w*value/100,y=Height/2;
  var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
  using(var a=new Pen(Color.FromArgb(86,78,109),4))g.DrawLine(a,8,y,w+8,y);
  using(var a=new Pen(Color.FromArgb(166,141,255),4))g.DrawLine(a,8,y,x,y);
  g.FillEllipse(Brushes.Lavender,x-6,y-6,12,12);
  TextRenderer.DrawText(g,value+"%",Font,new Rectangle(Width-49,0,49,Height),Color.White,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
 }
 void MoveTo(int n){value=Math.Max(0,Math.Min(100,n));Invalidate();if(changed!=null)changed(value);}
 protected override void OnMouseDown(MouseEventArgs e){Focus();if(e.Button==MouseButtons.Left)MoveTo((e.X-8)*100/(Width-62));}
 protected override void OnMouseMove(MouseEventArgs e){if(e.Button==MouseButtons.Left)MoveTo((e.X-8)*100/(Width-62));}
 protected override bool ProcessCmdKey(ref Message m,Keys k){if(k==Keys.Left||k==Keys.Right){MoveTo(value+(k==Keys.Right?1:-1));return true;}return base.ProcessCmdKey(ref m,k);}
}
partial class App:IMessageFilter {
 Button extraSettings;
 Level volume;
 bool pendingOn;
 const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 readonly string extraPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"capture.txt");
 [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd,string app,string id);
 public bool PreFilterMessage(ref Message msg){
  if(editing<0||!(msg.Msg==256||msg.Msg==260)||!ContainsFocus)return false;
  return ProcessCmdKey(ref msg,(Keys)msg.WParam.ToInt32()|ModifierKeys);
 }
 void SaveExtra(){
  if(test)return;
  try{File.WriteAllLines(extraPath,new[]{Engine.Monitor,((int)Math.Round(Opacity*100)).ToString(),Convert.ToString(volume.value)}.Concat(Engine.Cameras));}catch(Exception e){Notify(e.Message);}
 }
 void SetupExtra(){
  Application.AddMessageFilter(this);FormClosed+=(s,e)=>Application.RemoveMessageFilter(this);
  extraSettings=ActionButton("Экран и камеры",288,535,(s,e)=>Configure());
  extraSettings.SetBounds(272,535,179,41);extraSettings.Font=Face(14,true);
  var all=new LinkLabel{Text="Выбрать все",Left=299,Top=290,Width=88,Height=23,LinkColor=Color.Lavender,Font=Face(13),BackColor=Glass.C(0x272136),LinkBehavior=LinkBehavior.HoverUnderline};
  all.LinkClicked+=(s,e)=>{if(!outputs.Enabled)return;bool yes=outputs.CheckedItems.Count<outputs.Items.Count;for(int i=0;i<outputs.Items.Count;i++)outputs.SetItemChecked(i,yes);all.Text=yes?"Снять все":"Выбрать все";};
  Controls.Add(all);all.BringToFront();
  outputs.Height=80;outputs.HorizontalScrollbar=false;
  using(var shape=Glass.Round(outputs.ClientRectangle,10))outputs.Region=new Region(shape);
  SetWindowTheme(outputs.Handle,"DarkMode_Explorer",null);
  volume=new Level{Left=44,Top=405,Width=344,Height=27,Font=Face(13),AccessibleName="Громкость звука рабочего стола"};
  Controls.Add(volume);
  try{
   if(!test&&File.Exists(extraPath)){
    string[] a=File.ReadAllLines(extraPath);
    Engine.Monitor=a[0];Opacity=Math.Max(.55,Math.Min(1,int.Parse(a[1])/100.0));
    volume.value=Math.Max(0,Math.Min(100,int.Parse(a[2])));
    Engine.Cameras=a.Skip(3).Take(4).ToArray();
   }
  }catch{}
  Track.SystemGain=volume.value/100f;
  volume.changed=n=>{Track.SystemGain=n/100f;};
  volume.MouseUp+=(s,e)=>SaveExtra();volume.Leave+=(s,e)=>SaveExtra();
  if(Engine.Cameras.Length>0)detail.Text="Выбрано веб-камер: "+Engine.Cameras.Length;
 }
 string[] CameraNames(){
  using(var p=Engine.Run(AppDomain.CurrentDomain.BaseDirectory,"-list_devices true -f dshow -i dummy",true)){
   var read=p.StandardError.ReadToEndAsync();
   if(!p.WaitForExit(6000)){p.Kill();throw new TimeoutException("Камеры не ответили. Повторите поиск.");}
   var log=read.Result;
   return System.Text.RegularExpressions.Regex.Matches(log,"\"([^\"]+)\" \\(video\\)").Cast<System.Text.RegularExpressions.Match>().Select(m=>m.Groups[1].Value).Distinct().ToArray();
  }
 }
 void Configure(){
  if(engine!=null||manual!=null)return;
  using(var w=new Form{Text="Экран и камеры",StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(490,488),BackColor=Glass.C(0x161320),ForeColor=Color.White,Font=Face(15)}){
   Action<string,int> title=(t,y)=>w.Controls.Add(new Label{Text=t,Left=24,Top=y,Width=445,Height=26});
   title("Монитор для записи и откатов",19);
   var screens=Screen.AllScreens;
   var list=new ComboBox{Left=24,Top=47,Width=440,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=slate,ForeColor=Color.White};
   list.Items.Add("Основной монитор • автоматически");list.SelectedIndex=0;
   foreach(var sc in screens){list.Items.Add(sc.DeviceName+"   "+sc.Bounds.Width+" × "+sc.Bounds.Height+(sc.Primary?"   • основной":""));if(sc.DeviceName==Engine.Monitor)list.SelectedIndex=list.Items.Count-1;}
   w.Controls.Add(list);
   title("Веб-камеры • до 4 устройств",94);
   var cams=new CheckedListBox{Left=24,Top=123,Width=440,Height=115,BackColor=slate,ForeColor=Color.White,CheckOnClick=true,BorderStyle=BorderStyle.None,IntegralHeight=false};
   Action<string[]> refresh=selected=>{
    string[] names;
    try{names=CameraNames();}catch(Exception ex){MessageBox.Show(ex.Message);return;}
    cams.Items.Clear();cams.Enabled=names.Length>0;
    foreach(var name in names)cams.Items.Add(name,selected.Contains(name));
    if(names.Length==0)cams.Items.Add("Не найдено. Подключите камеру и обновите список.");
   };
   var reload=new Button{Text="Обновить",Left=363,Top=86,Width=101,Height=32,FlatStyle=FlatStyle.Flat,BackColor=slate,Font=Face(14)};
   reload.Click+=(s,e)=>refresh(cams.CheckedItems.Cast<string>().ToArray());
   w.Controls.Add(reload);reload.BringToFront();
   refresh(Engine.Cameras);   w.Controls.Add(cams);
   var layouts=CamBox.Read();
   var edit=new Button{Text="Расположение и предпросмотр камер",Left=24,Top=242,Width=440,Height=32,FlatStyle=FlatStyle.Flat,BackColor=slate,Font=Face(14)};
   edit.Click+=(s,e)=>{
    var names=cams.CheckedItems.Cast<string>().ToArray();
    if(names.Length==0||names.Length>4){MessageBox.Show(w,"Отметьте от одной до четырёх камер.");return;}
    var target=size.SelectedIndex==1?new Size(1920,1080):(list.SelectedIndex==0?Screen.PrimaryScreen:screens[list.SelectedIndex-1]).Bounds.Size;
    using(var editor=new CameraEditor(names,target,layouts))if(editor.ShowDialog(w)==DialogResult.OK)layouts=editor.map;
   };
   w.Controls.Add(edit);
   title("Непрозрачность окна • минимум 55%",281);
   double previous=Opacity;
   var alpha=new Level{Left=24,Top=310,Width=440,Height=34,value=(int)Math.Round(Opacity*100)};
   alpha.changed=n=>{alpha.value=Math.Max(55,n);Opacity=alpha.value/100.0;};w.Controls.Add(alpha);
   string command="\""+Application.ExecutablePath+"\"";
   var auto=new CheckBox{Left=24,Top=359,Width=440,Height=36,Text="Запускать с Windows без включения захвата"};
   using(var key=Registry.CurrentUser.OpenSubKey(RunKey))auto.Checked=key!=null&&(string)key.GetValue("LightReplay")==command;
   bool initial=auto.Checked;w.Controls.Add(auto);
   var apply=new Button{Text="Сохранить",Left=249,Top=419,Width=215,Height=44,FlatStyle=FlatStyle.Flat,BackColor=Glass.C(0x6952BC)};
   apply.Click+=(s,e)=>{
    if(cams.CheckedItems.Count>4){MessageBox.Show("Выберите до четырёх камер.");return;}
    try{
     if(initial!=auto.Checked)using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
      if(auto.Checked)key.SetValue("LightReplay",command);else if((string)key.GetValue("LightReplay")==command)key.DeleteValue("LightReplay",false);
     }
     CamBox.Save(layouts);
     Engine.Monitor=list.SelectedIndex==0?"":screens[list.SelectedIndex-1].DeviceName;
     Engine.Cameras=cams.CheckedItems.Cast<string>().ToArray();SaveExtra();w.DialogResult=DialogResult.OK;
    }catch(Exception ex){MessageBox.Show(ex.Message);}
   };
   w.Controls.Add(apply);
   if(w.ShowDialog(this)!=DialogResult.OK)Opacity=previous;
   else detail.Text="Монитор: "+(Engine.Monitor==""?"основной":Engine.Monitor)+" • Камер: "+Engine.Cameras.Length;
  }
 }
 static readonly System.Media.SoundPlayer confirmation=new System.Media.SoundPlayer(typeof(App).Assembly.GetManifestResourceStream("LightReplay.Confirm.wav"));
 static void ConfirmationSound(){try{confirmation.Play();}catch(InvalidOperationException){}catch(System.IO.IOException){}}
 void Signal(bool enabled){
  if(test)return;
  if(notice!=null&&!notice.IsDisposed)notice.Close();
  notice=new ReplayNotice(enabled,enabled?KeyText(1)+" — сохранить откат":"Временный буфер очищен",enabled?"Буфер включён":"Буфер выключен");
  notice.Show();
  if(enabled)ConfirmationSound();else System.Media.SystemSounds.Exclamation.Play();
 }
}






