// Adapted from mladikipe/Covenant-GTA6Radio @ 56702da. Integrated station manager.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;

namespace Covenant {
public sealed class RadioInstallOptions
{
    public string StationName { get; set; } = "Covenant";
    public bool PauseOnVehicleExit { get; set; } = true;
    public bool ResumeExactPosition { get; set; } = true;
    public int FadeDurationMs { get; set; } = 450;
    public bool SpatialMuffling { get; set; } = true;
    public bool ShuffleOnStart { get; set; } = false;
    public bool LoopPlaylist { get; set; } = true;
    public bool NormalizeVolume { get; set; } = true;
    public string MenuHotkey { get; set; } = "Ctrl + Shift + K";
}

public static class RadioInstaller
{

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3),MaxResponseContentBufferSize=256L*1024*1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CovenantInstaller/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static string ResolvePluginDirectory(string portRoot, StationPort port)
    {
        var altFull = Path.Combine(portRoot, port.AltPluginSubPath);
        var altParent = Path.GetDirectoryName(altFull);
        var primary=Path.Combine(portRoot,port.PluginSubPath);
        // Prefer the installed plugin over an empty legacy VISE directory.
        if(File.Exists(Path.Combine(Path.GetDirectoryName(primary),"gta6-custom-radio.asi")))return primary;
        if (!string.IsNullOrEmpty(altParent) && Directory.Exists(altParent))
            return altFull;

        return Path.Combine(portRoot, port.PluginSubPath);
    }


