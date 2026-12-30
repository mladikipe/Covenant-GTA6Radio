using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static Covenant.RadioInstaller;

namespace Covenant {
 public partial class Shell {
  bool setupBusy;
  static Brush StudioBackdrop(){
   var image=new ImageBrush(ImageOf("@vice.png")){Stretch=Stretch.UniformToFill};
   var drawing=new DrawingGroup();
   using(var dc=drawing.Open()){
    var rect=new Rect(0,0,1400,900);
    dc.DrawRectangle(image,null,rect);
    dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection{
     new GradientStop(C("#C3040712"),0),new GradientStop(C("#BC251424"),.45),new GradientStop(C("#F7060810"),.92)},90),null,rect);
   }
   drawing.Freeze();return new DrawingBrush(drawing){Stretch=Stretch.UniformToFill};
  }
  static Border Glass(UIElement content,int radius=24,int pad=18){
   var plate=Surface(content,new LinearGradientBrush(C("#DE252330"),C("#EE10121B"),72),radius,pad,
    new LinearGradientBrush(C("#88FFFFFF"),C("#17FFFFFF"),62));
   return plate;
  }
  void Welcome(){
   var body=Col();body.MaxWidth=728;
   var pane=Glass(body,30,28);pane.Margin=new Thickness(32,38,32,28);
   pane.MaxWidth=800;pane.VerticalAlignment=VerticalAlignment.Center;
   scroll.Content=pane;
   var list=Col();string selected=null;
   var details=T("Looking for supported game folders…",14,muted);
   var health=T("Checking for updates…",12,muted);
   var path=T("",13,white);path.TextWrapping=TextWrapping.Wrap;
   var status=T("",14,gold);status.Visibility=Visibility.Collapsed;
   UpdatePackage newer=null;Button action=null,scan=null,browse=null,update=null;StackPanel options=null;
   action=Btn("Install",()=>Install(),true);action.MinWidth=150;action.Height=46;action.IsEnabled=false;
   scan=Btn("Scan again",()=>Scan());
   browse=Btn("Browse…",()=>{
    using(var d=new System.Windows.Forms.FolderBrowserDialog{Description="Select the folder containing the game executable",ShowNewFolderButton=false}){
     if(d.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
     var folder=PortRoot(d.SelectedPath);
     if(Detect(folder)==null){Result("No supported game executable in this folder. Choose the actual build directory.");return;}
     Pick(folder);
    }
   });
   update=Btn("Update Radio",()=>Update());update.Visibility=Visibility.Collapsed;
   options=Col(Pair(T("Game installation",17),Row(scan,browse)),Space(details,0,4,0,8),
    new ScrollViewer{Content=list,MaxHeight=185,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Space(path,0,10));
   body.Children.Add(Pair(Row(new Image{Source=ImageOf("@Radio.png"),Width=38,Height=38},Space(T("Covenant Radio",18),12)),T("SETUP   /   "+UpdatesFeed.Current,12,gold)));
   body.Children.Add(Space(T("Tune in to your game",32),0,22,0,3));
   body.Children.Add(T("Close GTA VI, then choose a build. Install adds VISE, Custom Radio and Glass to the selected folder. Existing station files stay in place.",14,muted));
   body.Children.Add(Space(options,0,18,0,14));
   body.Children.Add(status);
   body.Children.Add(Space(Pair(health,Row(update,action)),0,10));
   if(UiMotion&&!smokeMode)Reveal(pane,0,12,260);
   void Result(string text){status.Visibility=Visibility.Visible;status.Text=text;}
   void Pick(string folder){
    selected=folder;
    status.Visibility=Visibility.Collapsed;
    path.Text=Detect(folder).Name+"   /   "+folder;
    foreach(Button row in list.Children)row.Background=Tracker.Eq.Equals((string)row.Tag,folder)?Accent(.26):panel;
    action.Content=Ready(folder)?"Continue":"Install";action.IsEnabled=true;
   }
   async void Scan(){
    scan.IsEnabled=browse.IsEnabled=action.IsEnabled=false;
    status.Visibility=Visibility.Collapsed;list.Children.Clear();path.Text="";selected=null;
    try{
     var roots=smokeMode?new string[0]:await Task.Run(()=>new[]{Pref.SelectedRunner,Pref.LastPort}.Concat(Pref.RadioRoots??new string[0])
      .Concat(Discover()).Where(x=>Detect(x)!=null).Select(PortRoot).Distinct(Tracker.Eq).OrderByDescending(FolderVersion).ToArray());
     details.Text=roots.Length==0?"No game found. Browse to the folder with the game executable.":roots.Length+" available   ·   Choose the version you play.";
     foreach(var root in roots){
      var port=Detect(root);
      var row=Btn("",()=>Pick(root));row.Tag=root;
      var folder=T(root,12,muted);folder.TextTrimming=TextTrimming.CharacterEllipsis;folder.TextWrapping=TextWrapping.NoWrap;
      row.Content=Pair(Col(T(port.Name+"   /   "+Path.GetFileName(root),14),folder),T(Ready(root)?"Ready":"Select",13,gold));
      row.ToolTip=root;row.MinHeight=58;list.Children.Add(row);
     }
     if(roots.Length==1)Pick(roots[0]);
    }catch(Exception ex){details.Text="Scan interrupted. Browse to your game.";Result(Reason(ex));}
    finally{scan.IsEnabled=browse.IsEnabled=true;}
   }
   void Busy(bool value){
    setupBusy=value;options.IsEnabled=update.IsEnabled=!value;
    action.IsEnabled=!value&&selected!=null;
   }
   async void Install(){
    if(setupBusy||selected==null)return;
    string root=selected;Busy(true);
    try{
     var progress=new Progress<string>(s=>{if(setupBusy)Result(s+"…");});
     await Task.Run(()=>InstallStation(root,((IProgress<string>)progress).Report));
     Pref.RadioProfile=Detect(root).Name;Pref.LastPort=Pref.SelectedRunner=root;
     Pref.RadioExecutable=Detect(root).Executables.First(n=>File.Exists(Path.Combine(root,n)));
     Pref.RadioSetupComplete=true;
     if(!Save()){Pref.RadioSetupComplete=false;Result("Radio is installed. Retry to save your selection.");return;}
     Prompt(this,"Setup complete. VISE, Custom Radio and Glass are ready in\n"+root+"\n\nOpen the radio wheel in game to select Covenant.","Covenant Radio",MessageBoxButton.OK,MessageBoxImage.Information);
     OpenStudio();
    }catch(Exception e){
     Result(Reason(e));Prompt(this,"Setup incomplete. "+Reason(e)+"\n\nCheck this folder and retry.\n"+root,"Covenant Radio",MessageBoxButton.OK,MessageBoxImage.Warning);
    }finally{Busy(false);}
   }

   async void Check(){
    if(smokeMode||Pref.SkipUpdates){health.Text=smokeMode?"Offline preview":"Automatic checks are off";return;}
    try{
     var feed=await UpdatesFeed.Check();
     if(feed.Radio.Version>UpdatesFeed.Current){newer=feed.Radio;update.Visibility=Visibility.Visible;health.Text="Version "+newer.Version+" available";}
     else health.Text="Radio is up to date";
    }catch{health.Text="Update check unavailable. You can still run setup.";}
   }
   async void Update(){
    if(newer==null||setupBusy)return;
    Busy(true);
    try{
     Result("Verifying Radio update…");
     var bytes=await newer.Download(null);var dir=Path.Combine(home,"Updates");Directory.CreateDirectory(dir);
     var file=Path.Combine(dir,"CovenantRadioSetup.exe");PutInstaller(file,bytes,newer);
     using(var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file,"--upgrade "+System.Diagnostics.Process.GetCurrentProcess().Id){UseShellExecute=false})){
      if(p==null)throw new IOException("Could not start setup.");
     }
     setupBusy=false;Close();
    }catch(Exception e){Result(Reason(e));Busy(false);}
   }
   Scan();Check();
  }
 }
}