using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
[assembly:AssemblyTitle("LightReplay Setup")]
[assembly:AssemblyVersion("1.1.0.0")]
class Setup{
 [STAThread] static int Main(string[] args){
  Application.EnableVisualStyles();
  bool check=args.Length==1&&args[0]=="--verify";
  try{
   string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Programs\LightReplay");
   if(!check&&MessageBox.Show("Установить LightReplay для текущего пользователя и создать ярлык на рабочем столе?\n\n"+root+"\n\nТребуются Windows 11 x64 и NVIDIA с NVENC. Закройте предыдущую версию перед обновлением. Личные настройки сохранятся.","Установка LightReplay",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return 0;
   if(!check&&System.Diagnostics.Process.GetProcessesByName("LightReplay").Length!=0)throw new IOException("Сначала выберите «Выход» в меню LightReplay в трее.");
   using(var zip=new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("Payload"),ZipArchiveMode.Read)){
    foreach(var item in zip.Entries){
     string path=Path.GetFullPath(Path.Combine(root,item.FullName));
     if(!path.StartsWith(root+@"\",StringComparison.OrdinalIgnoreCase))throw new IOException();
     if(check){using(var input=item.Open())input.CopyTo(Stream.Null);continue;}
     Directory.CreateDirectory(Path.GetDirectoryName(path));
     if(item.Name.Length>0)item.ExtractToFile(path,true);
    }
   }
   if(check)return 0;
   dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
   string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
   string link=Path.Combine(desktop,"LightReplay.lnk");
   string exe=Path.Combine(root,"LightReplay.exe");
   if(File.Exists(link)&&!String.Equals((string)shell.CreateShortcut(link).TargetPath,exe,StringComparison.OrdinalIgnoreCase))link=Path.Combine(desktop,"LightReplay (установленный).lnk");
   dynamic sc=shell.CreateShortcut(link);sc.TargetPath=exe;sc.WorkingDirectory=root;sc.Save();
   if(MessageBox.Show("LightReplay установлен. Открыть программу? Захват останется выключенным.","LightReplay",MessageBoxButtons.YesNo)==DialogResult.Yes)System.Diagnostics.Process.Start(exe);
   return 0;
  }catch(Exception e){if(!check)MessageBox.Show(e.Message,"Ошибка установки");return 1;}
 }
}
