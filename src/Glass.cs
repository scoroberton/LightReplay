using System.IO;using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Linq;
static class Glass {
 public static Color C(int rgb){return Color.FromArgb(255,Color.FromArgb(rgb));}
 public static GraphicsPath Round(Rectangle r,int a){
  var p=new GraphicsPath();int d=a*2;
  p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
  p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
 }
 public static void Surface(Graphics g,Rectangle r,int radius,Color top,Color bottom,Color rim){
  g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var path=Round(r,radius))
  using(var fill=new LinearGradientBrush(r,top,bottom,85f))
  using(var edge=new LinearGradientBrush(r,rim,Color.FromArgb(20,Color.White),80f))
  using(var pen=new Pen(edge)){g.FillPath(fill,path);g.DrawPath(pen,path);}
 }
 public static void Glow(Graphics g,int x,int y,int w,int h,Color c){
  using(var p=new GraphicsPath()){p.AddEllipse(x,y,w,h);using(var b=new PathGradientBrush(p)){
   b.CenterColor=c;b.SurroundColors=new[]{Color.FromArgb(0,c)};g.FillPath(b,p);
  }}
 }
}
class GlassButton:Button {
 public int mode;
 public Bitmap Mark;
 bool hover,down;
 public GlassButton(){DoubleBuffered=true;Cursor=Cursors.Hand;SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint,true);}
 protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
 protected override void OnMouseLeave(EventArgs e){hover=down=false;Invalidate();base.OnMouseLeave(e);}
 protected override void OnMouseDown(MouseEventArgs e){down=true;Invalidate();base.OnMouseDown(e);}
 protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;
  if(Parent.BackgroundImage!=null)g.DrawImageUnscaled(Parent.BackgroundImage,-Left,-Top);else g.Clear(Parent.BackColor);
  bool bright=Enabled&&(mode==1||mode==2);
  Color a=bright?Glass.C(mode==1?0xC4B6FF:0xFFB8CC):Color.FromArgb(Enabled?(hover?39:28):13,Color.White);
  Color b=bright?Glass.C(mode==1?0x876DFF:0xEE88A6):Color.FromArgb(Enabled?12:5,Color.White);
  if(down){var t=a;a=b;b=t;}
  Glass.Surface(e.Graphics,new Rectangle(1,1,Width-3,Height-3),mode==3?10:15,a,b,Color.FromArgb(Enabled&&(hover||Focused)?98:62,Color.White));
  var ink=bright?Glass.C(0x0B1920):Enabled?Glass.C(mode==3?0xC5D6EF:0xF5FAFF):Glass.C(0x8390A5);
  var flags=TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
  if(Mark!=null&&String.IsNullOrEmpty(Text)){
   int x=(Width-Mark.Width)/2,y=(Height-Mark.Height)/2;
   if(Enabled)g.DrawImageUnscaled(Mark,x,y);
   else ControlPaint.DrawImageDisabled(g,Mark,x,y,Glass.C(0x302842));
   return;
  }
  int pad=Mark==null?0:Mark.Width+8;
  int tw=TextRenderer.MeasureText(g,Text,Font,new Size(2000,Height),flags).Width;
  int left=Math.Max(8,(Width-pad-tw)/2);
  if(Mark!=null){
   int y=(Height-Mark.Height)/2;
   if(Enabled)g.DrawImageUnscaled(Mark,left,y);
   else ControlPaint.DrawImageDisabled(g,Mark,left,y,Glass.C(0x302842));
  }
  var rect=new Rectangle(left+pad,0,Width-left-pad-5,Height);
  if(tw>rect.Width&&mode==3){
   using(var small=new Font("Segoe UI",11,GraphicsUnit.Pixel))TextRenderer.DrawText(g,Text,small,rect,ink,flags|TextFormatFlags.EndEllipsis);
  }else TextRenderer.DrawText(g,Text,Font,rect,ink,flags|TextFormatFlags.EndEllipsis);
 }
}class GlassSelect:ComboBox {
 public GlassSelect(){SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=27;Cursor=Cursors.Hand;}
 protected override void OnDrawItem(DrawItemEventArgs e){
  if(e.Index<0)return;
  using(var b=new SolidBrush(Glass.C((e.State&DrawItemState.Selected)!=0?0x57428C:0x242131)))e.Graphics.FillRectangle(b,e.Bounds);
  TextRenderer.DrawText(e.Graphics,Items[e.Index].ToString(),Font,e.Bounds,Color.White,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.SingleLine);
 }
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;if(Parent.BackgroundImage!=null)g.DrawImage(Parent.BackgroundImage,ClientRectangle,Bounds,GraphicsUnit.Pixel);else g.Clear(Parent.BackColor);
  Glass.Surface(g,new Rectangle(0,0,Width-1,Height-1),10,Glass.C(0x343043),Glass.C(0x242131),Color.FromArgb(Focused?135:45,Color.White));
  g.DrawImageUnscaled(Glyph.Arrow,Width-25,(Height-14)/2);
  TextRenderer.DrawText(g,Text,Font,new Rectangle(9,0,Width-37,Height),Enabled?Color.White:Color.LightSteelBlue,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
 }
 protected override void OnResize(EventArgs e){base.OnResize(e);if(Width>24&&Height>21)using(var p=Glass.Round(ClientRectangle,10)){var old=Region;Region=new Region(p);if(old!=null)old.Dispose();}}
 protected override void OnSelectedIndexChanged(EventArgs e){base.OnSelectedIndexChanged(e);Invalidate();}
}
partial class App {
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int a,ref int v,int len);
 Bitmap backdrop;
 static Font Face(float px,bool bold=false){return new Font(bold?"Segoe UI Semibold":"Segoe UI",px,FontStyle.Regular,GraphicsUnit.Pixel);}
 void Theme(Button change,LinkLabel exit){
  DoubleBuffered=true;AutoScroll=false;ClientSize=new Size(794,594);BackColor=Glass.C(0x0A0A0A);
  int yes=1,round=2,bar=0x0A0A0A;
  DwmSetWindowAttribute(Handle,20,ref yes,4);DwmSetWindowAttribute(Handle,33,ref round,4);DwmSetWindowAttribute(Handle,35,ref bar,4);
  var labels=Controls.OfType<Label>().Where(x=>!(x is LinkLabel)).ToArray();
  Action<string,int,int,int,int,float,bool> label=(name,x,y,w,h,px,bold)=>{
   var c=Caption(name,x,y,w,h,10);c.Font=Face(px,bold);c.ForeColor=bold?Color.White:Glass.C(0xCCC5E0);
  };
  foreach(var l in labels)if(l!=status&&l!=detail)l.Visible=false;
  label("LightReplay",77,15,192,36,26,true);
  label("Весь выбранный экран",79,49,193,20,13,false);
  status.SetBounds(489,19,265,46);status.Font=Face(21,true);
  label("Видео",69,99,220,26,18,true);
  string[] names={"Длительность","Разрешение","Качество","Частота кадров"};
  ComboBox[] boxes={duration,size,quality,fps};
  for(int i=0;i<4;i++){
   int x=44+i%2*178,y=132+i/2*66;
   label(names[i],x,y,165,21,13,false);
   boxes[i].Font=Face(14);boxes[i].SetBounds(x,y+24,166,35);
  }
  label("Звук рабочего стола",69,285,220,26,18,true);
  outputs.SetBounds(44,323,344,108);outputs.Font=Face(13);outputs.HorizontalScrollbar=true;outputs.Height=108;outputs.BackColor=Glass.C(0x211E2B);
  using(var p=Glass.Round(outputs.ClientRectangle,10))outputs.Region=new Region(p);
  label("Микрофон",66,440,280,21,13,false);
  mic.Font=Face(14);mic.SetBounds(44,465,344,35);mic.DropDownWidth=400;
  label("Откаты",471,99,153,26,18,true);
  label("Запись экрана",471,285,179,26,18,true);
  Button[] acts={toggle,save,startRecord,endRecord};
  for(int i=0;i<4;i++){
   int y=141+(i/2)*186+(i%2)*54;
   acts[i].SetBounds(444,y,189,44);acts[i].Font=Face(14,true);
   bind[i].SetBounds(641,y,108,44);bind[i].Font=Face(13,true);
   ((GlassButton)bind[i]).mode=3;
  }
  ((GlassButton)toggle).Mark=Glyph.Start;((GlassButton)save).Mark=Glyph.Save;
  ((GlassButton)startRecord).Mark=Glyph.Record;((GlassButton)endRecord).Mark=Glyph.End;
  ((GlassButton)change).Mark=Glyph.Folder;
  ((GlassButton)toggle).mode=1;((GlassButton)startRecord).mode=2;((GlassButton)endRecord).mode=2;
  detail.SetBounds(454,433,286,71);detail.ForeColor=Glass.C(0xCDC7E2);detail.Font=Face(14);
  location.LinkColor=Glass.C(0xC9BAFF);
  location.SetBounds(44,546,214,30);location.Font=Face(15,true);location.LinkBehavior=LinkBehavior.HoverUnderline;
  change.SetBounds(460,535,203,41);change.Text="Изменить папку";change.Font=Face(14,true);
  exit.SetBounds(701,546,75,27);exit.Font=Face(14);exit.LinkBehavior=LinkBehavior.HoverUnderline;
  foreach(Control c in Controls)if(c is Label)c.BackColor=Color.Transparent;
  var choose=(GlassButton)ActionButton("Выбрать фон",278,23,(s,e)=>ChooseBackground());
  choose.SetBounds(278,23,153,39);choose.Font=Face(14,true);choose.Mark=Glyph.Picture;
  resetBg=(GlassButton)ActionButton("",437,23,(s,e)=>ChangeBackground(null));
  resetBg.SetBounds(439,23,39,39);resetBg.Mark=Glyph.Reset;resetBg.AccessibleName="Вернуть стандартный фон";
  hint.SetToolTip(resetBg,"Вернуть стандартный фон");
  ResetButton(292,96,0,"Видео • 5 минут, как на экране, 12 Мбит/с, 30 FPS");
  ResetButton(653,96,1,"Откаты • Home и F11");
  ResetButton(653,282,2,"Запись • Ctrl+F9 и Ctrl+F10");
  try{RenderBackground(File.Exists(bgPath)?bgPath:null);}catch{RenderBackground(null);}
  CenterToScreen();
 }
 GlassButton resetBg;
 readonly string bgPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wallpaper.png");
 void ChooseBackground(){
  using(var dlg=new OpenFileDialog{Title="Выберите фон LightReplay",Filter="Изображения|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic;*.avif|Все файлы|*.*",RestoreDirectory=true}){
   if(dlg.ShowDialog(this)==DialogResult.OK)ChangeBackground(dlg.FileName);
  }
 }
 static Bitmap FitPicture(string path){
  var source=new System.Windows.Media.Imaging.BitmapImage();
  source.BeginInit();
  source.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
  source.UriSource=new Uri(path,UriKind.Absolute);
  source.DecodePixelWidth=1588;
  source.EndInit();
  var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
  encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source));
  using(var stream=new MemoryStream()){
   encoder.Save(stream);stream.Position=0;
   using(var pic=Image.FromStream(stream)){
    var canvas=new Bitmap(794,594);
    using(var g=Graphics.FromImage(canvas)){
     g.Clear(Color.FromArgb(12,10,19));
     g.InterpolationMode=InterpolationMode.HighQualityBicubic;
     double k=Math.Max(794.0/pic.Width,594.0/pic.Height);
     int w=(int)Math.Ceiling(pic.Width*k),h=(int)Math.Ceiling(pic.Height*k);
     g.DrawImage(pic,new Rectangle((794-w)/2,(594-h)/2,w,h));
    }
    return canvas;
   }
  }
 }
 void ChangeBackground(string path){
  try{
   if(path==null){File.Delete(bgPath);RenderBackground(null);detail.Text="Стандартный фон восстановлен.";return;}
   using(var pic=FitPicture(path)){
    string tmp=bgPath+".tmp";
    pic.Save(tmp,System.Drawing.Imaging.ImageFormat.Png);
    if(File.Exists(bgPath))File.Replace(tmp,bgPath,null);else File.Move(tmp,bgPath);
   }
   RenderBackground(bgPath);
   detail.Text="Фон изменён. Кнопка со стрелкой вернёт стандартный фон.";
  }catch(Exception ex){MessageBox.Show(this,"Не удалось применить изображение. Попробуйте PNG или JPEG.\n"+ex.Message,"Фон LightReplay");}
 }
 void RenderBackground(string path){
  var old=backdrop;
  backdrop=new Bitmap(794,594);
  using(var g=Graphics.FromImage(backdrop)){
   g.Clear(BackColor);
   Glass.Glow(g,-370,-330,1050,890,Color.FromArgb(107,85,54,165));
   Glass.Glow(g,250,10,960,760,Color.FromArgb(133,83,56,164));
   Glass.Glow(g,400,-170,630,510,Color.FromArgb(96,72,49,133));
   if(path!=null){
    using(var pic=Image.FromFile(path))g.DrawImageUnscaled(pic,0,0);
    using(var dim=new SolidBrush(Color.FromArgb(148,7,6,16)))g.FillRectangle(dim,0,0,794,594);
   }
   foreach(var r in new[]{new Rectangle(22,86,388,432),new Rectangle(423,86,349,177),new Rectangle(423,274,349,244)})
    Glass.Surface(g,r,24,path==null?Color.FromArgb(32,225,222,255):Color.FromArgb(113,28,24,44),Color.FromArgb(115,18,17,26),Color.FromArgb(77,Color.White));
   Glass.Surface(g,new Rectangle(29,20,39,39),13,Glass.C(0x344E59),Glass.C(0x182634),Color.FromArgb(100,Color.White));
   g.DrawImageUnscaled(Glyph.Replay,36,27);
   g.DrawImageUnscaled(Glyph.Video,45,103);g.DrawImageUnscaled(Glyph.Audio,45,289);g.DrawImageUnscaled(Glyph.Mic,45,443);
   g.DrawImageUnscaled(Glyph.Time,446,103);g.DrawImageUnscaled(Glyph.Camera,446,289);
   Glass.Surface(g,new Rectangle(439,429,316,75),16,Color.FromArgb(11,255,255,255),Color.FromArgb(5,255,255,255),Color.FromArgb(23,255,255,255));
   using(var line=new Pen(Color.FromArgb(32,Color.White)))g.DrawLine(line,44,274,386,274);
  }
  BackgroundImage=backdrop;BackgroundImageLayout=ImageLayout.None;
  foreach(Control c in Controls)if(c is Label&&c.Width>0&&c.Height>0&&backdrop.Width>=c.Right&&backdrop.Height>=c.Bottom){
   var previous=c.BackgroundImage;c.BackColor=BackColor;c.BackgroundImage=backdrop.Clone(c.Bounds,backdrop.PixelFormat);c.BackgroundImageLayout=ImageLayout.None;if(previous!=null)previous.Dispose();
  }
  resetBg.Enabled=path!=null;Invalidate(true);if(old!=null)old.Dispose();
 }
}




