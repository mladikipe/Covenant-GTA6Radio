using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using static Covenant.RadioInstaller;
namespace Covenant {
 public partial class Shell {
  StackPanel radioView;
  Func<bool> releaseRadio;
  Action radioBack,fitRadio;
  void BuildRadio(Game game){
   var w=this;
   var radioFont=Signature.Face;
   TextBlock T(string label,double size=14,Brush tone=null){
    var text=Shell.T(label,Math.Max(12,size),tone);text.FontFamily=radioFont;
    if(size>=15)text.FontWeight=FontWeights.SemiBold;
    return text;
   }
   Action pulse=null;
   var rootPanel=new StackPanel{UseLayoutRounding=true};
   var layout=new StackPanel();
   var subpage=new StackPanel{Visibility=Visibility.Collapsed};
   rootPanel.Children.Add(layout);rootPanel.Children.Add(subpage);
   bool applying=false;
   Action onBack=null;
   void Back(){
    if(applying)return;
    onBack?.Invoke();onBack=null;subpage.Children.Clear();
    subpage.Visibility=Visibility.Collapsed;layout.Visibility=Visibility.Visible;
    scroll.ScrollToTop();if(UiMotion)Reveal(layout,0,7,190);
   }
   void PanelPage(FrameworkElement content,Action cleanup=null){
    if(applying)return;
    onBack=cleanup;layout.Visibility=Visibility.Collapsed;
    subpage.Children.Clear();
    subpage.Children.Add(Space(Pair(T("GTA VI    /    COVENANT RADIO",13,gold),Btn("Back to radio",Back)),0,0,0,12));
    subpage.Children.Add(Surface(content,new LinearGradientBrush(C("#272338"),C("#121421"),68),22,24,B("#30FFFFFF")));
    subpage.Visibility=Visibility.Visible;
    scroll.ScrollToTop();if(UiMotion)Reveal(subpage,0,10,225);
   }
   var message=T("",13,gold);
   var empty=T("Your queue is empty\nDrop audio here or choose Add tracks",15,muted);
   empty.Foreground=muted;empty.VerticalAlignment=VerticalAlignment.Center;empty.Margin=new Thickness(0);empty.TextAlignment=TextAlignment.Center;empty.IsHitTestVisible=false;
   Button Small(string label,Action action,bool primary=false){
    var btn=Btn(label,action,primary);btn.FontFamily=radioFont;btn.FontSize=13;btn.FontWeight=FontWeights.SemiBold;btn.Height=40;
    btn.Margin=new Thickness(3,0,3,0);return btn;
   }
   var portList=new StackPanel();
   var portStatus=T("",13,muted);
   var tabs=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=4};
   var pages=new Grid{MinHeight=358};
   var tabButtons=new List<Button>();
   void Tab(int selected){
    for(int i=0;i<tabButtons.Count;i++){
     var active=i==selected;
     tabButtons[i].Background=active?Accent(.19):clear;tabButtons[i].Foreground=active?gold:muted;
     pages.Children[i].Visibility=active?Visibility.Visible:Visibility.Collapsed;
     if(active&&UiMotion&&pages.IsLoaded)Reveal((FrameworkElement)pages.Children[i],0,6,180);
    }
   }
   void Page(string name,UIElement body){
    int index=tabButtons.Count;var btn=Small(name,()=>Tab(index));tabButtons.Add(btn);tabs.Children.Add(btn);
    pages.Children.Add(body);
   }
   string selected=null;
   string Root()=>selected;
   StationPort activeProfile=null,viewProfile=null;
   var known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   bool Matches(StationPort p,string path)=>p!=null&&Detect(path)!=null&&p.Matches(path);
   StationPort Current()=>Matches(activeProfile,selected)?activeProfile:Detect(selected);

