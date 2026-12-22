using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

class CamBox {
 public int X,Y,W,H,L,R,T,B;
 public bool Flip;
 public CamBox(int i){W=200;H=240;X=785-i*235;Y=740;}
 public CamBox Copy(){return (CamBox)MemberwiseClone();}
 public static readonly string FileName=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"layout.txt");
 public static Dictionary<string,CamBox> Read(){
  var map=new Dictionary<string,CamBox>();
  if(File.Exists(FileName))foreach(var line in File.ReadAllLines(FileName))try{
   var p=line.Split('|');var a=p.Skip(1).Select(int.Parse).ToArray();
   if(a.Length!=9||a.Any(x=>x<0||x>1000)||a[2]<40||a[3]<40||a[0]+a[2]>1000||a[1]+a[3]>1000||a.Skip(4).Any(x=>x>45))continue;
   map[System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(p[0]))]=new CamBox(0){X=a[0],Y=a[1],W=a[2],H=a[3],L=a[4],R=a[5],T=a[6],B=a[7],Flip=a[8]==1};
  }catch(FormatException){}catch(OverflowException){}
  return map;
 }
 public static void Save(Dictionary<string,CamBox> map){
  File.WriteAllLines(FileName,map.Select(k=>{
   var c=k.Value;
   return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(k.Key))+"|"+String.Join("|",new[]{c.X,c.Y,c.W,c.H,c.L,c.R,c.T,c.B,c.Flip?1:0});
  }));
 }
 public string Filter(int width,int height,int i){
  int w=Math.Max(2,width*W/1000&~1),h=Math.Max(2,height*H/1000&~1);
  return "setpts=PTS-STARTPTS,crop=iw*"+(100-L-R)+"/100:ih*"+(100-T-B)+"/100:iw*"+L+"/100:ih*"+T+"/100,"+(Flip?"hflip,":"")+"scale="+w+":"+h+":force_original_aspect_ratio=increase:force_divisible_by=2,crop="+w+":"+h+",setsar=1,format=yuv420p[cam"+i+"];[base"+i+"][cam"+i+"]overlay=x="+(width*X/1000&~1)+":y="+(height*Y/1000&~1)+":eof_action=pass";
 }
}
class Stage:Panel {
 public Stage(){DoubleBuffered=true;ResizeRedraw=true;}
}
class CameraEditor:Form {
 public Dictionary<string,CamBox> map;
 string[] names;
 int index;
 CamBox box{get{return map[names[index]];}}
 Stage stage=new Stage();
 Rectangle frame,anchor;
 Point start;
 int drag=-1;
 bool loading;
 CheckBox mirror,locked;
 NumericUpDown[] numbers=new NumericUpDown[8];
 Button preview;
 Label info;
 volatile Process live;
 Bitmap image;
 int pending;
 Button Btn(string text,int x,int y,int width,Action run){
  var b=new Button{Text=text,Left=x,Top=y,Width=width,Height=36,BackColor=Color.FromArgb(56,47,83),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
  b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>run();Controls.Add(b);return b;
 }
 Label LabelAt(string text,int x,int y,int width){var l=new Label{Text=text,Left=x,Top=y,Width=width,Height=25};Controls.Add(l);return l;}
 public CameraEditor(string[] selected,Size target,Dictionary<string,CamBox> original){
  names=selected;map=original.ToDictionary(pair=>pair.Key,pair=>pair.Value.Copy());
  for(int n=0;n<names.Length;n++)if(!map.ContainsKey(names[n]))map[names[n]]=new CamBox(n);
  Text="Расположение веб-камер";Font=new Font("Segoe UI",10);StartPosition=FormStartPosition.CenterParent;
  FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;
  ClientSize=new Size(850,541);BackColor=Color.FromArgb(22,19,32);ForeColor=Color.White;
  var pick=new ComboBox{Left=20,Top=20,Width=339,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(49,43,69),ForeColor=Color.White};
  pick.Items.AddRange(names);pick.SelectedIndex=0;Controls.Add(pick);
  pick.SelectedIndexChanged+=(s,e)=>{CloseFeed();index=pick.SelectedIndex;Sync();};
  preview=Btn("Включить предпросмотр",369,15,211,()=>{if(live==null)OpenFeed();else CloseFeed();});
  stage.SetBounds(20,66,560,360);stage.BackColor=Color.FromArgb(10,9,16);Controls.Add(stage);
  double k=Math.Min(536.0/target.Width,336.0/target.Height);
  int fw=(int)(target.Width*k),fh=(int)(target.Height*k);
  frame=new Rectangle((560-fw)/2,(360-fh)/2,fw,fh);
  stage.Paint+=(s,e)=>PaintStage(e.Graphics);
  stage.MouseDown+=(s,e)=>{if(e.Button!=MouseButtons.Left)return;drag=Hit(e.Location);anchor=Rect(box);start=e.Location;stage.Capture=drag>=0;};
  stage.MouseUp+=(s,e)=>{drag=-1;stage.Capture=false;};
  stage.MouseMove+=(s,e)=>MoveBox(e.Location);
  LabelAt("Кадр "+target.Width+" × "+target.Height+"   •   Перетащите камеру или потяните за угол.",20,438,568);
  info=LabelAt("Предпросмотр выключен. Запись не ведётся.",20,481,483);
  LabelAt("Положение и размер, %",604,18,230);
  string[] fields={"Слева","Сверху","Ширина","Высота","Слева","Справа","Сверху","Снизу"};
  for(int j=0;j<8;j++){
   int i=j,x=604+(j%2)*116,y=50+(j%4)/2*62+(j>=4?204:0);
   LabelAt(fields[j],x,y,106);
   var a=new NumericUpDown{Left=x,Top=y+23,Width=105,Minimum=j==2||j==3?4:0,Maximum=j<4?100:45,DecimalPlaces=j<4?1:0,BackColor=Color.FromArgb(47,40,65),ForeColor=Color.White};
   numbers[j]=a;Controls.Add(a);
   a.ValueChanged+=(s,e)=>{if(loading)return;int v=(int)(a.Value*(i<4?10:1));
    switch(i){
     case 0:box.X=Math.Min(v,1000-box.W);break;
     case 1:box.Y=Math.Min(v,1000-box.H);break;
     case 2:box.W=v;box.X=Math.Min(box.X,1000-v);break;
     case 3:box.H=v;box.Y=Math.Min(box.Y,1000-v);break;
     case 4:box.L=v;break;case 5:box.R=v;break;case 6:box.T=v;break;case 7:box.B=v;break;
    }Sync();
   };
  }
  locked=new CheckBox{Left=604,Top=168,Width=233,Text="При растягивании 16:9"};
  mirror=new CheckBox{Left=604,Top=194,Width=225,Text="Отразить по горизонтали"};
  Controls.Add(locked);Controls.Add(mirror);
  mirror.CheckedChanged+=(s,e)=>{if(!loading){box.Flip=mirror.Checked;stage.Invalidate();}};
  LabelAt("Обрезка краёв, %",604,226,217);
  Btn("Сбросить",604,383,105,()=>{map[names[index]]=new CamBox(index);Sync();});
  Btn("По центру",720,383,105,()=>{box.X=(1000-box.W)/2;box.Y=(1000-box.H)/2;Sync();});
  CancelButton=Btn("Отмена",510,478,130,()=>DialogResult=DialogResult.Cancel);
  Btn("Применить",652,478,173,()=>DialogResult=DialogResult.OK).BackColor=Color.FromArgb(112,81,210);
  FormClosed+=(s,e)=>CloseFeed();Sync();
 }
 void Sync(){
  loading=true;var a=new[]{box.X,box.Y,box.W,box.H,box.L,box.R,box.T,box.B};
  for(int i=0;i<8;i++)numbers[i].Value=a[i]/(i<4?10m:1m);
  mirror.Checked=box.Flip;loading=false;stage.Invalidate();
 }
 Rectangle Rect(CamBox b){return new Rectangle(frame.X+b.X*frame.Width/1000,frame.Y+b.Y*frame.Height/1000,b.W*frame.Width/1000,b.H*frame.Height/1000);}
 Point[] Corners(Rectangle r){return new[]{r.Location,new Point(r.Right,r.Top),new Point(r.Left,r.Bottom),new Point(r.Right,r.Bottom)};}
 int Hit(Point pt){
  var r=Rect(box);var pts=Corners(r);
  for(int n=0;n<4;n++)if(Math.Abs(pts[n].X-pt.X)<=7&&Math.Abs(pts[n].Y-pt.Y)<=7)return n;
  return r.Contains(pt)?4:-1;
 }
 static int Limit(int x,int a,int b){return Math.Max(a,Math.Min(b,x));}
 void MoveBox(Point p){
  int h=drag<0?Hit(p):drag;
  stage.Cursor=h<0?Cursors.Default:h==4?Cursors.SizeAll:h==0||h==3?Cursors.SizeNWSE:Cursors.SizeNESW;
  if(drag<0)return;
  if(drag==4){
   box.X=Limit((anchor.X+p.X-start.X-frame.X)*1000/frame.Width,0,1000-box.W);
   box.Y=Limit((anchor.Y+p.Y-start.Y-frame.Y)*1000/frame.Height,0,1000-box.H);
  }else{
   var pivot=Corners(anchor)[3-drag];bool left=drag%2==0,top=drag<2;
   int mw=left?pivot.X-frame.X:frame.Right-pivot.X,mh=top?pivot.Y-frame.Y:frame.Bottom-pivot.Y;
   int w=Limit((p.X-pivot.X)*(left?-1:1),Math.Max(1,frame.Width/24),mw);
   int height=Limit((p.Y-pivot.Y)*(top?-1:1),Math.Max(1,frame.Height/24),mh);
   if(locked.Checked){w=Math.Min(w,mh*16/9);height=w*9/16;}
   box.W=Limit(w*1000/frame.Width,40,1000);box.H=Limit(height*1000/frame.Height,40,1000);
   box.X=Limit((pivot.X-frame.X)*1000/frame.Width-(left?box.W:0),0,1000-box.W);
   box.Y=Limit((pivot.Y-frame.Y)*1000/frame.Height-(top?box.H:0),0,1000-box.H);
  }
  Sync();
 }
 void PaintStage(Graphics g){
  using(var b=new SolidBrush(Color.FromArgb(42,36,62)))g.FillRectangle(b,frame);
  using(var pen=new Pen(Color.FromArgb(32,Color.White)))for(int j=1;j<6;j++){
   int x=frame.X+j*frame.Width/6,y=frame.Y+j*frame.Height/6;
   g.DrawLine(pen,x,frame.Top,x,frame.Bottom);g.DrawLine(pen,frame.Left,y,frame.Right,y);
  }
  g.DrawRectangle(Pens.SlateGray,frame);
  for(int i=0;i<names.Length;i++){
   var b=map[names[i]];var r=Rect(b);
   using(var fill=new SolidBrush(i==index?Color.MediumSlateBlue:Color.DarkSlateBlue))g.FillRectangle(fill,r);
   if(i==index&&image!=null){
    float w=image.Width*(100-b.L-b.R)/100f,h=image.Height*(100-b.T-b.B)/100f;
    float k=Math.Max(r.Width/w,r.Height/h);
    float sw=r.Width/k,sh=r.Height/k;
    var src=new RectangleF(image.Width*b.L/100f+(w-sw)/2,image.Height*b.T/100f+(h-sh)/2,sw,sh);
    var state=g.Save();
    if(b.Flip){g.TranslateTransform(r.Right+r.Left,0);g.ScaleTransform(-1,1);}
    g.DrawImage(image,r,src,GraphicsUnit.Pixel);g.Restore(state);
   }else TextRenderer.DrawText(g,"Камера "+(i+1),Font,r,Color.White,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
  }
  var rect=Rect(box);g.DrawRectangle(Pens.White,rect);
  foreach(var pt in Corners(rect))g.FillRectangle(Brushes.White,pt.X-4,pt.Y-4,8,8);
 }
 void CloseFeed(){
  var p=live;live=null;
  if(p!=null)try{if(!p.HasExited)p.Kill();p.WaitForExit(1500);}catch{}
  if(image!=null){image.Dispose();image=null;}
  preview.Text="Включить предпросмотр";info.Text="Предпросмотр выключен. Запись не ведётся.";stage.Invalidate();
 }
 void OpenFeed(){
  try{
   string name=names[index];if(name.Contains("\""))throw new Exception("Недопустимое имя устройства.");
   var si=new ProcessStartInfo(Engine.FF,"-nostdin -loglevel error -f dshow -i \"video="+name+"\" -an -vf fps=12,scale=640:-2 -c:v mjpeg -q:v 4 -f image2pipe pipe:1"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
   var p=Process.Start(si);p.BeginErrorReadLine();live=p;
   preview.Text="Выключить камеру";info.Text="Камера включена только для просмотра.";
   new Thread(()=>ReadFeed(p)){IsBackground=true}.Start();
  }catch(Exception e){CloseFeed();MessageBox.Show(e.Message);}
 }
 void ReadFeed(Process p){
  try{
   var input=p.StandardOutput.BaseStream;byte[] data=new byte[16384];int prev=-1;
   using(var buf=new MemoryStream())while(live==p){
    int n=input.Read(data,0,data.Length);if(n==0)break;
    for(int j=0;j<n;j++){
     int v=data[j];buf.WriteByte((byte)v);
     if(prev==255&&v==217){
      if(Interlocked.CompareExchange(ref pending,1,0)==0){
       byte[] frameData=buf.ToArray();
       BeginInvoke(new Action(()=>{
        Interlocked.Exchange(ref pending,0);
        if(live!=p)return;
        try{using(var m=new MemoryStream(frameData))using(var decoded=Image.FromStream(m)){
         var next=new Bitmap(decoded);if(image!=null)image.Dispose();image=next;stage.Invalidate();
        }}catch(ArgumentException){}
       }));
      }
      buf.SetLength(0);
     }
     prev=v;
    }
    if(buf.Length>4000000)break;
   }
  }catch{}
  if(live==p)try{BeginInvoke(new Action(()=>{if(live==p){CloseFeed();info.Text="Камера недоступна. Закройте другие программы с камерой.";}}));}catch{}
 }
}

