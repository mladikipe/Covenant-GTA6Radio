using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Covenant;
class Check {
 static void Main(string[] args){
 var root=Path.GetFullPath("mock-"+Guid.NewGuid().ToString("N"));
 var dir=Path.Combine(root,"plugins","gta6-custom-radio");
 Directory.CreateDirectory(dir);
 foreach(var file in new[]{"victory.exe","xinput1_4.dll","vise_core.dll","ViceHook.dll","plugins/vise-luau.asi","plugins/gta6-custom-radio.asi","plugins/gta6-custom-radio/radio.ini"})File.WriteAllText(Path.Combine(root,file),"original");
 var target=Path.Combine(root,"plugins","gta6-custom-radio.asi");
 var digest=new string('a',64);
 string entry="{\"tag_name\":\"radio-v9.0.0\",\"assets\":[{\"name\":\"CovenantRadioSetup.exe\",\"size\":123,\"digest\":\"sha256:"+digest+"\",\"browser_download_url\":\"https://github.com/mladikipe/Covenant-GTA6Radio/releases/download/radio-v9.0.0/CovenantRadioSetup.exe\"}]}";
 var good=entry.Replace("9.0.0","2.0.0");
 var json="["+entry.Replace("github.com","elsewhere.invalid")+","+entry.Replace(digest,"missing")+","+entry.Replace("\"assets\"","\"prerelease\":true,\"assets\"")+","+good+"]";
 var feed=UpdatesFeed.Parse(json);
 if(feed.Radio.Version!=new Version(2,0,0)||feed.Radio.Matches(new byte[123])||feed.Radio.Matches(new byte[122]))throw new Exception("Invalid feed accepted");
 Console.WriteLine("PASS: foreign hosts, missing digests, prereleases, corruption and truncation rejected");
 if(args.Contains("fresh")){
   var fresh=Directory.CreateDirectory(Path.Combine(root,"v3.4.1")).FullName;
   File.WriteAllText(Path.Combine(fresh,"victory.exe"),"fixture");
   RadioInstaller.InstallStation(fresh,Console.WriteLine).GetAwaiter().GetResult();
   if(!RadioInstaller.Ready(fresh)||!RadioInstaller.BundledGlass(fresh))throw new Exception("Fresh install failed");
   Console.WriteLine("PASS fresh packages in fixture");return;
 }
 if(args.Length==0){
   foreach(var port in RadioInstaller.Ports){
     var build=Directory.CreateDirectory(Path.Combine(root,port.Executables[0]+"-folder")).FullName;
     File.WriteAllText(Path.Combine(build,port.Executables[0]),"dummy");
     if(RadioInstaller.Detect(build)!=port)throw new Exception("Detection failed "+port.Name);
   }
   Console.WriteLine("PASS all "+RadioInstaller.Ports.Length+" profiles");

   File.WriteAllText(Path.Combine(dir,"Soloist.Native.exe"),"fixture");
   var native=Directory.CreateDirectory(Path.Combine(root,"native")).FullName;
   File.WriteAllText(Path.Combine(native,"victory-amd.exe"),"fixture");
   if(RadioInstaller.PortRoot(native)!=root)throw new Exception("Port root mismatch");
   if(RadioInstaller.BundledGlass(root))throw new Exception("False Glass detection");
   RadioInstaller.InstallStation(root,Console.WriteLine).GetAwaiter().GetResult();
   RadioInstaller.InstallStation(root,Console.WriteLine).GetAwaiter().GetResult();
   if(!RadioInstaller.BundledGlass(root)||RadioInstaller.GlassVersion(root)!=new Version(0,12,65)||
      File.ReadAllText(Directory.GetFiles(Path.Combine(root,"plugins"),"*.bak").Single())!="original"||
      File.ReadAllText(Path.Combine(dir,"radio.ini"))!="original")throw new Exception("Local upgrade failed");
   File.WriteAllText(Path.Combine(dir,"radio.log"),"custom-radio: session started\nCovenant Glass 0.12.65 loaded");
   if(!RadioInstaller.GlassStatus(root).Contains("loaded in last"))throw new Exception("Session log not recognized");
   File.AppendAllText(Path.Combine(dir,"radio.log"),"\ncustom-radio: session started");
   if(RadioInstaller.GlassStatus(root).Contains("loaded in last"))throw new Exception("Stale log accepted");
   Console.WriteLine("PASS: offline Glass 0.12.65, existing settings, original backup, repeat install");
   return;
 }
 feed=UpdatesFeed.Check().GetAwaiter().GetResult();
 if(feed.Radio.Version!=UpdatesFeed.Current||feed.Glass==null)throw new Exception("Release unavailable");
 var setup=feed.Radio.Download(null).GetAwaiter().GetResult();
 File.WriteAllBytes("release.exe",setup);
 if(AssemblyName.GetAssemblyName("release.exe").Version.ToString(3)!=UpdatesFeed.Current.ToString())throw new Exception("Installer version mismatch");
 if(!RadioInstaller.InstallGlassAsync(root,feed.Glass,null).GetAwaiter().GetResult())throw new Exception("Glass skipped");
 if(RadioInstaller.InstallGlassAsync(root,feed.Glass,null).GetAwaiter().GetResult()||!feed.Glass.Matches(File.ReadAllBytes(target))||File.ReadAllText(Directory.GetFiles(Path.Combine(root,"plugins"),"*.bak").Single())!="original"||File.ReadAllText(Path.Combine(dir,"radio.ini"))!="original")throw new Exception("Verification failed");
 Console.WriteLine("PASS: public Radio "+feed.Radio.Version+", Glass "+feed.Glass.Version+", backup, preferences and reinstall guard");
 }
}