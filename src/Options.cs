using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using NAudio.CoreAudioApi;
partial class App {
 CheckedListBox outputs=new CheckedListBox();
 ComboBox mic;
 MMDevice[] render,inputs;
 Keys[] keys={Keys.Home,Keys.F11,Keys.Control|Keys.F9,Keys.Control|Keys.F10};
 Button[] bind=new Button[4];
 int editing=-1;
 bool loaded;
 string settings=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"options.txt");
 string KeyText(int i){return new KeysConverter().ConvertToString(keys[i]);}
 void VideoSettings(){
  if(test)return;
  string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"video.txt");
  ComboBox[] choices={duration,size,quality,fps};
  try{
   if(File.Exists(file)){
    var values=File.ReadAllLines(file);
    for(int i=0;i<choices.Length&&i<values.Length;i++){
     int n;
     if(int.TryParse(values[i],out n)&&n>=0&&n<choices[i].Items.Count)choices[i].SelectedIndex=n;
    }
   }
  }catch{detail.Text="Не удалось прочитать параметры видео.";}
  foreach(var box in choices)box.SelectedIndexChanged+=(s,e)=>{
   try{
    File.WriteAllLines(file+".tmp",choices.Select(x=>x.SelectedIndex.ToString()));
    if(File.Exists(file))File.Replace(file+".tmp",file,null);
    else File.Move(file+".tmp",file);
   }catch{Notify("Не удалось сохранить параметры видео в папке программы.");}
  };
 }
 string recordKeys=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"record-keys.txt");
 void Options(){
  try{var saved=File.ReadAllLines(recordKeys);for(int i=0;i<2;i++)keys[i+2]=(Keys)int.Parse(saved[i]);}catch{}
  VideoSettings();
  string[] data={};
  try{if(File.Exists(settings))data=File.ReadAllLines(settings);}catch{}
  if(data.Length>=3)for(int i=0;i<2;i++){int k;if(int.TryParse(data[i],out k))keys[i]=(Keys)k;}
  var e=new MMDeviceEnumerator();
  render=e.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active).ToArray();
  inputs=e.EnumerateAudioEndPoints(DataFlow.Capture,DeviceState.Active).ToArray();
  string main="",chat="",voice="";
  try{main=e.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia).ID;chat=e.GetDefaultAudioEndpoint(DataFlow.Render,Role.Communications).ID;voice=e.GetDefaultAudioEndpoint(DataFlow.Capture,Role.Multimedia).ID;}catch{}
  Caption("Звук рабочего стола • выберите выходы",28,255,430,26,10).ForeColor=Color.LightSteelBlue;
  outputs.SetBounds(28,284,428,95);outputs.IntegralHeight=false;outputs.Height=95;outputs.Font=new Font("Segoe UI",10);outputs.BackColor=slate;outputs.ForeColor=Color.White;outputs.CheckOnClick=true;outputs.BorderStyle=BorderStyle.None;
  Controls.Add(outputs);
  foreach(var dev in render){
   var name=dev.FriendlyName.Split('(')[0].Trim();
   if(!name.StartsWith("SteelSeries Sonar - "))name=dev.FriendlyName;
   outputs.Items.Add(name,data.Length>=3?data.Contains(dev.ID):dev.ID==main||dev.ID==chat||name=="SteelSeries Sonar - Media"||name=="SteelSeries Sonar - Aux");
  }
  mic=Choice("Микрофон",28,384,0,"Выключен");mic.Width=428;
  foreach(var dev in inputs){mic.Items.Add(dev.FriendlyName);if(dev.ID==(data.Length>=3?data[2]:voice))mic.SelectedIndex=mic.Items.Count-1;}
  Caption("Буфер откатов",28,449,210,25,10).ForeColor=Color.LightSteelBlue;
  Caption("Сохранить откат",249,449,200,25,10).ForeColor=Color.LightSteelBlue;
  for(int i=0;i<4;i++){
   int j=i;bind[i]=ActionButton(KeyText(i),28+(i%2)*221,477+(i/2)*94,(s,a)=>Edit(j));bind[i].Height=34;
  }
  outputs.ItemCheck+=(s,a)=>BeginInvoke(new Action(Persist));
  mic.SelectedIndexChanged+=(s,a)=>Persist();
  Deactivate+=(s,a)=>{if(editing>=0){editing=-1;ApplyKeys();}};
  loaded=true;
 }
 void Persist(){
  if(!loaded||test)return;
  try{File.WriteAllLines(recordKeys,keys.Skip(2).Select(k=>((int)k).ToString()));File.WriteAllLines(settings,new[]{((int)keys[0]).ToString(),((int)keys[1]).ToString(),mic.SelectedIndex<=0?"":inputs[mic.SelectedIndex-1].ID}.Concat(outputs.CheckedIndices.Cast<int>().Select(i=>render[i].ID)));}
  catch{Notify("Не удалось сохранить параметры рядом с программой.");}
 }
 MMDevice[] Selected(){
  var list=outputs.CheckedIndices.Cast<int>().Select(i=>render[i]).ToList();
  if(mic.SelectedIndex>0)list.Add(inputs[mic.SelectedIndex-1]);
  return list.ToArray();
 }
 bool Register(int i){
  var k=keys[i];
  return RegisterHotKey(Handle,i+1,(uint)(16384|((k&Keys.Control)!=0?2:0)|((k&Keys.Alt)!=0?1:0)|((k&Keys.Shift)!=0?4:0)),(uint)(k&Keys.KeyCode));
 }
 readonly Button[] resets=new Button[3];
 void ResetButton(int x,int y,int group,string tip){
  var b=(GlassButton)ActionButton("Сброс",x,y,(s,e)=>RestoreGroup(group));
  b.SetBounds(x,y,96,32);b.Font=Face(13,true);b.Mark=Glyph.Reset;b.mode=3;
  b.AccessibleName="Сбросить • "+tip;hint.SetToolTip(b,tip);resets[group]=b;
 }
 void RestoreGroup(int group){
  if(engine!=null||manual!=null||busy)return;
  if(editing>=0){editing=-1;ApplyKeys();}
  if(group==0){
   duration.SelectedIndex=2;size.SelectedIndex=0;quality.SelectedIndex=1;fps.SelectedIndex=0;
   detail.Text="Видео • 5 минут, как на экране, 12 Мбит/с, 30 FPS.";
   return;
  }
  var defaults=new[]{Keys.Home,Keys.F11,Keys.Control|Keys.F9,Keys.Control|Keys.F10};
  int start=group==1?0:2;
  var proposed=(Keys[])keys.Clone();
  bool conflict=false;
  for(int n=start;n<start+2;n++){
   int other=Array.IndexOf(proposed,defaults[n]);
   if(other>=0&&other!=n){
    if(other<start||other>=start+2)conflict=true;
    proposed[other]=proposed[n];
   }
   proposed[n]=defaults[n];
  }
  if(conflict&&MessageBox.Show(this,"Стандартная клавиша занята в соседней группе. Поменять назначения местами?","Сброс клавиш",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
  keys=proposed;ApplyKeys();
  if(registered.All(v=>v))detail.Text=group==1?"Откаты • Home и F11 восстановлены.":"Запись • Ctrl+F9 и Ctrl+F10 восстановлены.";
  Persist();
 }
 bool[] registered=new bool[4],heldKeys=new bool[4];
 Timer shared;
 [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 static bool Pressed(Keys code){return GetAsyncKeyState((int)(code&Keys.KeyCode))<0;}
 void PollShared(){
  if(!ready||editing>=0||test)return;
  for(int n=0;n<4;n++){
   if(registered[n])continue;
   bool down=Pressed(keys[n]),trigger=down&&!heldKeys[n];heldKeys[n]=down;
   if(!trigger||!Enabled)continue;
   if(Pressed(Keys.ControlKey)!=keys[n].HasFlag(Keys.Control)||Pressed(Keys.Menu)!=keys[n].HasFlag(Keys.Alt)||Pressed(Keys.ShiftKey)!=keys[n].HasFlag(Keys.Shift)||Pressed(Keys.LWin)||Pressed(Keys.RWin))continue;
   Hot(n+1);
  }
 }
 void ApplyKeys(){
  for(int h=1;h<=4;h++)UnregisterHotKey(Handle,h);
  int bad=-1;
  for(int n=0;n<4;n++){registered[n]=Register(n);if(!registered[n]&&bad<0)bad=n;}
  ready=true;
  for(int i=0;i<4;i++)bind[i].Text=KeyText(i);
  if(shared==null){shared=new Timer{Interval=16};shared.Tick+=(s,e)=>PollShared();FormClosed+=(s,e)=>shared.Dispose();}
  for(int n=0;n<4;n++){
   heldKeys[n]=!registered[n]&&Pressed(keys[n]);
   hint.SetToolTip(bind[n],KeyText(n)+(registered[n]?"":" • совместно с другой программой"));
  }
  shared.Enabled=bad>=0&&!test;
  State("Выключено");
  detail.Text=bad<0?"Чтобы сменить сочетание, нажмите на него справа от кнопки.":KeyText(bad)+" используется совместно. Могут сработать обе программы.";
 }
 void Edit(int i){
  if(engine!=null||manual!=null||busy)return;
  bind[i].Focus();
  for(int h=1;h<=4;h++)UnregisterHotKey(Handle,h);
  ready=false;toggle.Enabled=false;editing=i;
  for(int j=0;j<4;j++)bind[j].Text=i==j?"Нажмите клавишу":KeyText(j);
  detail.Text="Можно использовать Ctrl, Alt, Shift. Esc отменяет выбор.";
 }
 protected override bool ProcessCmdKey(ref Message msg,Keys k){
  if(editing<0)return base.ProcessCmdKey(ref msg,k);
  var code=k&Keys.KeyCode;
  if(code==Keys.ControlKey||code==Keys.ShiftKey||code==Keys.Menu||code==Keys.LWin||code==Keys.RWin)return true;
  int i=editing;editing=-1;Keys old=keys[i];
  int other=Array.IndexOf(keys,k);
  if(code!=Keys.Escape){
   if(other>=0&&other!=i)keys[other]=old;
   keys[i]=k;
  }
  ApplyKeys();
  if(code!=Keys.Escape){
   Persist();
   if(other>=0&&other!=i)Notify("Клавиши двух действий поменялись местами.");
  }
  return true;
 }
}







