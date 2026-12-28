using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly:AssemblyTitle("Covenant Radio Setup")]
class Setup:Window {
 const string name="Covenant Radio";
 static readonly string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Covenant Radio");
 static readonly string exe=Path.Combine(dir,"CovenantRadio.exe");
 static Stream Resource(string key)=>Assembly.GetExecutingAssembly().GetManifestResourceStream(key);
 static void Extract(string path){
 Directory.CreateDirectory(Path.GetDirectoryName(path));
 var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
 try{
 using(var input=Resource("CovenantRadio.exe"))
 using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
 if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
 }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 static void Link(Environment.SpecialFolder folder,bool remove){
 var path=Path.Combine(Environment.GetFolderPath(folder),name+".lnk");
 if(remove&&!File.Exists(path))return;
 dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
 dynamic shortcut=shell.CreateShortcut(path);
 if(File.Exists(path)&&!string.Equals((string)shortcut.TargetPath,exe,StringComparison.OrdinalIgnoreCase))return;
 if(remove){File.Delete(path);return;}
 shortcut.TargetPath=exe;shortcut.WorkingDirectory=dir;shortcut.Description=name;shortcut.Save();
 }
 static Brush Paint(string code)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(code));
 Setup(){
 Title=name+" Setup";Width=524;SizeToContent=SizeToContent.Height;ResizeMode=ResizeMode.CanMinimize;WindowStartupLocation=WindowStartupLocation.CenterScreen;
 Background=Paint("#10101C");Foreground=Brushes.White;
 var root=new StackPanel();Content=root;
 var art=new BitmapImage();art.BeginInit();art.CacheOption=BitmapCacheOption.OnLoad;
 using(var s=Resource("vice.png")){art.StreamSource=s;art.EndInit();}
 root.Children.Add(new Border{Height=108,Background=new ImageBrush(art){Stretch=Stretch.UniformToFill},Child=new TextBlock{Text=name,FontWeight=FontWeights.Bold,FontSize=30,Padding=new Thickness(26,0,0,0),VerticalAlignment=VerticalAlignment.Center}});
 var form=new StackPanel{Margin=new Thickness(26,20,26,24)};root.Children.Add(form);
 var msg=new TextBlock{Text="Set up your GTA VI station, manage playlists and preview your mix. Game plugins are installed separately from the radio window.",FontSize=15,TextWrapping=TextWrapping.Wrap,LineHeight=23,Foreground=Paint("#D7D4E1")};form.Children.Add(msg);
 var desktop=new CheckBox{Content="Add a desktop shortcut",IsChecked=true,Foreground=Brushes.White,Margin=new Thickness(0,18,0,18),FontSize=14};form.Children.Add(desktop);
 var row=new StackPanel{Orientation=Orientation.Horizontal};form.Children.Add(row);
 void ActionButton(string label,Action action,bool primary=false){
 var button=new Button{Content=label,BorderThickness=new Thickness(0),FontWeight=FontWeights.SemiBold,Background=Paint(primary?"#FFCD82":"#292937"),Foreground=primary?Background:Brushes.White,Padding=new Thickness(18,10,18,10),Margin=new Thickness(0,0,9,0),FontSize=14};
 button.Click+=(o,e)=>{try{action();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Close Covenant Radio and try again");}};row.Children.Add(button);}
 ActionButton(File.Exists(exe)?"Update and open":"Install and open",()=>{
 Extract(exe);Link(Environment.SpecialFolder.Programs,false);
 if(desktop.IsChecked==true)Link(Environment.SpecialFolder.DesktopDirectory,false);
 Process.Start(exe);Close();},true);
 if(File.Exists(exe))ActionButton("Uninstall",()=>{
 if(MessageBox.Show(this,"Remove the desktop radio and its shortcuts? Saved stations, game plugins and music will stay in place.",name,MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
 File.Delete(exe);Link(Environment.SpecialFolder.Programs,true);Link(Environment.SpecialFolder.DesktopDirectory,true);Close();});
 ActionButton("Cancel",Close);
 }
 static Process Upgrade(int pid,string file,string args){
    if(pid>0){
        try{using(var parent=Process.GetProcessById(pid)){
            if(!parent.WaitForExit(30000))throw new IOException("Close Covenant Radio, then run setup again.");
        }}catch(ArgumentException){}
    }
    Extract(file);
    return Process.Start(file,args);
 }
 [STAThread] static int Main(string[] args){
 if(args.Contains("--smoke")){var w=new Setup();Extract(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Test","CovenantRadio.exe"));return 0;}
 if(args.Length==2&&args[0]=="--upgrade"&&int.TryParse(args[1],out var pid)){
    try{Upgrade(pid,exe,"");return 0;}
    catch(Exception error){MessageBox.Show(error.Message,"Radio update failed");return 1;}
 }
 if(args.Contains("--test-restart")){
    var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Test","Restart","CovenantRadio.exe");
    using(var child=Upgrade(0,file,"--smoke"))return child.WaitForExit(20000)?child.ExitCode:1;
 }
 return new Application().Run(new Setup());
 }
}