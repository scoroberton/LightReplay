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
 void ApplyKeys(){
  for(int h=1;h<=4;h++)UnregisterHotKey(Handle,h);
  int bad=-1;
  for(int n=0;n<4;n++)if(!Register(n)&&bad<0)bad=n;
  ready=bad<0;
  for(int i=0;i<4;i++)bind[i].Text=KeyText(i);
  if(!ready){for(int h=1;h<=4;h++)UnregisterHotKey(Handle,h);}
  State("Выключено");
  detail.Text=ready?"Чтобы сменить сочетание, нажмите на него справа от кнопки.":"Занято: "+KeyText(bad)+". Назначьте другую клавишу.";
 }
 void Edit(int i){
  if(engine!=null||manual!=null||busy)return;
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
  if(code!=Keys.Escape)keys[i]=k;
  ApplyKeys();
  if(!ready){keys[i]=old;ApplyKeys();Notify("Клавиша занята. Выберите другую.");}else Persist();
  return true;
 }
}