   var station=FieldBox("Covenant",42);station.VerticalScrollBarVisibility=ScrollBarVisibility.Disabled;station.FontFamily=radioFont;station.MaxLength=60;station.Background=ink;
   var songs=new List<string>();
   var queue=new ListBox{Height=155,Padding=new Thickness(8,6,8,6),FontFamily=radioFont,Background=Brushes.Transparent,Foreground=white,BorderThickness=new Thickness(0),FontSize=14};
   ScrollViewer.SetVerticalScrollBarVisibility(queue,ScrollBarVisibility.Auto);
   ScrollViewer.SetHorizontalScrollBarVisibility(queue,ScrollBarVisibility.Disabled);
   var count=T("Queue   /   0",17,white);var now=T("Select a track to preview",15);
   var links=FieldBox("",76);links.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;links.FontFamily=radioFont;links.AcceptsReturn=true;links.VerticalContentAlignment=VerticalAlignment.Top;links.TextWrapping=TextWrapping.Wrap;links.Background=ink;
   var sources=new[]{"local","spotify","youtube"};
   string source="local";
   var options=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
   var switchLook=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='CheckBox'>
    <DockPanel Background='Transparent'>
     <Border Name='track' Width='36' Height='21' CornerRadius='11' BorderBrush='#50FFFFFF' BorderThickness='1' Background='#44847F90' Margin='0,0,9,0'>
      <Border Name='pin' CornerRadius='9' Height='15' Width='15' Background='#FFFDFB' HorizontalAlignment='Left' Margin='2'/>
     </Border><TextBlock VerticalAlignment='Center' Text='{Binding Content, RelativeSource={RelativeSource TemplatedParent}}' Foreground='{TemplateBinding Foreground}' TextWrapping='Wrap'/>
    </DockPanel>
    <ControlTemplate.Triggers>
     <Trigger Property='IsChecked' Value='True'><Setter TargetName='track' Property='Background' Value='#FFCAAB'/><Setter TargetName='pin' Property='Background' Value='#401A22'/><Setter TargetName='pin' Property='HorizontalAlignment' Value='Right'/></Trigger>
     <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='track' Property='BorderBrush' Value='White'/></Trigger>
     <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='track' Property='BorderBrush' Value='#DEFFFFFF'/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate>");
   CheckBox Option(string title){
    var c=new CheckBox{Template=switchLook,Cursor=System.Windows.Input.Cursors.Hand,Foreground=white,Content=title,IsChecked=true,Margin=new Thickness(4,6,8,5)};options.Children.Add(c);return c;
   }
   var pause=Option("Pause on exit");var resume=Option("Remember position");var shuffle=Option("Start shuffled");shuffle.IsChecked=false;
   var muffle=Option("Muffle outside car");var loop=Option("Loop playlist");var normalize=Option("Normalize volume");
   var hint=T("",13,muted);hint.TextWrapping=TextWrapping.Wrap;
   var selector=new WrapPanel();var choices=new List<Button>();
   void Source(string id){
    source=sources.Contains(id)?id:"local";
    for(int i=0;i<choices.Count;i++){bool on=sources[i]==source;choices[i].Foreground=on?ink:white;choices[i].Background=on?gold:panel;}
    hint.Text=source=="youtube"?"Paste one YouTube link per line.":source=="spotify"?"Open Spotify on this PC and start a song.":"Add tracks to the queue, then choose Apply station.";
    links.Visibility=source=="youtube"?Visibility.Visible:Visibility.Collapsed;
   }
   foreach(var label in new[]{"Local music","Spotify","YouTube"}){
    var key=sources[choices.Count];var b=Small(label,()=>Source(key));choices.Add(b);selector.Children.Add(b);
   }
   Source(source);
   AudioDeck deck=null,tail=null;
   var fallback=new MediaPlayer();
   bool systemAudio=false;
   var volume=new Slider{Minimum=0,Maximum=1,Value=.6,Width=112,VerticalAlignment=VerticalAlignment.Center};
   var seek=new Slider{Minimum=0,Maximum=1,IsEnabled=false,IsMoveToPointEnabled=true};
   var time=T("0:00  /  0:00",12,muted);time.Width=105;time.TextAlignment=TextAlignment.Right;
   var art=new Image{Width=55,Height=55,Stretch=Stretch.UniformToFill,Source=ImageOf("@Radio.png")};
   var bass=new Slider{Minimum=-9,Maximum=9,Value=Pref.Bass,Width=200};
   var mids=new Slider{Minimum=-9,Maximum=9,Value=Pref.Mids,Width=200};
   var highs=new Slider{Minimum=-9,Maximum=9,Value=Pref.Highs,Width=200};
   var fade=new Slider{Minimum=0,Maximum=8,Value=Pref.Fade,Width=200,IsSnapToTickEnabled=true,TickFrequency=1};
   var mix=new StackPanel();
   void MixRow(string name,Slider slider,string unit){
    var label=T("",13,muted);
    void Update(){label.Text=name+"   "+slider.Value.ToString("0.#")+unit;deck?.Tune(bass.Value,mids.Value,highs.Value);}
    slider.ValueChanged+=(s,e)=>Update();Update();
    mix.Children.Add(Space(Pair(label,slider),0,8));
   }
   MixRow("Bass",bass," dB");MixRow("Mids",mids," dB");MixRow("Treble",highs," dB");MixRow("Crossfade",fade," s");
   mix.Children.Add(Space(Row(Btn("Reset",()=>{bass.Value=mids.Value=highs.Value=fade.Value=0;}),Btn("Save mix",()=>{Pref.Bass=bass.Value;Pref.Mids=mids.Value;Pref.Highs=highs.Value;Pref.Fade=fade.Value;if(Save())message.Text="Local mix saved.";})),0,12));
   var onAir=T("LOCAL PREVIEW",11,B("#83EACF"));
   int current=-1;bool playing=false;Button play=null;
   var tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(180)};
   double overlap=0;
   void Mix(){
    var t=tail==null||overlap<=0||deck==null?1:Math.Min(1,deck.Position/overlap);
    if(deck!=null)deck.Gain=volume.Value*t;
    if(tail!=null){tail.Gain=volume.Value*(1-t);if(t>=1||tail.Ended){tail.Dispose();tail=null;}}
    fallback.Volume=volume.Value;
   }
   volume.ValueChanged+=(s,e)=>Mix();
   void Playing(bool on){onAir.Text=on?"ON AIR   /   LOCAL PREVIEW":"LOCAL PREVIEW";playing=on;pulse?.Invoke();play.Content=on?"Pause":"Play";if(on)tick.Start();else tick.Stop();}
   void ReleaseDeck(){deck?.Dispose();tail?.Dispose();deck=tail=null;systemAudio=false;fallback.Close();}
   void Stop(){Playing(false);ReleaseDeck();current=-1;now.Text="Select a track to preview";art.Source=ImageOf("@Radio.png");seek.IsEnabled=false;seek.Value=0;time.Text="0:00  /  0:00";}
   async void Cover(string path){
    art.Source=ImageOf("@Radio.png");
    try{
     var file=await FinishMedia(Windows.Storage.StorageFile.GetFileFromPathAsync(path));
     using(var thumb=await FinishMedia(file.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.MusicView,144))){
      if(thumb==null||thumb.Size==0||thumb.Size>5000000)return;
      using(var reader=new Windows.Storage.Streams.DataReader(thumb)){
       var n=await FinishMedia((Windows.Foundation.IAsyncOperation<uint>)reader.LoadAsync((uint)thumb.Size));
       var bytes=new byte[n];reader.ReadBytes(bytes);
       using(var memory=new MemoryStream(bytes)){
        var img=new System.Windows.Media.Imaging.BitmapImage();img.BeginInit();img.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;img.DecodePixelWidth=144;img.StreamSource=memory;img.EndInit();img.Freeze();
        if(current>=0&&current<songs.Count&&songs[current]==path)art.Source=img;
       }
      }
     }
    }catch{}
   }
   void ShowTracks(){int selected=queue.SelectedIndex;empty.Visibility=songs.Count==0?Visibility.Visible:Visibility.Collapsed;queue.ItemsSource=songs.Select((p,n)=>(n+1).ToString("00")+"    "+Path.GetFileNameWithoutExtension(p)).ToList();queue.SelectedIndex=Math.Min(selected,songs.Count-1);count.Text="Queue   /   "+songs.Count;}
   void Start(int n,double cross=0){
    if(songs.Count==0){message.Text="Add local songs first.";return;}
    current=(n+songs.Count)%songs.Count;
    queue.SelectedIndex=current;queue.ScrollIntoView(queue.SelectedItem);
    var path=songs[current];now.Text=Path.GetFileNameWithoutExtension(path);
    if(cross>0&&deck!=null){tail?.Dispose();tail=deck;deck=null;overlap=cross;}else ReleaseDeck();
    try{
     deck=new AudioDeck(path);deck.Tune(bass.Value,mids.Value,highs.Value);Mix();deck.Play();
    }catch{
     ReleaseDeck();systemAudio=true;fallback.Volume=volume.Value;fallback.Open(new Uri(path));fallback.Play();
     message.Text="Windows playback   ·   EQ and crossfade unavailable for this track.";
    }
    Cover(path);Playing(true);
   }
   void Toggle(){
    if(playing){deck?.Pause();tail?.Pause();if(systemAudio)fallback.Pause();Playing(false);}
    else if(current<0||queue.SelectedIndex!=current)Start(Math.Max(0,queue.SelectedIndex));
    else{deck?.Play();tail?.Play();if(systemAudio)fallback.Play();Playing(true);}
   }
   play=Small("Play",Toggle,true);
   bool HasNext()=>current+1<songs.Count||loop.IsChecked==true;
   void Ended(){if(HasNext())Start(current+1);else Stop();}
   fallback.MediaFailed+=(s,e)=>{if(systemAudio){Stop();message.Text="Cannot play this file. Check its codec or path.";}};
   fallback.MediaEnded+=(s,e)=>{if(systemAudio)Ended();};
   bool refreshing=false;
   seek.ValueChanged+=(s,e)=>{
    if(refreshing||!seek.IsEnabled)return;
    if(deck!=null){tail?.Dispose();tail=null;deck.Position=seek.Value;Mix();}
    else if(systemAudio)fallback.Position=TimeSpan.FromSeconds(seek.Value);
   };
   string Stamp(double t)=>((int)t/60)+":"+((int)t%60).ToString("00");
   tick.Tick+=(s,e)=>{
    if(!playing)return;
    try{
     if(deck!=null&&deck.Ended){Ended();return;}
     double duration=deck?.Duration??(fallback.NaturalDuration.HasTimeSpan?fallback.NaturalDuration.TimeSpan.TotalSeconds:0);
     double position=deck?.Position??fallback.Position.TotalSeconds;
     refreshing=true;seek.IsEnabled=duration>0;seek.Maximum=Math.Max(1,duration);seek.Value=position;
     time.Text=Stamp(position)+" / "+Stamp(duration);
     Mix();
     if(deck!=null&&tail==null&&HasNext()&&songs.Count>1&&fade.Value>0&&duration>fade.Value*2&&duration-position<=fade.Value)Start(current+1,fade.Value);
    }catch(Exception ex){Stop();message.Text=Reason(ex);}finally{refreshing=false;}
   };
   queue.MouseDoubleClick+=(s,e)=>{if(queue.SelectedIndex>=0)Start(queue.SelectedIndex);};
   void Add(IEnumerable<string> files){
    var seen=new HashSet<string>(songs,StringComparer.OrdinalIgnoreCase);
    foreach(var path in files)if(Audio(path)&&seen.Add(path)&&File.Exists(path))songs.Add(path);
    ShowTracks();
   }
   layout.AllowDrop=true;
   layout.PreviewDragOver+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)){e.Effects=applying?DragDropEffects.None:DragDropEffects.Copy;e.Handled=true;}};
   layout.PreviewDrop+=(s,e)=>{if(!applying&&e.Data.GetData(DataFormats.FileDrop) is string[] files){int before=songs.Count;Add(files);message.Text=(songs.Count-before)+" new tracks added";e.Handled=true;}};
   string Snapshot()=>string.Join("\0",new[]{station.Text,source,links.Text,pause.IsChecked.ToString(),resume.IsChecked.ToString(),loop.IsChecked.ToString(),shuffle.IsChecked.ToString(),normalize.IsChecked.ToString(),muffle.IsChecked.ToString()}.Concat(songs));
   string saved=Snapshot();
   bool CanDiscard()=>saved==Snapshot()||Prompt(w,"Discard changes to the station and playlist? Choose No to go back and use Apply station first.","Unsaved changes",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
   bool SelectPort(string folder,StationPort profile,string executable=null){
    folder=NormalizeRoot(folder);
    if(executable!=null&&!File.Exists(Path.Combine(folder,executable)))executable=null;
    if(!Matches(profile,folder)){message.Text="Installation unavailable. Locate the executable again.";return false;}
    bool changed=!string.Equals(folder,selected,StringComparison.OrdinalIgnoreCase);
    if(changed&&!CanDiscard())return false;
    Pref.RadioExecutable=executable??profile.Executables.First(n=>File.Exists(Path.Combine(folder,n)));
    selected=folder;viewProfile=activeProfile=profile;known.Add(folder);
    message.Text="";
    if(changed)Inspect();
    Pref.RadioProfile=profile.Name;Pref.SelectedRunner=Pref.LastPort=game.RadioFolder=folder;
    Pref.RadioRoots=new[]{folder}.Concat(Pref.RadioRoots??new string[0]).Distinct(StringComparer.OrdinalIgnoreCase).Take(32).ToArray();
    Save();Audit();ShowVersions();return true;
   }
   void Inspect(){
    try{
     var root=Root();var port=Current();
     if(port==null){return;}
     var dir=ResolvePluginDirectory(root,port);


     var ini=Path.Combine(dir,"radio.ini");
     var settings=ReadSettings(ini);
     string Value(string key,string fallback)=>settings.TryGetValue(key,out var value)?value:fallback;
     muffle.IsChecked=Value("SpatialMuffling","1")=="1";station.Text=Value("station_name",Value("Name","Covenant"));Source(Value("DefaultSource","local").ToLowerInvariant());
     pause.IsChecked=Value("play_outside_car",Value("PauseOnVehicleExit","1")=="1"?"0":"1")=="0";resume.IsChecked=Value("remember_position",Value("ResumeExactPosition","1"))=="1";
     loop.IsChecked=Value("LoopPlaylist","1")=="1";shuffle.IsChecked=Value("shuffle",Value("ShuffleOnStart","0"))=="1";normalize.IsChecked=Value("level_songs",Value("NormalizeVolume","1"))=="1";
     var yt=Path.Combine(dir,"youtube.txt");links.Text=File.Exists(yt)?File.ReadAllText(yt):"";
     Stop();songs.Clear();Add(ReadTracks(dir));saved=Snapshot();message.Text="";
    }catch(Exception ex){message.Text=Reason(ex);}
   }

   string NormalizeRoot(string root){
    if(string.IsNullOrWhiteSpace(root))return root;
    root=PortRoot(root);
    if(string.Equals(Path.GetFileName(root),"game",StringComparison.OrdinalIgnoreCase)){
     var parent=Path.GetDirectoryName(root);
     if(Detect(root)==null&&Detect(parent)!=null&&!File.Exists(Path.Combine(root,"vise-bundle.json")))return parent;
    }
    return root;
   }
   void Candidate(string root){
    root=NormalizeRoot(root);
    var port=Detect(root);
    if(port!=null&&known.Add(root)&&selected==null)selected=root;
   }
   void Scan(){
    Candidate(Pref.SelectedRunner);
    foreach(var path in Pref.RadioRoots??new string[0])Candidate(path);
    foreach(var folder in Discover().OrderByDescending(FolderVersion))Candidate(folder);
    Candidate(Pref.LastPort);Candidate(game.RadioFolder);if(!string.IsNullOrWhiteSpace(game.Path))Candidate(Path.GetDirectoryName(game.Path));
    foreach(var drive in DriveInfo.GetDrives().Where(x=>x.DriveType==DriveType.Fixed))
     foreach(var suffix in new[]{@"Games\Grand Theft Auto VI",@"Games\GTA VI",@"Games\GTA 6",@"SteamLibrary\steamapps\common\Grand Theft Auto VI"})
      try{Candidate(Path.Combine(drive.Name,suffix));}catch{}
    if(!Matches(activeProfile,selected)){
     activeProfile=Ports.FirstOrDefault(p=>p.Name==Pref.RadioProfile&&Matches(p,selected)&&Tracker.Eq.Equals(selected,Pref.SelectedRunner))??Detect(selected);
    }
    if(viewProfile==null)viewProfile=activeProfile??Ports[0];
   }
   if(!smokeMode){
    Candidate(Pref.SelectedRunner);
    if(selected==null)Scan();
    else{
     viewProfile=activeProfile=Detect(selected);
     foreach(var savedRoot in Pref.RadioRoots??new string[0])Candidate(savedRoot);

    }
   }else viewProfile=Ports[0];
   if(selected!=null)Inspect();
   var upgradePort=NewerBuild(selected,known);
   if(upgradePort!=null)message.Text="New build "+Path.GetFileName(upgradePort)+" available in Ports. Your current selection is unchanged.";
   string downloads=string.IsNullOrWhiteSpace(game.RadioDownloads)?Pref.RadioCache:game.RadioDownloads;
   if(string.IsNullOrWhiteSpace(downloads))downloads=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads","Covenant Radio");
   string PackagePath(int id)=>id<2&&!Pref.KeepRadioZips?null:downloads;
   string ArchiveLabel()=>Pref.KeepRadioZips?downloads:"Temporary install · ZIP files are not saved";
   var downloadLabel=T(ArchiveLabel(),12,muted);
   var log=message;log.TextWrapping=TextWrapping.Wrap;downloadLabel.TextWrapping=TextWrapping.Wrap;
   var versions=new StackPanel();var checks=new StackPanel();
   var releases=new Release[Components.Length];
   var errors=new string[Components.Length];
   FrameworkElement updates=null;
   int[] Online(){
    // Covenant manages only its VISE and custom-radio components. Port binaries
    // are owned by their publishers and must already exist on this computer.
    return new[]{0,1};
   }
   void Locate(StationPort p){
    var picker=new Microsoft.Win32.OpenFileDialog(){Title="Locate "+p.Name+" executable",Filter=p.Name+"|"+string.Join(";",p.Executables)+"|Executable files|*.exe",CheckFileExists=true};
    if(picker.ShowDialog(w)!=true)return;
    if(!p.Executables.Contains(Path.GetFileName(picker.FileName),StringComparer.OrdinalIgnoreCase)){
     message.Text="Choose "+string.Join(" or ",p.Executables)+" for "+p.Name+".";return;
    }
    SelectPort(Path.GetDirectoryName(picker.FileName),p,Path.GetFileName(picker.FileName));
   }
   var history=new Dictionary<int,Release[]>();
   string ActiveExe(StationPort p,string path)=>p.Executables.Where(n=>File.Exists(Path.Combine(path,n))).OrderByDescending(n=>Tracker.Eq.Equals(n,Pref.RadioExecutable)).FirstOrDefault();
   async void Versions(Button button,string folder,int i,StackPanel menu){
    if(menu.Tag is int index&&index==i){menu.Children.Clear();menu.Tag=null;return;}
    menu.Tag=i;menu.Children.Clear();
    button.IsEnabled=false;var oldLabel=button.Content;button.Content="Loading…";
    try{
     if(!history.ContainsKey(i)){
      message.Text="Loading "+Components[i]+" versions…";
      history[i]=await History(i);message.Text="";
     }
     if(!button.IsVisible||applying||Root()!=folder||!Equals(menu.Tag,i))return;
     var local=Installed(folder,i);
     var close=Small("Close",()=>{menu.Tag=null;menu.Children.Clear();});
     menu.Children.Add(Space(Pair(T(Components[i]+"   /   Releases",15),close),0,10));
     var list=new StackPanel();
     var scroller=new ScrollViewer{Content=list,MaxHeight=225,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
     menu.Children.Add(scroller);
     foreach(var release in history[i]){
      bool installed=Tracker.Eq.Equals(release.tag_name.TrimStart('v','V'),local.TrimStart('v','V'));
      var entry=Small(installed?"Reinstall":"Install",async ()=>{
       if(applying||Root()!=folder)return;
       if(Prompt(w,"Close GTA VI first. Install "+Components[i]+" "+release.tag_name+" from "+Repos[i]+"?\n"+folder+"\nExisting binaries are backed up. A launcher without a matching executable is downloaded only.","Choose version",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
       applying=true;layout.IsEnabled=false;
       try{await InstallPackage(folder,i,PackagePath(i),release);message.Text=Components[i]+"   ·   "+Installed(folder,i)+"   /   "+ArchiveLabel();Audit();ShowVersions();}
       catch(Exception ex){message.Text=Reason(ex);}
       finally{applying=false;layout.IsEnabled=true;}
      });
      var tag=T(release.tag_name,15,installed?gold:white);tag.HorizontalAlignment=HorizontalAlignment.Left;tag.MaxWidth=210;tag.TextTrimming=TextTrimming.CharacterEllipsis;tag.ToolTip=release.tag_name;
      var text=Col(tag,T(installed?"Installed":list.Children.Count==0?"Latest available":"GitHub release",12,installed?gold:muted));
      list.Children.Add(Space(Surface(Pair(text,entry),installed?Accent(.14):B("#66111626"),11,10,B("#22FFFFFF")),0,5));
     }
     if(list.Children.Count==0)list.Children.Add(T("No releases with a verified ZIP available.",13,muted));
     if(UiMotion)Reveal(scroller,0,5,165);
    }catch(Exception ex){message.Text=Reason(ex);}finally{button.Content=oldLabel;button.IsEnabled=true;}
   }
   void DrawPorts(){
    portList.Children.Clear();
    var current=Current();
    var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
    foreach(var p in Ports){
     var button=Small((p==current?"✓   ":"")+p.Name,()=>{viewProfile=p;DrawPorts();});
     button.Margin=new Thickness(3);button.Background=p==viewProfile?Accent(.22):B("#14FFFFFF");
     button.Foreground=p==viewProfile?gold:white;
     grid.Children.Add(button);
    }
    portList.Children.Add(grid);
    var profile=viewProfile;
    var newer=NewerBuild(selected,known);
    if(newer!=null&&profile==current)portList.Children.Add(Space(Small("Switch to "+Path.GetFileName(newer)+"   →",()=>SelectPort(newer,profile),true),0,8));
    var folders=known.Where(x=>Matches(profile,x)).OrderByDescending(FolderVersion).ThenBy(x=>x)
     .SelectMany(x=>profile.Executables.Where(n=>File.Exists(Path.Combine(x,n))).Select(n=>new{Folder=x,Exe=n})).ToList();
    var label=T(folders.Count==0?"Locate an installed copy":folders.Count==1?"1 build":folders.Count+" builds",13,muted);
    portList.Children.Add(Space(Pair(label,Small("Locate .exe",()=>Locate(profile))),3,10));
    if(folders.Count==0){
     var help=T("Choose "+string.Join(" or ",profile.Executables)+". Covenant only uses ports already installed on this PC.",14,muted);
     help.TextWrapping=TextWrapping.Wrap;
     portList.Children.Add(Space(Surface(help,B("#11000000"),13,14,B("#22FFFFFF")),0,8));
    }
    foreach(var build in folders){
     var folder=build.Folder;
     bool active=current==profile&&Tracker.Eq.Equals(folder,selected)&&build.Exe==ActiveExe(profile,folder);
     bool ready=HasVise(folder,profile)&&HasCustomRadioPlugin(folder,profile);
     string buildName=Path.GetFileName(folder);
     if(FolderVersion(folder)==new Version(0,0)){
      try{var fileVersion=System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(folder,build.Exe)).FileVersion;
       if(!string.IsNullOrWhiteSpace(fileVersion))buildName=fileVersion;}catch{}
     }
     var title=T(buildName+"   ·   "+build.Exe,15,active?gold:white);
     var path=T(folder,12,muted);
     foreach(var txt in new[]{title,path}){
      txt.TextWrapping=TextWrapping.NoWrap;txt.TextTrimming=TextTrimming.CharacterEllipsis;txt.MaxWidth=270;
      txt.HorizontalAlignment=HorizontalAlignment.Left;txt.ToolTip=folder;
     }
     var info=Col(title,Space(path,0,3),Space(T((active?"Active   /   ":"")+(ready?"Radio installed":"Setup required"),13,ready?B("#72EFD3"):muted),0,4));
     var action=active?Small("Open folder",()=>{try{System.Diagnostics.Process.Start("explorer.exe","\""+folder+"\"");}catch(Exception ex){message.Text=Reason(ex);}}):Small("Select",()=>SelectPort(folder,profile,build.Exe),true);
     var content=Col(Pair(info,action));
     if(active){
      var line=new WrapPanel();var menu=new StackPanel();
      foreach(int i in new[]{0,1}){
       Button version=null;
       string installed=Installed(folder,i);
       version=Small((i==1?"Radio":"VISE")+(Regex.IsMatch(installed,@"^v?\d+(\.\d+){1,3}$")?" "+installed:"")+" ▾",()=>Versions(version,folder,i,menu));
       line.Children.Add(version);
      }
      content.Children.Add(Space(line,0,10));content.Children.Add(menu);
     }
     portList.Children.Add(Space(Surface(content,active?Accent(.09):B("#12000000"),13,12,active?Accent(.35):B("#20FFFFFF")),0,8));
    }
    portStatus.Text=current==null?"Select a port to get started.":current.Name+"   ·   "+Path.GetFileName(selected);
   }
   void Audit(){
    DrawPorts();checks.Children.Clear();
    var folder=Root();var p=Current();
    if(p==null){checks.Children.Add(T("Choose a port in Ports to see its files.",13,muted));return;}
    var path=T(folder,13,white);path.TextWrapping=TextWrapping.Wrap;
    checks.Children.Add(path);
    var glassState=GlassStatus(folder);
    checks.Children.Add(Space(Pair(T("Covenant Glass",14),T(glassState,13,glassState.StartsWith("0.12.65")?B("#72EFD3"):gold)),0,9));
    foreach(var i in new[]{0,1}){
     var v=Installed(folder,i);
     checks.Children.Add(Space(Pair(T(Components[i],14),T(v,13,v=="Missing"?gold:B("#72EFD3"))),0,9));
    }
    var count=ReadTracks(ResolvePluginDirectory(folder,p)).Length;
    var status=T(FileCheck(folder)+"    ·    "+count+" playlist tracks",13,muted);status.TextWrapping=TextWrapping.Wrap;
    checks.Children.Add(Space(status,0,10));
    if(count==0)checks.Children.Add(Space(T("Local playlist is empty. Add music or select a streaming source in the radio menu.",13,gold),0,8));
    checks.Children.Add(Space(T("Glass 0.12.65 uses Radio 2.1.0 and VISE 1.2.1. Close the wheel and press Ctrl + Shift + K in game.",12,muted),0,8));
   }
   void ShowVersions(){
    versions.Children.Clear();
    foreach(int i in Online()){
     bool relevant=Detect(Root())!=null&&(i<2||(i==3||i==7)&&SourceIndex(Root())==i);
     var local=relevant?Installed(Root(),i):"Manual";
     var latest=releases[i]?.tag_name;
     var cmp=latest==null?2:CompareVersions(local,latest);
     var label=cmp<0?"Update":cmp==0?"Current":cmp==1?"Newer installed":local=="Missing"?"Install":i>=2&&local=="Not found here"?"Get ZIP":"Reinstall";
     var actions=new WrapPanel();
     actions.Children.Add(Btn("Releases ↗",()=>{try{System.Diagnostics.Process.Start(ReleasePage(i));}catch(Exception ex){log.Text=Reason(ex);}}));
     if(relevant&&latest!=null&&cmp!=1&& (i<2||cmp!=2))actions.Children.Add(Btn(cmp==0?"Repair":label,()=>Run(new[]{i},true),cmp<0));
     var state=latest==null?errors[i]??"Checking…":!relevant?"Manual download":cmp==0?"Up to date":cmp<0?"Update available":cmp==1?"Newer installed":"Release available";
     var summary=Col(T(Components[i],15),Space(T(state,12,cmp==0?B("#75DCAC"):gold),0,4));
     summary.Width=185;summary.ToolTip=state;
     var info=Col(T("INSTALLED              LATEST",11,muted),Space(T((relevant?local:"—")+"     /     "+(latest??"—"),13),0,5));info.Width=210;
     versions.Children.Add(Space(Surface(Pair(Row(summary,info),actions),ink,10,10),0,6));
    }
   }
   async Task CheckOnline(){
    history.Clear();log.Text="Checking releases…";
    var online=Online();
    foreach(int i in online){releases[i]=null;errors[i]=null;}
    ShowVersions();
    await Task.WhenAll(online.Select(async i=>{
     try{releases[i]=await Latest(i);errors[i]=null;}catch(Exception ex){releases[i]=null;errors[i]=Reason(ex);}ShowVersions();
    }));
    ShowVersions();log.Text="Checked "+DateTime.Now.ToString("HH:mm")+"    /    "+online.Count(i=>releases[i]!=null)+" of "+online.Length+" sources available";
   }
   async void Run(int[] ids,bool repair=false){
    if(applying)return;
    applying=true;layout.IsEnabled=false;if(updates!=null)updates.IsEnabled=false;
    try{
     var root=Root();
     if(ids==null){await CheckOnline();return;}
     if(Detect(root)==null){Tab(2);log.Text="Browse to your GTA VI installation first.";return;}
     if(ids.Length==0)ids=new[]{0,1};
     if(!repair||ids.Any(i=>releases[i]==null))await CheckOnline();
     var failures=ids.Where(i=>releases[i]==null).Select(i=>Components[i]+" · "+errors[i]).ToArray();
     if(failures.Length==ids.Length){log.Text=string.Join("\n",failures);return;}
     var plan=ids.Where(i=>releases[i]!=null&&CompareVersions(Installed(root,i),releases[i].tag_name)!=1&&(repair||Installed(root,i)=="Missing"||CompareVersions(Installed(root,i),releases[i].tag_name)<0)).ToArray();
     if(plan.Length==0){
      log.Text="No updates found for the available packages.";
      if(ids.Length==2&&HasVise(root,Detect(root))&&HasCustomRadioPlugin(root,Detect(root)))log.Text="VISE and Radio present. Use Apply station below to install the script and playlist.";
      return;
     }
     if(Prompt(w,"Close GTA VI and its launcher first. Download from GitHub and install into matching folders? Existing binaries will be backed up. A launcher without a matching executable is downloaded only.\n\n"+root+"\n"+ArchiveLabel()+"\n\n"+string.Join("\n",plan.Select(i=>Repos[i]+"   "+releases[i].tag_name)),"GTA VI Radio",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
     var results=new List<string>(failures);
     foreach(int i in plan){
      log.Text="Downloading "+Components[i]+"…";
      try{
       await Task.Run(()=>InstallPackage(root,i,PackagePath(i),releases[i]));
       results.Add(Components[i]+" · "+(i>=2&&Installed(root,i)=="Not found here"?"ZIP saved":Installed(root,i)));
      }catch(Exception ex){results.Add(Components[i]+" · "+Reason(ex));}
     }
     Pref.SelectedRunner=Pref.LastPort=game.RadioFolder=root;game.RadioDownloads=downloads;Save();ShowVersions();Audit();
     log.Text=string.Join("\n",results)+"\nUse Apply station to save music and the companion script.";
    }catch(Exception ex){log.Text=Reason(ex);}finally{layout.IsEnabled=true;applying=false;if(updates!=null)updates.IsEnabled=true;}
   }
   var folderButton=Btn("Keep ZIPs in…",()=>{
    using(var f=new System.Windows.Forms.FolderBrowserDialog{Description="Where should Covenant save downloaded packages?",SelectedPath=downloads}){
     if(f.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
     Pref.KeepRadioZips=true;downloadLabel.Text=downloads=game.RadioDownloads=Pref.RadioCache=f.SelectedPath;log.Text="Downloads    /    "+downloads;Save();
    }
   });
   void PluginUpdates(){
    var status=T("",13,gold);status.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Text"){Source=log});status.TextWrapping=TextWrapping.Wrap;
    var versionCard=Surface(versions,panel,16,15);
    var container=Col(Pair(T("Plugin updates",23),Small("Refresh",()=>Run(null))),Space(versionCard,0,16),Space(status,0,14),Space(Small("Update plugins",()=>Run(new int[0]),true),0,14));
    updates=container;
    PanelPage(container,()=>{versionCard.Child=null;updates=null;});
    Run(null);
   }
   void Uninstall(){
     if(Detect(Root())==null)return;
     if(Prompt(w,"Disable the radio plugin and script by renaming them to .bak? Music, VISE and settings stay in place.\n"+Root(),"GTA VI",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
     try{RemoveRadio(Root());Audit();ShowVersions();log.Text="Radio disabled. Restart GTA VI.";}catch(Exception ex){log.Text=Reason(ex);}
   }
   async void ApplyStation(bool repair=false,bool glass=false){
    var root=Root();var port=Current();
    if(port==null){Tab(2);message.Text="Select a supported GTA VI port before applying.";return;}
    if(string.IsNullOrWhiteSpace(station.Text)){message.Text="Enter your station name.";return;}
    
    if(applying)return;
    string question=glass?"Set up VISE, Custom Radio and Covenant Glass 0.12.65 using this station?":repair?"Repair missing plugins and rebuild this station from the current settings?":"Apply this station and its playlist?";
    if(Prompt(w,question+"\n\n"+root+"\n\nClose the game first. Existing files get backups."+(glass||repair?" Missing VISE or Radio packages will be downloaded from GitHub.":""),"GTA VI Radio",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
    var draft=new RadioInstallOptions{SpatialMuffling=muffle.IsChecked==true,StationName=station.Text.Trim(),PauseOnVehicleExit=pause.IsChecked==true,ResumeExactPosition=resume.IsChecked==true,ShuffleOnStart=shuffle.IsChecked==true,LoopPlaylist=loop.IsChecked==true,NormalizeVolume=normalize.IsChecked==true};
    var issues=new List<string>();var tracks=songs.ToArray();var youtube=links.Text;string chosen=source;
    applying=true;layout.IsEnabled=false;
    try{
     RequireClosed(root);
     if(!HasVise(root,port)||!HasCustomRadioPlugin(root,port)){
      if(glass||repair||Prompt(w,"Download and install missing third-party components from letilav0/VISE and kunaiss/GTA-6-Custom-Radio-Station on GitHub? Choose No to write station files only.","Radio dependencies",MessageBoxButton.YesNo)==MessageBoxResult.Yes){
       message.Text="Checking GitHub releases…";
       foreach(int id in new[]{0,1}){
        if(id==0?HasVise(root,port):HasCustomRadioPlugin(root,port))continue;
        try{await InstallPackage(root,id,PackagePath(id),await Latest(id));}
        catch(Exception err){if(!repair||glass)throw;issues.Add(Components[id]+" · "+Reason(err));}
       }
      }
     }
     message.Text="Updating station…";await Task.Run(()=>Apply(root,draft,chosen,tracks,youtube));
     if(glass){message.Text="Verifying Glass…";await Task.Run(()=>SetupGlass(root));}
     Inspect();Pref.SelectedRunner=Pref.LastPort=game.RadioFolder=root;Save();
     Audit();ShowVersions();message.Text=issues.Count>0?string.Join(" · ",issues):glass?"Glass installed · Ctrl + Shift + K in game":"Station saved. "+(HasVise(root,port)&&HasCustomRadioPlugin(root,port)?"Restart GTA VI or press Page Down in game.":"Install missing dependencies before playing in game.");
    }catch(Exception ex){message.Text="Radio update incomplete · "+Reason(ex);}
    finally{applying=false;layout.IsEnabled=true;}
    if(repair)ReportWindow("Repair Report",message.Text+"\n"+string.Join("\n",issues)+"\n"+RadioInstaller.Details(root));
   }
   void ReportWindow(string title,string text){
    var box=new TextBox{Text=text,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Foreground=white,Background=panel,FontSize=14,BorderThickness=new Thickness(0),Padding=new Thickness(15),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    box.Height=330;
    PanelPage(Col(T(title,21,gold),Space(box,0,15)));
   }

   var logo=new Image{Source=ImageOf("@Radio.png"),Width=47,Height=47};
   RenderOptions.SetBitmapScalingMode(logo,BitmapScalingMode.HighQuality);
   void PortManager(){
    var list=new StackPanel();
    var status=T("",13,gold);status.TextWrapping=TextWrapping.Wrap;
    void ChooseInstalled(){
     using(var f=new System.Windows.Forms.FolderBrowserDialog{Description="Select an already installed GTA VI port folder",ShowNewFolderButton=false}){
      if(f.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
      var folder=NormalizeRoot(f.SelectedPath);var port=Detect(folder);
      if(port==null){status.Text="That folder is not a supported installed port.";return;}
      if(Matches(viewProfile,folder))port=viewProfile;
      if(!SelectPort(folder,port))return;
      status.Text="Selected   ·   "+port.Name+"   ·   "+folder;
     }
    }
    list.Children.Add(T("Port manager",23));
    list.Children.Add(Space(T("Installed ports",16),0,20));
    list.Children.Add(Space(T("Covenant never downloads or installs port binaries. Choose a port that is already installed, then install VISE and Custom Radio into that folder.",13,muted),0,10));
    list.Children.Add(Space(Btn("Choose installed port",ChooseInstalled,true),0,12));
    list.Children.Add(Space(T("Plugin updates use the selected port folder and create backups before changing files.",13,muted),0,18));
    list.Children.Add(Space(status,0,12));
    PanelPage(list);
   }
   void Stations(){
    var list=new ListBox{Height=190,Background=panel,Foreground=white,BorderThickness=new Thickness(0),FontSize=15,Padding=new Thickness(8)};
    ScrollViewer.SetVerticalScrollBarVisibility(list,ScrollBarVisibility.Auto);
    ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
    var input=FieldBox(station.Text,39);input.VerticalScrollBarVisibility=ScrollBarVisibility.Disabled;input.MaxLength=60;
    var feedback=T("Save a station name, music source and queue on this PC.",13,muted);feedback.TextWrapping=TextWrapping.Wrap;
    void Refresh(){list.ItemsSource=data.Stations.Select(x=>x.Name+"    ·    "+x.Source+"    ·    "+x.Tracks.Length+" tracks").ToList();}
    void StoreStation(){
     var name=input.Text.Trim();if(name.Length==0){feedback.Text="Enter a name.";return;}
     var existing=data.Stations.FindIndex(x=>Tracker.Eq.Equals(x.Name,name));
     if(existing>=0&&Prompt(w,"Replace the saved queue for "+name+"?","Stations",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
     var item=new RadioPreset{Name=name,Source=source,Links=links.Text,Tracks=songs.ToArray()};
     var before=data.Stations.ToList();
     if(existing<0)data.Stations.Add(item);else data.Stations[existing]=item;
     if(!Save()){data.Stations=before;return;}
     Refresh();feedback.Text="Saved locally. Apply station writes it to the active port.";
    }
    void LoadStation(){
     int index=list.SelectedIndex;if(index<0){feedback.Text="Choose a station to load.";return;}
     var item=data.Stations[index];
     if(saved!=Snapshot()&&Prompt(w,"Replace current edits with this station?","Load station",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
     Stop();songs.Clear();Add(item.Tracks.Where(x=>!string.IsNullOrEmpty(x)));station.Text=item.Name;Source(item.Source);links.Text=item.Links??"";Back();
     message.Text=songs.Count+" tracks loaded   ·   "+(item.Tracks.Length-songs.Count)+" unavailable   ·   Apply station to update the game.";
    }
    Refresh();list.MouseDoubleClick+=(s,e)=>LoadStation();
    PanelPage(Col(T("Saved stations",23),Space(feedback,0,8),Space(input,0,16),Space(list,0,12),Space(Row(Btn("Save current",StoreStation),Btn("Load station",LoadStation,true)),0,15)));
   }
   var heading=Shell.T("Covenant Radio",28);
   var stationHeader=Col(T("G T A   V I     /     S T U D I O",11,B("#FFD5C7")),Space(heading,0,1));
   stationHeader.VerticalAlignment=VerticalAlignment.Center;
   var head=Row(logo,Space(stationHeader,14));
   var headArt=new Grid{Height=112};
   headArt.SizeChanged+=(o,e)=>headArt.Clip=new RectangleGeometry(new Rect(e.NewSize),20,20);
   headArt.Background=new ImageBrush(ImageOf("@vice.png")){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Center};
   headArt.Children.Add(new Border{Background=new LinearGradientBrush(new GradientStopCollection{
    new GradientStop(C("#FA141323"),0),new GradientStop(C("#30221529"),.44),new GradientStop(C("#DF101323"),1)},0)});
   var signal=Row();signal.IsHitTestVisible=false;signal.HorizontalAlignment=HorizontalAlignment.Center;
   for(int i=0;i<64;i++){
    double h=4+Math.Pow(Math.Sin(i*.24),2)*(7+36*Math.Pow(Math.Cos(i*2.75),2));
    var stripe=new Border{Height=h,Width=3,CornerRadius=new CornerRadius(2),Background=new LinearGradientBrush(C("#FFF4D0"),C("#FF806A"),90),Opacity=.32+.48*Math.Sin(i*Math.PI/64)};
    stripe.RenderTransformOrigin=new Point(.5,.5);
    var bar=new ScaleTransform(1,1);stripe.RenderTransform=bar;
    int step=i;
    void Animate(){
     bool run=playing&&signal.IsVisible&&IsActive&&UiMotion&&WindowState!=WindowState.Minimized;
     bar.BeginAnimation(ScaleTransform.ScaleYProperty,run?new System.Windows.Media.Animation.DoubleAnimation(.48,1.23,TimeSpan.FromMilliseconds(325+step%7*40)){
      AutoReverse=true,RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever,
      EasingFunction=new System.Windows.Media.Animation.SineEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseInOut}}:null);
    }
    signal.IsVisibleChanged+=(o,e)=>Animate();IsVisibleChanged+=(o,e)=>Animate();
    Activated+=(o,e)=>Animate();Deactivated+=(o,e)=>Animate();
    pulse+=Animate;
    signal.Children.Add(Space(stripe,1,0,1));
   }
   headArt.Children.Add(signal);
   UpdatesFeed feed=null;
   Task<UpdatesFeed> checking=null;
   Button updateButton=null;
   bool installing=false,restarting=false;
   string checkStatus="Check for new releases on GitHub.";
   Action refresh=null;
   void Badge(){
    bool available=feed?.Radio.Version>UpdatesFeed.Current;
    try{
     var installed=GlassVersion(Root());
     available|=installed!=null&&feed?.Glass?.Version>installed;
    }catch(IOException){}catch(UnauthorizedAccessException){}
    updateButton.Content=available?"Update available":"Updates";
    updateButton.Foreground=available?gold:white;
   }
   async Task CheckUpdates(){
    if(checking!=null){try{await checking;}catch{}return;}
    checkStatus="Checking GitHub...";
    checking=UpdatesFeed.Check();refresh?.Invoke();
    try{
     var next=await checking;

     feed=next;checkStatus="Checked today at "+DateTime.Now.ToString("HH:mm")+" on GitHub";
    }catch(Exception){checkStatus=feed==null?"Could not check GitHub. Try again later.":"Refresh failed. Showing the last successful check.";}
    finally{checking=null;Badge();refresh?.Invoke();}
   }
   var meter=new ProgressBar{Height=5,Maximum=100,Foreground=gold,Background=ink};
   var activity=T("",13,gold);
   void Busy(bool value){
    applying=installing=value;
    layout.IsEnabled=!value;
    meter.Visibility=value?Visibility.Visible:Visibility.Collapsed;
    meter.Value=0;refresh?.Invoke();
   }
   IProgress<int> ProgressFor(string label)=>new Progress<int>(value=>{
    if(!installing)return;
    meter.Value=value;activity.Text=label+"    "+value+"%";
    if(layout.Visibility==Visibility.Visible)message.Text=activity.Text;
   });
   void InstallLocalGlass(){
    if(applying)return;
    var root=Root();
    if(Prompt(w,"Close GTA VI first. Replace only the radio plugin in this folder?\n\n"+root+"\n\nYour previous plugin will be backed up. Settings and playlists stay in place.","Install Covenant Glass",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
    try{SetupGlass(root);Audit();Badge();refresh?.Invoke();message.Text=activity.Text="Glass 0.12.65 verified. In game, close the wheel and press Ctrl + Shift + K.";}
    catch(Exception ex){message.Text=activity.Text=ex.Message;}
   }
   async void InstallGlass(){
    if(applying)return;
    var root=Root();
    if(Detect(root)==null){if(subpage.Visibility==Visibility.Visible)Back();Tab(2);message.Text="Choose a supported port first.";return;}
    Busy(true);
    try{
     if(feed?.Glass==null)await CheckUpdates();
     var item=feed?.Glass;
     if(item==null)throw new IOException("Glass is unavailable. Check GitHub and retry.");
     if(GlassVersion(root)>=item.Version){message.Text=activity.Text="Glass Beta is up to date.";return;}
     if(Prompt(w,"Close GTA VI first. Install Glass Beta "+item.Version+" from GitHub?\n\n"+root+"\n\nYour plugin will be backed up. Music and station settings stay in place.","Glass Beta",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
     activity.Text=message.Text="Downloading Glass Beta...";
     var progress=ProgressFor("Glass Beta");
     await Task.Run(()=>InstallGlassAsync(root,item,progress));
     Audit();Badge();
     message.Text=activity.Text="Glass Beta installed. Start GTA VI and press Ctrl + Shift + K.";
    }catch(Exception ex){message.Text=activity.Text=Reason(ex);}
    finally{Busy(false);}
   }
   async void UpdateRadio(){
    var item=feed?.Radio;
    if(applying||item==null||item.Version<=UpdatesFeed.Current||!CanDiscard())return;
    Busy(true);
    try{
     activity.Text="Downloading Covenant Radio...";
     var bytes=await item.Download(ProgressFor("Covenant Radio"));
     var folder=Path.Combine(home,"Updates");Directory.CreateDirectory(folder);
     var file=Path.Combine(folder,"CovenantRadioSetup.exe");
     PutInstaller(file,bytes,item);
     var proc=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file,"--upgrade "+System.Diagnostics.Process.GetCurrentProcess().Id){UseShellExecute=false});
     if(proc==null)throw new IOException("Setup could not start.");
     proc.Dispose();restarting=true;applying=false;Close();
    }catch(Exception ex){activity.Text=Reason(ex);Busy(false);}
   }

   void Updates(){
    var body=new StackPanel();
    var info=T("",13,muted);
    var check=Small("Check for updates",async ()=>await CheckUpdates());
    var auto=new CheckBox{Content="Check automatically at startup",IsChecked=!Pref.SkipUpdates,Foreground=white,VerticalAlignment=VerticalAlignment.Center};
    auto.Click+=(o,e)=>{Pref.SkipUpdates=auto.IsChecked!=true;Save();};
    var plugins=Small("Manage game plugins",()=>{Back();PluginUpdates();});
    var notes=T("",14,muted);
    var progressBox=Col(activity,Space(meter,0,8));meter.Visibility=Visibility.Collapsed;
    var page=Col(Pair(Col(T("Updates",26),info),check),Space(body,0,18),Space(progressBox,0,8),
     Space(Pair(auto,plugins),0,12),Space(T("What's new",18),0,18),Space(notes,0,6));
    void Render(){
     info.Text=checkStatus;
     body.Children.Clear();
     check.IsEnabled=checking==null&&!installing;
     plugins.IsEnabled=auto.IsEnabled=!installing;
     void Entry(string name,string detail,string label,Action click,bool enabled){
      var button=Small(label,click,enabled);button.IsEnabled=enabled&&!installing&&checking==null;
      var card=Pair(Col(T(name,18),Space(T(detail,13,muted),0,5)),button);
      body.Children.Add(Space(Surface(card,ink,15,17,B("#23FFFFFF")),0,0,0,9));
     }
     var radio=feed?.Radio;bool newer=radio?.Version>UpdatesFeed.Current;
     Entry("Covenant Radio   "+UpdatesFeed.Current,newer?"Version "+radio.Version+" is ready. Radio will restart after installation.":"Desktop app for Windows",
      radio==null?"Awaiting check":newer?"Update now":"Up to date",UpdateRadio,newer);
     var glass=feed?.Glass;Version installed=null;
     try{installed=GlassVersion(Root());}catch(IOException){}catch(UnauthorizedAccessException){}
     bool bundled=glass==null||glass.Version<=new Version(0,12,65);
     var latest=bundled?new Version(0,12,65):glass.Version;
     var ready=Detect(Root())!=null&&(installed==null||installed<latest);
     Entry("Glass Beta"+(installed==null?"":installed.Major==0&&installed.Minor==0?"   Legacy":"   "+installed),
      Detect(Root())==null?"Choose an installation in Ports to use Glass.":(bundled?"Included   ":"Latest release   ")+latest+"    /    Close GTA VI before installing.",
      Detect(Root())==null?"Select port":!ready?"Up to date":installed==null?"Install Glass":"Update Glass",bundled?(Action)InstallLocalGlass:InstallGlass,ready);
     notes.Text=radio==null?"Release notes appear after a successful check.":"Radio "+radio.Version+"\n"+radio.Notes+
      (glass!=null&&glass.Notes!=radio.Notes?"\n\nGlass "+glass.Version+"\n"+glass.Notes:"");
    }
    activity.Text="";refresh=Render;Render();
    PanelPage(page,()=>{refresh=null;progressBox.Children.Clear();});
    if(feed==null&&checking==null)_=CheckUpdates();
   }
   updateButton=Small("Updates",Updates);
   if(!smokeMode&&!Pref.SkipUpdates)rootPanel.Loaded+=async(o,e)=>{if(checking==null&&feed==null)await CheckUpdates();};
   if(smokeMode)showUpdateTest=()=>{feed=new UpdatesFeed{Radio=new UpdatePackage{Version=UpdatesFeed.Current,Notes="Automatic update checks and independent Glass downloads."},Glass=new UpdatePackage{Version=new Version(0,12,58),Notes="Glass Beta"}};Updates();};
   Button phone=null;
   void Phone(){
    var options=Col();var info=T("Use a private Wi-Fi network you trust. The QR code lets anyone who scans it control the local preview queue and see track names. This connection uses local HTTP.",14,muted);
    var address=new ComboBox{Height=38,FontSize=15,VerticalContentAlignment=VerticalAlignment.Center};
    try{address.ItemsSource=Passenger.Addresses();address.SelectedIndex=0;}catch(Exception ex){info.Text=Reason(ex);}
    Button toggle=null; toggle=Btn("",()=>Switch(),true);
    string Command(string cmd){
     if(applying)return "{}";
     var args=cmd.Split('/');
     if(args.Length==2&&int.TryParse(args[1],out var value)){
      if(args[0]=="song"&&value>=0&&value<songs.Count)Start(value);
      if(args[0]=="volume")volume.Value=Clamp(value/100d,0,1);
      if(args[0]=="seek"&&seek.IsEnabled)seek.Value=Clamp(value,0,seek.Maximum);
     }
     if(songs.Count>0){
      if(cmd=="toggle")Toggle();else if(cmd=="prev")Start(current<0?songs.Count-1:current-1);
      else if(cmd=="next")Start(current+1);else if(cmd=="stop")Stop();
     }
     return json.Serialize(new{station=station.Text,tracks=songs.Select(x=>Path.GetFileNameWithoutExtension(x)).ToArray(),
      title=current>=0&&current<songs.Count?Path.GetFileNameWithoutExtension(songs[current]):"",current,playing,
      position=(int)seek.Value,duration=seek.IsEnabled?(int)seek.Maximum:0,volume=(int)Math.Round(volume.Value*100)});
    }
    void Draw(){
     address.IsEnabled=remote==null;
     options.Children.Clear();toggle.Content=remote==null?"Start pairing":"Disconnect";
     phone.Content=remote==null?"Phone":"Phone • On";
     if(remote!=null){
      options.Children.Add(PairingImage(remote.Link));
      var caption=T("Scan with your phone camera. Keep Radio open.",14);
      caption.HorizontalAlignment=HorizontalAlignment.Center;options.Children.Add(Space(caption,0,12));
     }else if(address.SelectedIndex<0)info.Text="Connect to a private network, then reopen Phone.";
    }
    void Switch(){
     if(remote!=null)DisconnectRemote();
     else if(address.SelectedItem is System.Net.IPAddress ip)try{
      Passenger session=null;
      session=new Passenger(ip,cmd=>Dispatcher.Invoke(()=>session!=null&&session==remote?Command(cmd):"{}"));
      remote=session;
     }catch(Exception ex){DisconnectRemote();info.Text=Reason(ex);}
     Draw();
    }
    Draw();
    var section=Col(T("Passenger remote",26),Space(info,0,7),Space(Pair(address,toggle),0,22),Space(options,0,24));section.MaxWidth=610;
    PanelPage(section);
   }
   phone=Small("Phone",Phone);
   var topActions=Row(phone,Small("Saved stations",Stations));
   headArt.Children.Add(Space(Pair(head,topActions),21,0,17));
   layout.Children.Add(Space(headArt,0,0,0,14));
   void Rescan(){
    var previous=Root();
    if(Detect(previous)==null&&!CanDiscard())return;
    var old=known.ToArray();
    known.Clear();selected=null;
    Candidate(previous);Scan();
    foreach(var path in old)Candidate(path);
    if(previous!=Root())Inspect();
    Audit();ShowVersions();
    message.Text="Scan complete    ·    "+known.Count+" installations    ·    "+known.Except(old,StringComparer.OrdinalIgnoreCase).Count()+" new    ·    "+known.Count(x=>HasVise(x,Detect(x))&&HasCustomRadioPlugin(x,Detect(x)))+" ready";
   }
   Audit();
   var uninstall=Small("Disable radio",Uninstall);uninstall.Foreground=B("#FF9999");
   var install=Small("Set up radio",()=>ApplyStation(false,true));install.Foreground=gold;
   Border Card(string title,FrameworkElement content)=>Surface(Col(T(title,14,B("#F2EAF7")),Space(content,0,7)),B("#4312111B"),18,13,B("#22FFFFFF"));
   Page("Station",Col(Card("Station name",station),
    Space(Card("Music source",Col(selector,Space(hint,2,8),links)),0,9),
    Space(Card("Playback settings",options),0,9)));
   Page("Mix",Col(Card("Preview equalizer",mix),Space(T("EQ and crossfade affect local previews in Covenant.",13,muted),0,12)));
   Page("Ports",Col(Pair(T("Installations",16),Row(Small("Manage",PortManager),Small("Rescan",Rescan))),Space(portList,0,10)));
   var maintenance=new WrapPanel{Children={Small("Install Glass 0.12.65",InstallLocalGlass,true),Small("Check files",()=>{
    Audit();if(Detect(Root())==null){Tab(2);message.Text="Select a port first.";return;}
    ReportWindow("Radio files",RadioInstaller.Details(Root()));
   }),Small("Repair",()=>ApplyStation(true)),uninstall}};
   Page("Files",Col(Space(Btn("Set up Radio + Glass",()=>ApplyStation(false,true),true),0,0,0,10),Card("Active port",Col(checks,Space(maintenance,0,10))),
    Space(Card("Plugin packages",Col(T("VISE and Custom Radio downloads",13,muted),Space(downloadLabel,0,8),Space(new WrapPanel{Children={folderButton,Small("Use temporary files",()=>{Pref.KeepRadioZips=false;downloadLabel.Text=ArchiveLabel();Save();})}},0,10))),0,10)));
   tabButtons[2].Click+=(o,e)=>Audit();tabButtons[3].Click+=(o,e)=>Audit();Tab(0);
   var left=Surface(Col(Surface(tabs,B("#A410101B"),14,4),Space(pages,0,11)),
    new LinearGradientBrush(C("#DC292031"),C("#E1151520"),55),24,16,B("#45FFFFFF"));
   var add=Small("Add tracks",()=>{
    var dialog=new Microsoft.Win32.OpenFileDialog(){Multiselect=true,Filter="Audio|*.mp3;*.wav;*.ogg;*.m4a;*.flac;*.wma;*.aac;*.mp4"};
    if(dialog.ShowDialog(w)==true)Add(dialog.FileNames);
   },true);
   void RemoveSelected(){
    int n=queue.SelectedIndex;if(n<0)return;
    if(current==n)Stop();else if(current>n)current--;
    songs.RemoveAt(n);ShowTracks();
   }
   var remove=Small("Remove",RemoveSelected);
   remove.ToolTip="Remove from this playlist (Delete). The audio file stays on disk.";
   void Shift(int delta){
    int index=queue.SelectedIndex,other=index+delta;
    if(index<0||other<0||other>=songs.Count)return;
    var a=songs[index];songs[index]=songs[other];songs[other]=a;
    if(current==index)current=other;else if(current==other)current=index;
    ShowTracks();queue.SelectedIndex=other;queue.ScrollIntoView(queue.SelectedItem);
   }
   Point dragOrigin=new Point();int dragSource=-1;
   queue.PreviewMouseLeftButtonDown+=(s,e)=>{
    dragOrigin=e.GetPosition(queue);
    var item=ItemsControl.ContainerFromElement(queue,e.OriginalSource as DependencyObject) as ListBoxItem;
    dragSource=item==null?-1:queue.ItemContainerGenerator.IndexFromContainer(item);
   };
   queue.PreviewMouseMove+=(s,e)=>{
    if(dragSource<0||applying||e.LeftButton!=System.Windows.Input.MouseButtonState.Pressed||(e.GetPosition(queue)-dragOrigin).Length<8)return;
    int from=dragSource;dragSource=-1;
    DragDrop.DoDragDrop(queue,new DataObject("Covenant.Queue",from),DragDropEffects.Move);
   };
   queue.AllowDrop=true;
   queue.DragOver+=(s,e)=>{if(e.Data.GetDataPresent("Covenant.Queue")){e.Effects=DragDropEffects.Move;e.Handled=true;}};
   queue.Drop+=(s,e)=>{
    if(applying||!(e.Data.GetData("Covenant.Queue") is int from)||from<0||from>=songs.Count)return;
    var row=ItemsControl.ContainerFromElement(queue,e.OriginalSource as DependencyObject) as ListBoxItem;
    int to=row==null?songs.Count-1:queue.ItemContainerGenerator.IndexFromContainer(row);
    if(from==to||to<0)return;
    string active=current<0?null:songs[current];
    var track=songs[from];songs.RemoveAt(from);songs.Insert(to,track);current=active==null?-1:songs.IndexOf(active);
    ShowTracks();queue.SelectedIndex=to;e.Handled=true;
   };
   queue.PreviewKeyDown+=(s,e)=>{
    if(queue.SelectedIndex<0||applying)return;
    if(e.Key==System.Windows.Input.Key.Delete)RemoveSelected();
    else if(e.Key==System.Windows.Input.Key.Enter)Start(queue.SelectedIndex);
    else if(System.Windows.Input.Keyboard.Modifiers==System.Windows.Input.ModifierKeys.Control&&e.Key==System.Windows.Input.Key.Up)Shift(-1);
    else if(System.Windows.Input.Keyboard.Modifiers==System.Windows.Input.ModifierKeys.Control&&e.Key==System.Windows.Input.Key.Down)Shift(1);
    else return;
    e.Handled=true;
   };
   var drop=T("Drop audio   ·   MP3, FLAC, WAV, OGG, WMA, M4A, AAC, MP4",12,B("#BCB6D4"));drop.HorizontalAlignment=HorizontalAlignment.Center;
   var up=Small("↑",()=>Shift(-1));var down=Small("↓",()=>Shift(1));
   up.ToolTip="Move up (Ctrl + ↑)";down.ToolTip="Move down (Ctrl + ↓)";
   void SelectionTools(){
    int n=queue.SelectedIndex;
    up.IsEnabled=n>0;down.IsEnabled=n>=0&&n<songs.Count-1;remove.IsEnabled=n>=0;
   }
   queue.SelectionChanged+=(s,e)=>SelectionTools();SelectionTools();
   now.TextWrapping=TextWrapping.NoWrap;now.TextTrimming=TextTrimming.CharacterEllipsis;now.MaxWidth=220;now.HorizontalAlignment=HorizontalAlignment.Left;
   var transport=Row(Small("Previous",()=>Start(current<0?songs.Count-1:current-1)),play,Small("Next",()=>Start(current+1)),Small("Stop",Stop),Space(volume,10));
   var dropZone=Surface(drop,Accent(.045),12,8,Accent(.22));
   Click(dropZone,()=>add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)),"Choose music files");
   layout.PreviewDragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))dropZone.Background=Accent(.22);};
   layout.PreviewDragLeave+=(s,e)=>dropZone.Background=Accent(.045);
   layout.AddHandler(DragDrop.PreviewDropEvent,new DragEventHandler((s,e)=>dropZone.Background=Accent(.045)),true);
   
   art.Clip=new RectangleGeometry(new Rect(0,0,55,55),12,12);
   var meta=Col(onAir,Space(now,0,3));meta.VerticalAlignment=VerticalAlignment.Center;
   var preview=Surface(Col(Pair(Row(art,Space(meta,13)),time),Space(seek,0,10),Space(transport,0,8)),
    new LinearGradientBrush(C("#90412A35"),C("#79252439"),24),20,16,B("#54FFFFFF"));
   var trackPanel=Surface(new Grid{Children={queue,empty}},B("#AB0C101C"),14,3,B("#1AFFFFFF"));
   var deckPanel=new DockPanel();
   var queueBar=Pair(count,Row(up,down,remove,add));
   DockPanel.SetDock(queueBar,Dock.Top);deckPanel.Children.Add(Space(queueBar,0,0,0,9));
   DockPanel.SetDock(preview,Dock.Bottom);deckPanel.Children.Add(Space(preview,0,12,0,0));
   DockPanel.SetDock(dropZone,Dock.Bottom);deckPanel.Children.Add(Space(dropZone,0,8,0,0));
   queue.Height=double.NaN;queue.MinHeight=148;queue.MaxHeight=300;
   deckPanel.Children.Add(trackPanel);
   var right=Surface(deckPanel,
    new LinearGradientBrush(C("#C5262536"),C("#E613141F"),70),24,16,B("#48FFFFFF"));
   var bodyGrid=new Grid();
   bodyGrid.ColumnDefinitions.Add(new ColumnDefinition());
   bodyGrid.ColumnDefinitions.Add(new ColumnDefinition());
   bodyGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   bodyGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   bodyGrid.Children.Add(left);bodyGrid.Children.Add(right);layout.Children.Add(bodyGrid);
   fitRadio=()=>{
    bool compact=W<1020;
    signal.Visibility=W<1050?Visibility.Hidden:Visibility.Visible;
    bodyGrid.ColumnDefinitions[0].Width=new GridLength(compact?1:.9,GridUnitType.Star);
    bodyGrid.ColumnDefinitions[1].Width=compact?new GridLength(0):new GridLength(1,GridUnitType.Star);
    Grid.SetColumn(right,compact?0:1);Grid.SetRow(right,compact?1:0);
    right.Margin=compact?new Thickness(0,12,0,0):new Thickness(14,0,0,0);
   };
   message.MaxWidth=990;message.HorizontalAlignment=HorizontalAlignment.Left;
   var statusArea=new Grid();statusArea.Children.Add(portStatus);statusArea.Children.Add(message);
   message.SetBinding(TextBlock.ToolTipProperty,new System.Windows.Data.Binding("Text"){Source=message});
   message.MaxHeight=42;
   message.TextWrapping=TextWrapping.Wrap;message.TextTrimming=TextTrimming.CharacterEllipsis;
   var textChanges=System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty,typeof(TextBlock));
   EventHandler refreshStatus=(o,e)=>portStatus.Visibility=message.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
   textChanges.AddValueChanged(message,refreshStatus);

   portStatus.Visibility=message.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
   var status=Pair(Col(T("PORT STATUS",11,muted),Space(statusArea,0,4)),Row(updateButton,install,Small("Apply station",()=>ApplyStation(),true)));
   var footer=Surface(status,B("#D5121119"),22,14,B("#44FFFFFF"));
   layout.Children.Add(Space(footer,0,14));
   radioBack=()=>{if(subpage.Visibility==Visibility.Visible)Back();else Close();};
   releaseRadio=()=>{
    if(applying||(!restarting&&!CanDiscard()))return false;
    textChanges.RemoveValueChanged(message,refreshStatus);
    tick.Stop();ReleaseDeck();
    return true;
   };
   if(!smokeMode)rootPanel.Loaded+=async(o,e)=>{
      try{var found=await Task.Run(()=>Discover().ToArray());
       foreach(var folder in found)Candidate(folder);
       if(pages.Children.Count>2&&pages.Children[2].IsVisible)DrawPorts();
      }catch(Exception ex){message.Text="Rescan unavailable. "+Reason(ex);}
     };
   radioView=rootPanel;
  }
 }
}

