using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Covenant {
    internal sealed class UpdatePackage {
        internal Version Version;
        internal string Url, Digest, Notes;
        internal int Size;
        internal bool Glass;
        internal bool Matches(byte[] bytes) {
            if(bytes.Length != Size) return false;
            using(var hash=SHA256.Create())
                return string.Equals(BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-",""),Digest,StringComparison.OrdinalIgnoreCase);
        }
        internal async Task<byte[]> Download(IProgress<int> progress) {
            using(var client=UpdatesFeed.Client())
            using(var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3)))
            using(var response=await client.GetAsync(Url,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false)) {
                response.EnsureSuccessStatusCode();
                var uri=response.RequestMessage.RequestUri;
                if(uri.Scheme!="https" || !(uri.Host=="github.com" || uri.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("Unexpected download host.");
                var bytes=new byte[Size];
                using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using(timeout.Token.Register(()=>input.Dispose())) {
                    int count=0;
                    while(count<Size) {
                        int n=await input.ReadAsync(bytes,count,Math.Min(65536,Size-count),timeout.Token).ConfigureAwait(false);
                        if(n==0) throw new IOException("Download interrupted. Please retry.");
                        count+=n;
                        progress?.Report(Math.Min(99,(int)(count*100L/Size)));
                    }
                    if(input.ReadByte()!=-1 || !Matches(bytes)) throw new IOException("Download failed verification. Nothing was installed.");
                }
                progress?.Report(100);
                return bytes;
            }
        }
    }
    internal sealed class UpdatesFeed {
        const string Repository="mladikipe/Covenant-GTA6Radio";
        internal static readonly Version Current=Version.Parse(typeof(UpdatesFeed).Assembly.GetName().Version.ToString(3));
        internal UpdatePackage Radio, Glass;
        public sealed class Item {
            public string tag_name{get;set;}
            public string body{get;set;}
            public bool draft{get;set;}
            public bool prerelease{get;set;}
            public Asset[] assets{get;set;}
        }
        public sealed class Asset {
            public string name{get;set;}
            public string digest{get;set;}
            public string browser_download_url{get;set;}
            public int size{get;set;}
        }
        internal static HttpClient Client() {
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
            var http=new HttpClient{Timeout=TimeSpan.FromSeconds(25),MaxResponseContentBufferSize=4194304};
            http.DefaultRequestHeaders.UserAgent.ParseAdd("CovenantRadio/"+Current);
            return http;
        }
        internal static async Task<UpdatesFeed> Check() {
            using(var http=Client()) {
                var json=await http.GetStringAsync("https://api.github.com/repos/"+Repository+"/releases?per_page=50").ConfigureAwait(false);
                return Parse(json);
            }
        }
        internal static UpdatesFeed Parse(string json) {
            var feed=new UpdatesFeed();
            foreach(var item in new JavaScriptSerializer{MaxJsonLength=4194304}.Deserialize<Item[]>(json)) {
                if(item==null || item.draft || item.prerelease || item.assets==null)continue;
                var tag=Regex.Match(item.tag_name??"",@"^(radio|glass)-v(\d+\.\d+\.\d+)$");
                if(!tag.Success || !Version.TryParse(tag.Groups[2].Value,out var version)) continue;
                bool radio=tag.Groups[1].Value=="radio";
                string body=item.body??"";
                var marker=Regex.Match(body,@"(?m)^Glass version: (\d+\.\d+\.\d+)\r?$");
                var notes=marker.Success?body.Remove(marker.Index,marker.Length).Trim():body.Trim();
                if(notes.Length>2400)notes=notes.Substring(0,2400)+"...";
                foreach(var asset in item.assets) {
                    if(asset==null)continue;
                    bool glass=asset.name=="gta6-custom-radio.asi";
                    if(!glass && (!radio || asset.name!="CovenantRadioSetup.exe"))continue;
                    var v=version;
                    if(glass && radio && !Version.TryParse(marker.Groups[1].Value,out v))continue;
                    if(asset.size<1 || asset.size>(glass?4194304:67108864) ||
                       !Regex.IsMatch(asset.digest??"",@"^sha256:[0-9a-fA-F]{64}$") ||
                       asset.browser_download_url!="https://github.com/"+Repository+"/releases/download/"+item.tag_name+"/"+asset.name)continue;
                    var package=new UpdatePackage{Version=v,Glass=glass,Url=asset.browser_download_url,
                        Digest=asset.digest.Substring(7),Size=asset.size,Notes=notes};
                    if(glass) {
                        if(feed.Glass==null||v>feed.Glass.Version)feed.Glass=package;
                    } else if(feed.Radio==null||v>feed.Radio.Version)feed.Radio=package;
                }
            }
            if(feed.Radio==null)throw new IOException("No verified desktop release available.");
            return feed;
        }
    }
}
