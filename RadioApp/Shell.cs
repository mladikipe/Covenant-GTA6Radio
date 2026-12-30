using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Linq;
[assembly:AssemblyTitle("Covenant Radio")]

namespace Covenant {
public class RadioPreset {public string Name,Source,Links;public string[] Tracks;}
public class Game { public string RadioFolder,Path,RadioDownloads;}
public class Settings {public bool RadioSetupComplete;public bool KeepRadioZips;public bool SkipUpdates;public double Bass,Mids,Highs,Fade; public string LastPort,RadioExecutable,RadioProfile,SelectedRunner,RadioCache; public string[] RadioRoots;public List<RadioPreset> Stations=new List<RadioPreset>();}
static class Tracker {public static StringComparer Eq=StringComparer.OrdinalIgnoreCase;}
static class Signature {public static FontFamily Face=new FontFamily("Segoe UI");}
public partial class Shell:Window {
Settings data=new Settings(); Settings Pref=>data;
static Brush white=Brushes.White,clear=Brushes.Transparent,muted=B("#CBC9D3"),panel=B("#453F4556"),gold=B("#FFDABB");
static Color C(string s)=>(Color)ColorConverter.ConvertFromString(s);
static SolidColorBrush B(string s)=>new SolidColorBrush(C(s));
Brush Accent(double alpha)=>new SolidColorBrush(((SolidColorBrush)gold).Color){Opacity=alpha};
bool UiMotion=>SystemParameters.ClientAreaAnimation;
double W=>scroll.ViewportWidth;
ScrollViewer scroll=new ScrollViewer();
static void Reveal(FrameworkElement v,int d,int y,int ms){
 if(!SystemParameters.ClientAreaAnimation)return;
 var shift=new TranslateTransform();v.RenderTransform=shift;
 var slide=new System.Windows.Media.Animation.DoubleAnimation(y,0,TimeSpan.FromMilliseconds(ms)){
 BeginTime=TimeSpan.FromMilliseconds(d),FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop,
 EasingFunction=new System.Windows.Media.Animation.QuarticEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut}};
 shift.BeginAnimation(TranslateTransform.YProperty,slide);
}
static MessageBoxResult Prompt(Window w,string s,string t,MessageBoxButton b=MessageBoxButton.OK,MessageBoxImage icon=MessageBoxImage.None,MessageBoxResult def=MessageBoxResult.None)=>MessageBox.Show(w,s,t,b,icon,def);
void ReportWindow(string t,string s)=>Prompt(this,s,t);
    TextBox FieldBox(string text,int height=38)=>new TextBox{Text=text??"",Height=height,Background=ink,Foreground=white,CaretBrush=gold,SelectionBrush=gold,Padding=new Thickness(10,5,10,5),VerticalContentAlignment=VerticalAlignment.Center,BorderThickness=new Thickness(0),FontSize=14,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
        static async Task<T> FinishMedia<T>(Windows.Foundation.IAsyncOperation<T> op){
            for(int i=0;i<40&&op.Status==Windows.Foundation.AsyncStatus.Started;i++)await Task.Delay(25).ConfigureAwait(false);
            if(op.Status!=Windows.Foundation.AsyncStatus.Completed){op.Cancel();return default(T);}
            return op.GetResults();
        }
static Brush ink=B("#D411111A");
static byte[] Bytes(string name){
 using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
 using(var buf=new MemoryStream()){stream.CopyTo(buf);return buf.ToArray();}
}
static BitmapImage ImageOf(string name){
 var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;
 using(var m=new MemoryStream(Bytes(name.TrimStart('@')))){b.StreamSource=m;b.EndInit();}
 b.Freeze();return b;
}
static void Click(FrameworkElement v,Action act,string text){
 v.Cursor=Cursors.Hand;v.Focusable=true;v.ToolTip=text;
 v.MouseLeftButtonUp+=(o,e)=>{e.Handled=true;act();};
 v.KeyDown+=(o,e)=>{if(e.Key==Key.Enter||e.Key==Key.Space){e.Handled=true;act();}};
}
static readonly string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CovenantRadio");
static readonly string config=Path.Combine(home,"radio.json");
static readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=16777216};
bool Save(){
 try{
 Directory.CreateDirectory(home);
 File.WriteAllText(config+".tmp",json.Serialize(data));
 if(File.Exists(config))File.Replace(config+".tmp",config,config+".bak");else File.Move(config+".tmp",config);
 return true;
 }catch(Exception e){Prompt(this,e.Message,"Could not save radio settings");return false;}
}
static readonly ControlTemplate skin=(ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
<Border Name='frame' Background='{TemplateBinding Background}' CornerRadius='17' BorderThickness='1' BorderBrush='#37FFFFFF' Padding='{TemplateBinding Padding}'>
<Grid><ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center'/><Border Name='light' Margin='-6,-2' CornerRadius='14' /></Grid></Border>
<ControlTemplate.Triggers>
<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='light' Property='Background' Value='#17FFFFFF'/></Trigger>
<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='frame' Property='BorderBrush' Value='#FFDABB'/></Trigger>
<Trigger Property='IsPressed' Value='True'><Setter TargetName='frame' Property='Opacity' Value='.72'/></Trigger>
<Trigger Property='IsEnabled' Value='False'><Setter TargetName='frame' Property='Opacity' Value='.45'/></Trigger>
</ControlTemplate.Triggers></ControlTemplate>");
Button Btn(string title,Action action,bool primary=false){
var b=new Button{Template=skin,Content=title,Background=primary?gold:panel,Foreground=primary?ink:white,Padding=new Thickness(10,4,10,4),Cursor=Cursors.Hand,Margin=new Thickness(3),MinHeight=34};
var depth=new System.Windows.Media.ScaleTransform();b.RenderTransformOrigin=new Point(.5,.5);b.RenderTransform=depth;
 void Press(double target,int ms){
 if(!UiMotion)return;
 var curve=new System.Windows.Media.Animation.CubicEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut};
 foreach(var axis in new[]{ScaleTransform.ScaleXProperty,ScaleTransform.ScaleYProperty})
 depth.BeginAnimation(axis,new System.Windows.Media.Animation.DoubleAnimation((double)depth.GetValue(axis),target,TimeSpan.FromMilliseconds(ms)){EasingFunction=curve});}
 b.PreviewMouseLeftButtonDown+=(s,e)=>Press(.97,60);b.LostMouseCapture+=(s,e)=>Press(1,155);
 b.Click+=(o,e)=>action();return b;}
bool smokeMode;
Action showUpdateTest;
static void PutInstaller(string path,byte[] bytes,UpdatePackage package){
 var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
 try{
  File.WriteAllBytes(temp,bytes);
  if(!package.Matches(File.ReadAllBytes(temp))||AssemblyName.GetAssemblyName(temp).Version.ToString(3)!=package.Version.ToString())
    throw new IOException("The setup version did not match the release.");
  if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
 }finally{if(File.Exists(temp))File.Delete(temp);}
}
Shell(bool test){
 smokeMode=test;
 if(!test&&File.Exists(config))data=json.Deserialize<Settings>(File.ReadAllText(config))??new Settings();
 Title="Covenant Radio";Background=B("#0E0F18");Foreground=white;
 FontFamily=Signature.Face;WindowStartupLocation=WindowStartupLocation.CenterScreen;
 Width=Math.Min(SystemParameters.WorkArea.Width,1250);Height=Math.Min(SystemParameters.WorkArea.Height,850);
 MinWidth=720;MinHeight=440;UseLayoutRounding=true;
 scroll.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;scroll.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
 Content=scroll;scroll.Background=StudioBackdrop();
 scroll.SizeChanged+=(o,e)=>fitRadio?.Invoke();Loaded+=(o,e)=>fitRadio?.Invoke();
 Closing+=(o,e)=>e.Cancel=setupBusy||(releaseRadio!=null&&!releaseRadio());
 Closed+=(o,e)=>DisconnectRemote();
 KeyDown+=(o,e)=>{if(e.Key==Key.Escape)radioBack?.Invoke();};
 if(test||Pref.RadioSetupComplete&&RadioInstaller.Ready(Pref.SelectedRunner))OpenStudio();
 else Loaded+=(o,e)=>Welcome();
}
void OpenStudio(){
 BuildRadio(new Game());radioView.Margin=new Thickness(20);scroll.Content=radioView;
 scroll.ScrollToTop();if(!smokeMode&&UiMotion)Reveal(radioView,0,12,245);
 Dispatcher.BeginInvoke(new Action(()=>fitRadio?.Invoke()));
}
[STAThread] static int Main(string[] args){
 try{
 bool test=args.Contains("--smoke");
 AppDomain.CurrentDomain.AssemblyResolve+=(o,e)=>new AssemblyName(e.Name).Name=="NAudio"?Assembly.Load(Bytes("NAudio.dll")):
 new AssemblyName(e.Name).Name=="QRCoder"?Assembly.Load(Bytes("QRCoder.dll")):null;
 var a=new Application();
 var fontRoot=Path.Combine(test?AppDomain.CurrentDomain.BaseDirectory:home,"Fonts");
 Directory.CreateDirectory(fontRoot);
 foreach(var face in new[]{"Poppins-Regular.ttf","Poppins-SemiBold.ttf","Poppins-Bold.ttf","OFL.txt","NAudio.txt","QRCoder-LICENSE.txt"}){
 var file=Path.Combine(fontRoot,face);var bytes=Bytes(face);
 if(!File.Exists(file)||!File.ReadAllBytes(file).SequenceEqual(bytes))File.WriteAllBytes(file,bytes);}
 Signature.Face=new FontFamily(new Uri(fontRoot+Path.DirectorySeparatorChar),"./#Poppins");
 var w=new Shell(test);
 if(test){
 w.ShowInTaskbar=false;w.Left=-20000;w.WindowStartupLocation=WindowStartupLocation.Manual;w.ShowActivated=false;w.Show();
 if(args.Contains("--updates"))w.showUpdateTest();
 if(args.Contains("--welcome"))w.Welcome();
 if(args.Contains("--phone-test"))CheckRemote();
 foreach(int width in new[]{1240,800}){
 w.Width=width;w.UpdateLayout();w.fitRadio();w.UpdateLayout();
 var img=new RenderTargetBitmap((int)w.scroll.ActualWidth,(int)w.scroll.ActualHeight,96,96,PixelFormats.Pbgra32);
 img.Render(w.scroll);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(img));
 using(var fs=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,(args.Contains("--welcome")?"welcome":args.Contains("--updates")?"update":"")+width+".png")))png.Save(fs);}
 w.Close();return 0;}
 return a.Run(w);
 }catch(Exception ex){if(args.Contains("--smoke"))File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"error.log"),ex.ToString());else MessageBox.Show(ex.Message,"Covenant Radio");return 1;}
}
}}
