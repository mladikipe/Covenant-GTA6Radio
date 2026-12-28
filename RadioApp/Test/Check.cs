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
 if(args.Length==0)return;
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