    public sealed class StationPort {
        public string Name {get;set;}
        public string[] SearchPaths {get;set;}
        public string[] Executables {get;set;}
        public string PluginSubPath {get;set;}
        public string AltPluginSubPath {get;set;}
        public string[] ViseFiles {get;set;}
        public bool Matches(string root)=>Executables.Any(n=>File.Exists(Path.Combine(root,n)));
    }
    public sealed class Manifest {public StationPort[] Ports {get;set;}}
    static byte[] Resource(string key){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(key))
        using(var memory=new MemoryStream()){stream.CopyTo(memory);return memory.ToArray();}
    }
    internal static readonly StationPort[] Ports=new JavaScriptSerializer().Deserialize<Manifest>(Encoding.UTF8.GetString(Resource("ports.json"))).Ports;
    public static StationPort Detect(string root){
        if(string.IsNullOrWhiteSpace(root)||!Directory.Exists(root)||Directory.GetParent(root)==null)return null;
        if(File.Exists(Path.Combine(root,"larp.exe"))&&!File.Exists(Path.Combine(root,"larp-amd.exe"))&&!File.Exists(Path.Combine(root,"LarpAMD.exe")))
            return System.Text.RegularExpressions.Regex.IsMatch(root,@"(?i)larp[-_ ]?amd|amd[-_ ]?larp")?Ports[2]:Ports[3];
        return Ports.FirstOrDefault(p=>p.Matches(root));
    }
    public static IEnumerable<string> Discover()=>ScanFolders().Distinct(StringComparer.OrdinalIgnoreCase);
    static IEnumerable<string> ScanFolders(){
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roots=new HashSet<string>(Ports.SelectMany(p=>p.SearchPaths).Select(Environment.ExpandEnvironmentVariables),StringComparer.OrdinalIgnoreCase);
        foreach(var parent in new[]{local,Path.Combine(local,"Programs"),Path.Combine(local,"AmericasLauncher","sources")})
            foreach(var d in Children(parent))
                if(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(d),@"(?i)victory|bogdy|larp|vodka|cnf|tequila|darner|cointosser|fidelity"))roots.Add(d);
        roots.Add(Path.Combine(local,"Covenant","Ports"));
        foreach(var drive in DriveInfo.GetDrives().Where(x=>x.DriveType==DriveType.Fixed))
            foreach(var folder in new[]{"Games","Tools",@"SteamLibrary\steamapps\common"}){
                var parent=Path.Combine(drive.Name,folder);
                foreach(var d in Children(parent))
                    if(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(d),@"(?i)victory|bogdy|larp|vodka|cnf|tequila|darner|cointosser|fidelity|gta[ _-]?(vi|6)|grand theft auto vi"))roots.Add(d);
            }
        foreach(var brand in new[]{"app.skuza.vodka","app.tequila.launcher"}){
            try{
                var config=Path.Combine(local,brand,"launcher-config.json");
                if(!File.Exists(config)||new FileInfo(config).Length>1048576)continue;
                var map=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(config));
                if(map.TryGetValue("paths",out var paths)&&paths is Dictionary<string,object> fields&&fields.TryGetValue("larpExe",out var value)&&value is string exe&&
                    System.Text.RegularExpressions.Regex.IsMatch(exe,@"^[A-Za-z]:\\")&&File.Exists(exe))roots.Add(Path.GetDirectoryName(exe));
            }catch(Exception){}
        }
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue=new Queue<Tuple<string,int>>(roots.Where(Directory.Exists).Select(x=>Tuple.Create(x,0)));
        while(queue.Count>0 && seen.Count<3000){
            var next=queue.Dequeue();var root=next.Item1;
            if(!seen.Add(root))continue;
            if(Detect(root)!=null)yield return PortRoot(root);
            if(next.Item2>=5)continue;
            foreach(var dir in Children(root).Take(120)){
                var name=Path.GetFileName(dir);
                if(next.Item2>0&&!System.Text.RegularExpressions.Regex.IsMatch(name,@"(?i)^(launcher|native|sources|versions?|bin|target|release|builds?|current|runner|win64|x64|ports?|dist|v?\d.*|.*(victory|larp|vodka|bogdy|cnf|tequila|darner|cointosser|fidelity).*)$"))continue;
                queue.Enqueue(Tuple.Create(dir,next.Item2+1));
            }
        }
    }
    static string[] Children(string path){
        try{return Directory.GetDirectories(path).Where(d=>(File.GetAttributes(d)&FileAttributes.ReparsePoint)==0).ToArray();}
        catch(IOException){return new string[0];}catch(UnauthorizedAccessException){return new string[0];}
    }
    public static Version FolderVersion(string path){
        Version v;return Version.TryParse(Path.GetFileName(path).TrimStart('v','V').Split('-','+')[0],out v)?v:new Version(0,0);
    }
    static bool Present(string file)=>File.Exists(file)&&new FileInfo(file).Length>0;
    public static bool HasVise(string root,StationPort port)=>port.ViseFiles.Concat(new[]{"ViceHook.dll",@"plugins\vise-luau.asi"}).All(n=>Present(Path.Combine(root,n)));
    const string GlassDigest="FC685941FB483F8D4BBC2DED38D74E2BDB2E31B09D35FA21A97EDF1A0EA93E50";
    static bool GlassBytes(byte[] bytes,bool installed=false){
        using(var sha=System.Security.Cryptography.SHA256.Create())
        {
            var hash=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
            return hash==GlassDigest||installed&&(hash==LocalDigest||hash=="45DAD9A48EAF32C6A46E9330D61EB1BC2B592BB8CFA40F92F2182869C491A3FD"||hash=="FE21CB7C852515DC8FB07B9A98A6E240F9F5DF3E4FDADED79E6B2F5DAD3CEC39"||hash=="0C43CDA075D98E0FCE296BB9A7F2FC5A57A960301D668C414C98580CCB81C7C0"||hash=="56C5369FCD413EA4F4243DBAF90EC66105369B1C88B59B8B3A3C9D4DB3363104"||hash=="A856553F0BA00A50EDF388249B33B924C90E479621E3FB7D4C6EA473ECB324A1"||hash=="327900D5C6075D115DE2460E759AFCBD85470D3B7A53B34BD3F29C78E3ED889D"||
                hash=="3AB48359C6682712BDCEE978880C0A82F463773A47A520C48E09ABE3B52C359E");
        }
    }
    static string Module(string dir)=>Path.Combine(Path.GetDirectoryName(dir),"gta6-custom-radio.asi");
    static bool IsGlass(string dir){
        var file=Module(dir);
        try{return Present(file)&&new FileInfo(file).Length<=4194304&&(GlassBytes(File.ReadAllBytes(file),true)||Receipt(file)!=null);}
        catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    internal static string PortRoot(string path){
        if(string.IsNullOrWhiteSpace(path))return path;
        var root=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        if(string.Equals(Path.GetFileName(root),"native",StringComparison.OrdinalIgnoreCase)){
            var parent=Path.GetDirectoryName(root);
            var port=Detect(parent);
            if(port!=null&&port.Matches(root)&&!File.Exists(Path.Combine(root,"vise-bundle.json"))&&
               !Present(Module(ResolvePluginDirectory(root,port))))return parent;
        }
        return root;
    }
    public static void RequireClosed(string root){
        root=PortRoot(root);
        var prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        var port=Detect(root)??throw new IOException("Choose an installed port.");
        foreach(var exe in port.Executables){
            foreach(var proc in System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe))){
                using(proc){
                    try{
                        if(proc.MainModule.FileName.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
                            throw new IOException("Close GTA VI before installing Radio Glass.");
                    }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){throw new IOException("Close GTA VI before installing Radio Glass.");}
                }
            }
        }
    }
    const string LocalDigest="4EA9855791E0205D569DD91A940844B44DC20DCC197847BE912D54E113CAF1A6";
    internal static bool LocalGlass(byte[] bytes){
        using(var sha=System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","")==LocalDigest;
    }
    public static bool BundledGlass(string root){
        try{
            var port=Detect(root);
            if(port==null)return false;
            var file=Module(ResolvePluginDirectory(root,port));
            return Present(file)&&new FileInfo(file).Length<=4194304&&LocalGlass(File.ReadAllBytes(file));
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    const string Stock210="A5A327D77C8CBE08E84716C3C74E3B57AF80E1E57BA21DEB255D4BF24723E2FB";
    static bool StockRadio210(string file){
        if(!Present(file)||new FileInfo(file).Length!=2986496)return false;
        using(var sha=SHA256.Create())using(var stream=File.OpenRead(file))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")==Stock210;
    }
    public static string GlassStatus(string root){
        try{
            var port=Detect(root);
            if(port==null)return "Select a port";
            var dir=ResolvePluginDirectory(root,port);
            var file=Module(dir);
            if(!Present(file))return "Radio missing";
            if(StockRadio210(file))return "Stock Radio 2.1.0 / no Glass";
            if(!BundledGlass(root))return IsGlass(dir)?"Earlier Glass build":"Unrecognized plugin";
            var log=Path.Combine(dir,"radio.log");
            if(File.Exists(log)&&File.GetLastWriteTimeUtc(log)>=File.GetLastWriteTimeUtc(file)){
                using(var stream=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    stream.Position=Math.Max(0,stream.Length-524288);
                    using(var reader=new StreamReader(stream)){
                        string tail=reader.ReadToEnd();
                        int session=tail.LastIndexOf("custom-radio: session started",StringComparison.Ordinal);
                        if(session>=0&&tail.IndexOf("Covenant Glass 0.12.65 loaded",session,StringComparison.Ordinal)>=0)
                            return "0.12.65 loaded in last session";
                    }
                }
            }
            return "0.12.65 installed";
        }catch(IOException){return "File in use";}catch(UnauthorizedAccessException){return "Check folder access";}
    }
    internal static bool Ready(string root){
        var port=Detect(root);
        return port!=null&&HasVise(root,port)&&HasCustomRadioPlugin(root,port)&&GlassVersion(root)>=new Version(0,12,65)
            &&Present(Path.Combine(ResolvePluginDirectory(root,port),"radio.ini"));
    }
    internal static async Task InstallStation(string root,Action<string> stage){
        root=PortRoot(root);
        var port=Detect(root)??throw new IOException("This game build is no longer available.");
        RequireClosed(root);
        var dir=ResolvePluginDirectory(root,port);
        Guard(root);Guard(dir);
        var existing=File.Exists(Path.Combine(dir,"radio.ini"))||File.Exists(Path.Combine(dir,"playlist.json"))||
            File.Exists(Path.Combine(dir,"youtube.txt"))||File.Exists(Path.Combine(dir,"logo.png"))||Directory.Exists(Path.Combine(dir,"music"));
        if(Ready(root))return;
        if(Version.TryParse(Installed(root,1).TrimStart('v'),out var version)&&version>new Version(2,1,0))
            throw new IOException("Keep your newer radio until a matching Glass version is available.");
        var vise=HasVise(root,port);
        var radio=HasCustomRadioPlugin(root,port);
        stage("Checking dependencies");
        var stock=radio?null:await Latest(1);
        if(stock!=null&&stock.tag_name.TrimStart('v')!="2.1.0")throw new IOException("A matching Glass build is needed for the latest Custom Radio.");
        if(!vise){
            stage("Installing VISE");
            await InstallPackage(root,0,null,await Latest(0));
        }
        if(!radio){
            stage("Installing Custom Radio");
            await InstallPackage(root,1,null,stock);
        }
        RequireClosed(root);
        if(!existing){
            stage("Creating your station");
            Apply(root,new RadioInstallOptions(),"local",new string[0],"");
        }
        stage("Verifying Glass");
        if(!Ready(root))SetupGlass(root);
        if(!Ready(root))throw new IOException("Radio setup could not be verified. Check the game folder and retry.");
    }
    public static void SetupGlass(string root){
        string file=GlassTarget(root);
        if(GlassVersion(root)>new Version(0,12,65))throw new IOException("A newer Glass version is installed.");
        string current=Installed(root,1);
        if(Version.TryParse(current.TrimStart('v'),out var radio)&&radio>new Version(2,1,0))
            throw new IOException("This port has a newer radio. Keep it until a matching Glass build is available.");
        var bytes=Resource("CovenantGlass.asi");
        if(!LocalGlass(bytes))throw new IOException("Glass verification failed. Reinstall Covenant.");
        if(LocalGlass(File.ReadAllBytes(file)))return;
        RequireClosed(root);
        Put(file,bytes);
        if(!LocalGlass(File.ReadAllBytes(file)))throw new IOException("Unable to verify installed Glass.");
    }
    static string GlassTarget(string root){
        var port=Detect(root)??throw new IOException("Select a supported game folder.");
        var dir=ResolvePluginDirectory(root,port);
        Guard(dir);
        RequireClosed(root);
        if(!HasVise(root,port)||!Present(Module(dir))||!Present(Path.Combine(dir,"radio.ini")))
            throw new IOException("Install VISE and Custom Radio, then apply your station first.");
        return Module(dir);
    }
    static string Record(string file)=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CovenantRadio","Glass",BitConverter.ToString(HashFile(file)).Replace("-","")+".version");
    static byte[] HashFile(string file){
        using(var sha=SHA256.Create())return sha.ComputeHash(File.ReadAllBytes(file));
    }
    static Version Receipt(string file){
        var path=Record(file);
        return File.Exists(path)&&Version.TryParse(File.ReadAllText(path),out var v)?v:null;
    }
    internal static Version GlassVersion(string root){
        var port=Detect(root);
        if(port==null)return null;
        var file=Module(ResolvePluginDirectory(root,port));
        if(!Present(file)||new FileInfo(file).Length>4194304)return null;
        var bytes=File.ReadAllBytes(file);
        if(LocalGlass(bytes))return new Version(0,12,65);
        if(GlassBytes(bytes))return new Version(0,12,58);
        return Receipt(file)??(GlassBytes(bytes,true)?new Version(0,0,0):null);
    }
    internal static async Task<bool> InstallGlassAsync(string root,UpdatePackage package,IProgress<int> progress){
        if(package==null||!package.Glass)throw new IOException("Check for Glass updates and try again.");
        var target=GlassTarget(root);
        if(GlassVersion(root)>=package.Version)return false;
        var bytes=await package.Download(progress).ConfigureAwait(false);
        if(!package.Matches(bytes)||!String.Equals(target,GlassTarget(root),StringComparison.OrdinalIgnoreCase))
            throw new IOException("The plugin or game folder changed. Please retry.");
        if(GlassVersion(root)>=package.Version)return false;
        if(!GlassBytes(bytes)){
            var record=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CovenantRadio","Glass",package.Digest.ToUpperInvariant()+".version");
            Directory.CreateDirectory(Path.GetDirectoryName(record));
            File.WriteAllText(record,package.Version.ToString());
        }
        Put(target,bytes);
        return true;
    }
    public static bool HasCustomRadioPlugin(string portRoot, StationPort port)
    {
        string dir=ResolvePluginDirectory(portRoot,port);
        return Present(Path.Combine(Path.GetDirectoryName(dir),"gta6-custom-radio.asi"))&&(Present(Path.Combine(dir,"Soloist.Native.exe"))||IsGlass(dir)||StockRadio210(Module(dir)));
    }
    public static readonly string[] Repos={"letilav0/VISE","kunaiss/GTA-6-Custom-Radio-Station","","skuza-oss/vodka","github/iceboerg00--larp-amd","recklessfish/CNF-Larp","larpcity/larp","VGLALALA/vodka-rdna"};
    public static readonly string[] Components={"VISE","Custom Radio","Victory","VODKA","LARP AMD","CNF Larp","LarpCity","VODKA RDNA"};
    public static int PortIndex(StationPort p)=>Array.IndexOf(Ports,p)>=4?2:2+Array.IndexOf(Ports,p);
    public static int SourceIndex(string root){
        var i=PortIndex(Detect(root));
        if(i==3&& (File.Exists(Path.Combine(root,"vodka-rdna.exe"))||File.Exists(Path.Combine(root,"vodka-amd.exe"))||System.Text.RegularExpressions.Regex.IsMatch(root,"(?i)rdna|vodka[-_ ]?amd")))return 7;
        if(i==5&&root.IndexOf("cnf",StringComparison.OrdinalIgnoreCase)<0)return 6;
        return i;
    }
    static string Host(int i)=>i==6?"git.larpcity.xyz":i==4||i==5?"git.gtahub.st":"github.com";
    public static string ReleasePage(int i)=>"https://"+Host(i)+"/"+Repos[i]+"/releases";
    static string Api(int i)=>(Host(i)=="github.com"?"https://api.github.com":"https://"+Host(i)+"/api/v1")+"/repos/"+Repos[i]+"/releases";
    public static string Reason(Exception ex)=>ex is OperationCanceledException?"Connection timed out. Try again.":ex.GetBaseException().Message;
    public static string Installed(string root,int i){
        var p=Detect(root);if(p==null)return "Missing";
        try{
            if(i==0){
                if(!HasVise(root,p))return "Missing";
                var meta=Path.Combine(root,"vise-bundle.json");
                if(File.Exists(meta)){
                    var v=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(meta));
                    if(v.ContainsKey("version"))return v["version"].ToString();
                }
            }else if(i==1){
                if(!HasCustomRadioPlugin(root,p))return "Missing";
                if(BundledGlass(root)||StockRadio210(Module(ResolvePluginDirectory(root,p))))return "2.1.0";
                foreach(var file in new[]{".covenant-radio-version","VERSION"}){
                    var path=Path.Combine(root,file);
                    if(File.Exists(path)&&new FileInfo(path).Length<120&&Version.TryParse(File.ReadAllText(path).Trim().TrimStart('v'),out var version))return version.ToString();
                }
            }else{
                if(i==2&&FolderVersion(root).Major>0)return FolderVersion(root).ToString();
                var exe=Launcher(root,i);
                if(exe==null)return "Not found here";
                var version=System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileVersion;
                var stamp=Path.Combine(root,".covenant-port-"+i);
                if(string.IsNullOrWhiteSpace(version)&&File.Exists(stamp)&&new FileInfo(stamp).Length<120){
                    var meta=File.ReadAllLines(stamp);if(meta.Length==2&&meta[1]==File.GetLastWriteTimeUtc(exe).Ticks.ToString())return meta[0];
                }
                if(!string.IsNullOrWhiteSpace(version))return version;
            }
        }catch{}
        return "Present · version unknown";
    }
    static string Launcher(string root,int i){
        var names=Detect(root).Executables;
        return names.Select(n=>Path.Combine(root,n)).FirstOrDefault(File.Exists);
    }
    static string[] Required(string root){
        var port=Detect(root);
        var dir=ResolvePluginDirectory(root,port);
        var required=new[]{"xinput1_4.dll","vise_core.dll","ViceHook.dll",@"plugins\vise-luau.asi",@"scripts\gta6_covenant_radio.lua"}.Select(n=>Path.Combine(root,n))
          .Concat(new[]{Path.Combine(Path.GetDirectoryName(dir),"gta6-custom-radio.asi")})
          .Concat(new[]{"Soloist.Native.exe","radio.ini","playlist.json","logo.png"}.Select(n=>Path.Combine(dir,n))).ToArray();
        return IsGlass(dir)||StockRadio210(Module(dir))?required.Where(f=>Path.GetFileName(f)!="Soloist.Native.exe").ToArray():required;
    }
    public static string Details(string root){
        var port=Detect(root);if(port==null)return "Select a supported installation first.";
        var dir=ResolvePluginDirectory(root,port);
        var report=new List<string>{port.Name,root,""};
        bool ready=true;
        foreach(var path in Required(root)){
            bool ok=Present(path);
            if(ok&&Path.GetFileName(path)=="playlist.json")try{
                var pl=new JavaScriptSerializer().Deserialize<Playlist>(File.ReadAllText(path));
                ok=pl?.tracks!=null&&pl.tracks.All(t=>t!=null&&!string.IsNullOrEmpty(t.fileName)&&Path.GetFileName(t.fileName)==t.fileName&&Audio(t.fileName)&&Present(Path.Combine(dir,"music",t.fileName)));
            }catch{ok=false;}
            ready&=ok;
            report.Add((ok?"[OK]   ":"[MISSING / INVALID]   ")+path.Substring(root.Length).TrimStart('\\'));
        }
        report.Add("\n"+ReadTracks(dir).Length+" playable files   ·   "+(ready?"Files present":"Repair needed"));
        return string.Join("\n",report);
    }
    public static string FileCheck(string root){
        if(Detect(root)==null)return "Folder not found";
        var required=Required(root);
        var missing=required.Where(f=>!File.Exists(f)||new FileInfo(f).Length==0).Select(f=>Path.GetFileName(f)).ToArray();
        return (required.Length-missing.Length)+" / "+required.Length+" files"+(missing.Length==0?"   ·   Files present":"   ·   Missing or empty: "+string.Join(", ",missing));
    }
    public static string Report(string root){
        var p=Detect(root);if(p==null)return "Not detected";
        var dir=ResolvePluginDirectory(root,p);
        return p.Name+"    /    "+root+"\n"+string.Join("     ·     ",new[]{0,1,SourceIndex(root)}.Select(i=>Components[i]+"   "+Installed(root,i)))+
            "\nStation "+(File.Exists(Path.Combine(dir,"radio.ini"))?"ready":"missing")+"    /    Script "+(File.Exists(Path.Combine(root,"scripts","gta6_covenant_radio.lua"))?"ready":"missing");
    }
    public static async Task<Release[]> History(int i){
        using(var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(15)))
        using(var response=await Http.GetAsync(Api(i)+"?per_page=20",timeout.Token)){
            response.EnsureSuccessStatusCode();
            return new JavaScriptSerializer{MaxJsonLength=12000000}.Deserialize<Release[]>(await response.Content.ReadAsStringAsync())
                .Where(v=>!string.IsNullOrEmpty(v.tag_name)&&v.assets!=null&&v.assets.Any(a=>a.name!=null&&a.name.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)&&(a.digest??"").StartsWith("sha256:"))).ToArray();
        }
    }
    internal static Asset Package(Release release,int index){
        return release?.assets?.FirstOrDefault(x=>{
            string n=(x?.name??"").ToLowerInvariant();
            return n.EndsWith(".zip")&&(index==0?n.Contains("runner-bundle")&&n.Contains("windows")&&n.Contains("x64"):index==1?n=="gta6-custom-radio.zip":index==7?n=="vodka-rdna-win64.zip":n=="vodka-win64.zip")
                &&System.Text.RegularExpressions.Regex.IsMatch(x.digest??"","^sha256:[0-9a-fA-F]{64}$")
                &&(x.browser_download_url??"").StartsWith("https://github.com/"+Repos[index]+"/releases/download/",StringComparison.OrdinalIgnoreCase);
        });
    }
    public static async Task<Release> Latest(int i){
        string json;
        using(var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(18)))
        using(var response=await Http.GetAsync(Api(i)+"/latest",timeout.Token)){
            if(!response.IsSuccessStatusCode)throw new IOException("HTTP "+(int)response.StatusCode);
            json=await response.Content.ReadAsStringAsync();
        }
        var r=new JavaScriptSerializer().Deserialize<Release>(json);
        if(r==null||r.assets==null||string.IsNullOrWhiteSpace(r.tag_name))throw new InvalidDataException("Missing release details");
        if(i<2&&Package(r,i)==null)throw new InvalidDataException("No verified Windows package");
        return r;
    }
    public static int CompareVersions(string current,string latest){
        Version Parse(string v){
            if(!Version.TryParse(v.Trim().TrimStart('v','V'),out var t))return null;
            return new Version(t.Major,t.Minor,Math.Max(0,t.Build),Math.Max(0,t.Revision));
        }
        var a=Parse(current);var b=Parse(latest);
        return a==null||b==null?2:a.CompareTo(b);
    }
    public static void RemoveRadio(string root){
        RequireClosed(root);
        var p=Detect(root)??throw new IOException("Choose a port.");
        string plugin=Path.Combine(Path.GetDirectoryName(ResolvePluginDirectory(root,p)),"gta6-custom-radio.asi");
        foreach(var file in new[]{plugin,Path.Combine(root,"scripts","gta6_covenant_radio.lua")}){
            Guard(Path.GetDirectoryName(file));if(File.Exists(file))File.Move(file,file+"."+DateTime.UtcNow.Ticks+".bak");
        }
    }
    static void Guard(string path){
        var dir=new DirectoryInfo(path);
        while(dir!=null){
            if(dir.Exists&&(dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Choose a direct game folder without junctions.");
            dir=dir.Parent;
        }
    }
    public static void BackupConfig(string root){
        var p=Detect(root);if(p==null)return;
        var radio=ResolvePluginDirectory(root,p);
        var backup=Path.Combine(root,"Covenant-Backups",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff"));
        Guard(backup);
        foreach(var folder in new[]{root,radio,Path.Combine(root,"scripts")}){
            if(!Directory.Exists(folder))continue;
            Guard(folder);
            foreach(var file in Directory.GetFiles(folder)){
                var item=new FileInfo(file);
                if(item.Length>8*1024*1024||(item.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                if(!new[]{".json",".ini",".toml",".cfg",".yaml",".yml"}.Contains(item.Extension,StringComparer.OrdinalIgnoreCase)&&
                    !new[]{"youtube.txt","game-folder.txt","gta6_covenant_radio.lua"}.Contains(item.Name,StringComparer.OrdinalIgnoreCase))continue;
                var dest=Path.Combine(backup,file.Substring(root.Length).TrimStart('\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(dest));File.Copy(file,dest);
            }
        }
    }
    internal static void SaveArchive(string downloads,string name,byte[] bytes){
        if(string.IsNullOrWhiteSpace(downloads))return;
        Guard(downloads);Directory.CreateDirectory(downloads);
        var file=Path.Combine(downloads,name);
        if(File.Exists(file)&&(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException("Choose a different ZIP folder.");
        if(!File.Exists(file)||!File.ReadAllBytes(file).SequenceEqual(bytes))Put(file,bytes);
    }
    internal static string NewerBuild(string root,IEnumerable<string> installed){
        var port=Detect(root);
        if(port==null||FolderVersion(root).Major==0)return null;
        return installed.Where(f=>Detect(f)==port&&string.Equals(Path.GetDirectoryName(root),Path.GetDirectoryName(f),StringComparison.OrdinalIgnoreCase)&&FolderVersion(f)>FolderVersion(root))
            .OrderByDescending(FolderVersion).FirstOrDefault();
    }
    public static async Task InstallPackage(string root,int index,string downloads,Release release,bool fresh=false){
        bool create=fresh&&(index==3||index==7)&&!Directory.Exists(root);
        if(fresh&&!create)throw new IOException("Choose an empty destination or update the installed port.");
        var port=create?Ports[1]:Detect(root)??throw new IOException("Select the GTA VI port directory.");
        Guard(root);if(index>=2||!string.IsNullOrWhiteSpace(downloads))Guard(downloads);
          if(index==1&&IsGlass(ResolvePluginDirectory(root,port)))throw new IOException("Radio Glass is installed. Restore your backup before switching to the stock plugin.");
        if(!create&&index>=2&& (index!=3&&index!=7||SourceIndex(root)!=index))throw new IOException("Use the port launcher for this build.");
        var asset=Package(release,index);
        var prefix="https://github.com/"+Repos[index]+"/releases/download/";
        if(asset==null||string.IsNullOrEmpty(asset.name)||asset.name.Contains(":")||string.IsNullOrEmpty(asset.browser_download_url)||!asset.browser_download_url.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||Path.GetFileName(asset.name)!=asset.name||!(asset.digest??"").StartsWith("sha256:"))throw new IOException("No verified release available. Install the dependency manually.");
        byte[] bytes;
        using(var request=new HttpRequestMessage(HttpMethod.Get,asset.browser_download_url)){
            request.Headers.Accept.ParseAdd("application/octet-stream");
            using(var response=await Http.SendAsync(request)){
                response.EnsureSuccessStatusCode();
                bytes=await response.Content.ReadAsByteArrayAsync();
            }
        }
        using(var hash=SHA256.Create()){
            string digest=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");
            if(!digest.Equals(asset.digest.Substring(7),StringComparison.OrdinalIgnoreCase))throw new IOException("Release checksum mismatch.");
        }
        // The installer reads verified bytes directly. No persistent copy unless explicitly requested.
        SaveArchive(downloads,asset.name,bytes);
        if(!create&&index>=2&&Launcher(root,index)==null)return;
        var staging=Path.Combine(Path.GetTempPath(),"CovenantRadio-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try{
            if(asset.name.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)||asset.name.EndsWith(".vmod",StringComparison.OrdinalIgnoreCase)){
                using(var zip=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read)){
                    long left=1024L*1024*1024;
                    if(zip.Entries.Count>10000)throw new InvalidDataException("Package is too large.");
                    foreach(var item in zip.Entries){
                        var relative=item.FullName.Replace('/','\\');
                        if(relative.Contains(":")||Path.IsPathRooted(relative)||relative.Split('\\').Any(n=>n==".."||n.TrimEnd(' ','.')!=n))throw new InvalidDataException("Invalid package name.");
                        var output=Path.GetFullPath(Path.Combine(staging,relative));
                        if(!output.StartsWith(staging+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Invalid package directory.");
                        if(item.Name.Length==0)continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(output));
                        using(var input=item.Open())
                        using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write)){
                            byte[] chunk=new byte[65536];int n;
                            while((n=input.Read(chunk,0,chunk.Length))>0){
                                left-=n;if(left<0)throw new InvalidDataException("Package is too large.");
                                file.Write(chunk,0,n);
                            }
                        }
                    }
                }
            }else File.WriteAllBytes(Path.Combine(staging,asset.name),bytes);
            var payload=UnwrapSingleRootDirectory(staging);
            if(Directory.Exists(Path.Combine(staging,"plugins"))||Directory.Exists(Path.Combine(staging,"vicemods")))payload=staging;
            if(!create){RequireClosed(root);BackupConfig(root);}
            if(index==0){
                if(!HasVise(payload,port))throw new IOException("Unexpected VISE layout.");
                CopyDirectoryRecursive(payload,root);
            }else if(index==1){
                string src=Path.Combine(payload,"plugins");
                if(!File.Exists(Path.Combine(src,"gta6-custom-radio.asi"))||!File.Exists(Path.Combine(src,"gta6-custom-radio","Soloist.Native.exe")))throw new IOException("Unexpected radio layout.");
                CopyDirectoryRecursive(src,Path.GetDirectoryName(ResolvePluginDirectory(root,port)));
                Put(Path.Combine(root,".covenant-radio-version"),Utf.GetBytes(release.tag_name));
            }else{
                if(!File.Exists(Path.Combine(payload,create?"vodka.exe":Path.GetFileName(Launcher(root,index)))))throw new IOException("Downloaded ZIP only. Launcher layout differs from this folder.");
                if(create){
                    var stage=root+".partial-"+Guid.NewGuid().ToString("N");
                    try{CopyDirectoryRecursive(payload,stage);Directory.Move(stage,root);}
                    finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
                }else CopyDirectoryRecursive(payload,root);
                Put(Path.Combine(root,".covenant-port-"+index),Utf.GetBytes(release.tag_name+"\n"+File.GetLastWriteTimeUtc(Launcher(root,index)).Ticks));
            }
        }finally{if(Directory.Exists(staging))Directory.Delete(staging,true);}
    }
    public sealed class Release {public string tag_name {get;set;} public Asset[] assets {get;set;}}
    public sealed class Asset {public long id {get;set;} public string name {get;set;} public string browser_download_url {get;set;} public string digest {get;set;}="";}
    private static string UnwrapSingleRootDirectory(string extractDir)
    {
        var files = Directory.GetFiles(extractDir);
        var dirs = Directory.GetDirectories(extractDir);
        if (files.Length == 0 && dirs.Length == 1)
            return dirs[0];
        return extractDir;
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destinationDir)
    {
        Guard(destinationDir); Directory.CreateDirectory(destinationDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var dest = Path.Combine(destinationDir, Path.GetFileName(file));
            if(File.Exists(dest)&&(File.GetAttributes(dest)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked destination file: "+dest);
            if(!File.Exists(dest))File.Copy(file,dest,false);
            else if(new[]{".exe",".dll",".asi",".pdb",".lsix"}.Contains(Path.GetExtension(dest),StringComparer.OrdinalIgnoreCase)||Path.GetFileName(dest)=="vise-bundle.json"||Path.GetFileName(dest)=="runners.json"){
                var next=File.ReadAllBytes(file);
                if(!File.ReadAllBytes(dest).SequenceEqual(next))Put(dest,next);
            }
        }
        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            var destSub = Path.Combine(destinationDir, Path.GetFileName(dir));
            CopyDirectoryRecursive(dir, destSub);
        }
    }



    static readonly Encoding Utf=new UTF8Encoding(false);
    static void Put(string dest,byte[] bytes){
        if(File.Exists(dest)){
            var info=new FileInfo(dest);
            if((info.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked destination: "+dest);
            if(info.Length==bytes.Length&&bytes.Length<=4194304&&File.ReadAllBytes(dest).SequenceEqual(bytes))return;
        }
        string tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(tmp,bytes);
            if(File.Exists(dest))File.Replace(tmp,dest,dest+"."+DateTime.UtcNow.Ticks+".bak");
            else File.Move(tmp,dest);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    sealed class Playlist {public Song[] tracks {get;set;}}
    sealed class Song {public string fileName {get;set;}}
    public static string[] ReadTracks(string target){
        var folder=Path.Combine(target,"music");
        if(!Directory.Exists(folder))return new string[0];
        var file=Path.Combine(target,"playlist.json");
        if(File.Exists(file))try{
            var manifest=new JavaScriptSerializer().Deserialize<Playlist>(File.ReadAllText(file));
            if(manifest?.tracks!=null)return manifest.tracks.Where(t=>!string.IsNullOrWhiteSpace(t?.fileName)&&t.fileName==Path.GetFileName(t.fileName)&&Audio(t.fileName)).Select(t=>Path.Combine(folder,t.fileName)).Where(File.Exists).ToArray();
        }catch{}
        return Directory.GetFiles(folder).Where(Audio).OrderBy(x=>x).ToArray();
    }
    public static bool Audio(string file)=>new[]{".mp3",".flac",".ogg",".wav",".m4a",".wma",".aac",".mp4"}.Contains(Path.GetExtension(file).ToLowerInvariant());
    public static Dictionary<string,string> ReadSettings(string file){
        var settings=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        if(File.Exists(file))foreach(var line in File.ReadLines(file)){
            int split=line.IndexOf('=');
            if(split<1)continue;
            var name=line.Substring(0,split).Trim();
            if(!settings.ContainsKey(name))settings.Add(name,line.Substring(split+1).Trim());
        }
        return settings;
    }
    public static string ReadKey(string file,string key,string fallback){
        if(File.Exists(file))foreach(var line in File.ReadLines(file)){
            var kv=line.Split(new[]{'='},2);if(kv.Length==2&&kv[0].Trim().Equals(key,StringComparison.OrdinalIgnoreCase))return kv[1].Trim();
        }
        return fallback;
    }
    static void Key(List<string> lines,string section,string key,string value){
        int i=lines.FindIndex(l=>l.Trim().Equals("["+section+"]",StringComparison.OrdinalIgnoreCase));
        if(i<0){lines.Add("["+section+"]");i=lines.Count-1;}
        for(++i;i<lines.Count&&!lines[i].TrimStart().StartsWith("[");i++){
            if(lines[i].Split('=')[0].Trim().Equals(key,StringComparison.OrdinalIgnoreCase)){lines[i]=key+"="+value;return;}
        }
        lines.Insert(i,key+"="+value);
    }
    static bool SameTrack(string a,string b){
        if(new FileInfo(a).Length!=new FileInfo(b).Length)return false;
        using(var hash=SHA256.Create())
        using(var first=File.OpenRead(a))
        using(var second=File.OpenRead(b))
            return hash.ComputeHash(first).SequenceEqual(hash.ComputeHash(second));
    }
    public static void Apply(string root,RadioInstallOptions options,string source,string[] files,string links){
        var port=Detect(root)??throw new IOException("Choose the installation folder containing your GTA VI port executable.");
        if(!new[]{"local","spotify","youtube"}.Contains(source))throw new InvalidDataException();
        if(string.IsNullOrWhiteSpace(options.StationName)||options.StationName.Any(char.IsControl))throw new IOException("Enter a station name.");
        var dir=ResolvePluginDirectory(root,port);
        var music=Path.Combine(dir,"music");
        var scripts=Path.Combine(root,"scripts");
        Guard(music);Guard(scripts);
        var tracks=files.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var track in tracks){
            if(!Audio(track)||!File.Exists(track))throw new IOException("Missing or unsupported track: "+Path.GetFileName(track));
            var dest=Path.Combine(music,Path.GetFileName(track));
            if(!names.Add(Path.GetFileName(track))||(File.Exists(dest)&&!dest.Equals(track,StringComparison.OrdinalIgnoreCase)&&!SameTrack(track,dest)))throw new IOException("Duplicate file name: "+Path.GetFileName(track));
        }
        Directory.CreateDirectory(music);Directory.CreateDirectory(scripts);
        foreach(var track in tracks){
            var dest=Path.Combine(music,Path.GetFileName(track));
            if(!File.Exists(dest))File.Copy(track,dest);
        }
        var path=Path.Combine(dir,"radio.ini");
        var lines=File.Exists(path)?File.ReadAllLines(path).ToList():Utf.GetString(Resource("radio.ini")).Replace("\r","").Split('\n').ToList();
        void Native(string key,string value){
            int i=lines.FindIndex(x=>x.Split('=')[0].Trim().Equals(key,StringComparison.OrdinalIgnoreCase));
            if(i<0)lines.Insert(0,key+"="+value);else lines[i]=key+"="+value;
        }
        Native("station_name",options.StationName);
        Native("custom_logo","logo.png");
        Native("shuffle",options.ShuffleOnStart?"1":"0");
        Native("remember_position",options.ResumeExactPosition?"1":"0");
        Native("level_songs",options.NormalizeVolume?"1":"0");
        Native("play_outside_car",options.PauseOnVehicleExit?"0":"1");
        Native("car_muffle",options.SpatialMuffling?"0.5":"0");
        Native("spotify_auto_car",source=="spotify"?"1":"0");
        Flag("SpatialMuffling",options.SpatialMuffling);
        Key(lines,"Station","Name",options.StationName);
        Key(lines,"Station","MusicFolder","music");Key(lines,"Station","LogoFile","logo.png");Key(lines,"Station","PlaylistManifest","playlist.json");
        void Flag(string key,bool on)=>Key(lines,"Playback",key,on?"1":"0");
        Flag("ShuffleOnStart",options.ShuffleOnStart);Flag("LoopPlaylist",options.LoopPlaylist);Flag("NormalizeVolume",options.NormalizeVolume);
        Flag("PauseOnVehicleExit",options.PauseOnVehicleExit);Flag("ResumeExactPosition",options.ResumeExactPosition);
        Key(lines,"Sources","DefaultSource",source);Key(lines,"Sources","SpotifyEnabled",source=="spotify"?"1":"0");
        Key(lines,"Sources","YouTubeFile","youtube.txt");
        if(lines.Any(l=>l.Trim().Equals("[Discord]",StringComparison.OrdinalIgnoreCase)))Key(lines,"Discord","Enabled","0");
        var manifest=new {
            stationName=options.StationName, logoFile="logo.png",pauseOnVehicleExit=options.PauseOnVehicleExit,
            resumeExactPosition=options.ResumeExactPosition,fadeDurationMs=options.FadeDurationMs,spatialMuffling=options.SpatialMuffling,
            tracks=tracks.Select((file,i)=>{
                var parts=Path.GetFileNameWithoutExtension(file).Split(new[]{" - "},2,StringSplitOptions.None);
                return new {index=i+1,fileName=Path.GetFileName(file),artist=parts.Length==2?parts[0]:"Unknown Artist",title=parts.Last(),durationSec=0};
            }).ToList()
        };
        Put(Path.Combine(dir,"logo.png"),Resource("Radio.png"));
        Put(Path.Combine(dir,"playlist.json"),Utf.GetBytes(new JavaScriptSerializer().Serialize(manifest)));
        Put(Path.Combine(dir,"youtube.txt"),Utf.GetBytes(links));
        var script=Utf.GetString(Resource("gta6_covenant_radio.lua")).Replace("stationName = \"Covenant\"", "stationName = "+new JavaScriptSerializer().Serialize(options.StationName))
            .Replace("spatialMuffling = true","spatialMuffling = "+(options.SpatialMuffling?"true":"false"))
            .Replace("pauseOnExit = true","pauseOnExit = "+(options.PauseOnVehicleExit?"true":"false"))
            .Replace("resumeExactPosition = true","resumeExactPosition = "+(options.ResumeExactPosition?"true":"false"));
        Put(Path.Combine(scripts,"gta6_covenant_radio.lua"),Utf.GetBytes(script));
        Put(path,Utf.GetBytes(string.Join(Environment.NewLine,lines).TrimEnd('\r','\n')+Environment.NewLine));
    }
}
}