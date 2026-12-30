using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;

namespace Covenant {
 sealed class Passenger : IDisposable {
  readonly TcpListener listener;
  readonly string key,origin;
  readonly Func<string,string> action;
  readonly SemaphoreSlim clients=new SemaphoreSlim(6);
  volatile bool closed;
  public string Link=>origin+"/#"+key;
  public static IPAddress[] Addresses()=>NetworkInterface.GetAllNetworkInterfaces()
   .Where(n=>n.OperationalStatus==OperationalStatus.Up&&(n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211||n.NetworkInterfaceType==NetworkInterfaceType.Ethernet))
   .OrderByDescending(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)
   .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(a=>a.Address)
   .Where(a=>{var b=a.GetAddressBytes();return b.Length==4&&(b[0]==10||b[0]==192&&b[1]==168||b[0]==172&&b[1]>=16&&b[1]<=31);}).Distinct().ToArray();
  public Passenger(IPAddress address,Func<string,string> control){
   var bytes=new byte[24];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
   key=BitConverter.ToString(bytes).Replace("-","");
   action=control;
   listener=new TcpListener(address,0);listener.Start(8);
   origin="http://"+listener.LocalEndpoint;
   _=Listen();
  }
  public void Dispose(){closed=true;listener.Stop();}
  async Task Listen(){
   while(!closed){
    try{
     var c=await listener.AcceptTcpClientAsync().ConfigureAwait(false);
     if(!clients.Wait(0)){c.Dispose();continue;}
     _=Task.Run(()=>{try{using(c)Serve(c);}catch(Exception){}finally{clients.Release();}});
    }catch(ObjectDisposedException){return;}catch(SocketException){if(closed)return;await Task.Delay(300).ConfigureAwait(false);}
   }
  }
  void Serve(TcpClient c){
   c.ReceiveTimeout=c.SendTimeout=3000;
   using(var stream=c.GetStream()){
    var buffer=new byte[8192];int n=0;var until=DateTime.UtcNow.AddSeconds(4);
    while(n<buffer.Length&&DateTime.UtcNow<until){
     int b=stream.ReadByte();if(b<0)return;buffer[n++]=(byte)b;
     if(n>=4&&buffer[n-4]==13&&buffer[n-3]==10&&buffer[n-2]==13&&buffer[n-1]==10)break;
    }
    if(n>=buffer.Length||DateTime.UtcNow>=until||closed)return;
    var lines=Encoding.ASCII.GetString(buffer,0,n).Split(new[]{"\r\n"},StringSplitOptions.None);
    string Get(string name)=>lines.FirstOrDefault(x=>x.StartsWith(name+":",StringComparison.OrdinalIgnoreCase))?.Substring(name.Length+1).Trim();
    var req=lines[0].Split(' ');
    if(req.Length!=3||"http://"+Get("Host")!=origin)return;
    void Reply(string code,string mime,byte[] data){
     var header=Encoding.ASCII.GetBytes("HTTP/1.1 "+code+"\r\nConnection: close\r\nContent-Type: "+mime+"; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'none'; frame-ancestors 'none'; connect-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self' data:\r\nContent-Length: "+data.Length+"\r\n\r\n");
     stream.Write(header,0,header.Length);stream.Write(data,0,data.Length);
    }
    if(req[0]=="GET"&&req[1]=="/"){Reply("200 OK","text/html",Shell.Asset("remote.html"));return;}
    if(req[0]!="POST"||Get("Origin")!=origin||Get("Authorization")!="Bearer "+key||closed){
      Reply("403 Forbidden","text/plain",new byte[0]);return;
    }
    var command=req[1].TrimStart('/');
    if(!System.Text.RegularExpressions.Regex.IsMatch(command,@"^(status|toggle|next|prev|stop|volume/[0-9]{1,3}|seek/[0-9]{1,7}|song/[0-9]{1,5})$")){
     Reply("400 Bad Request","text/plain",new byte[0]);return;
    }
    Reply("200 OK","application/json",Encoding.UTF8.GetBytes(action(command)));
   }
  }
 }
 public partial class Shell {
  Passenger remote;
  internal static byte[] Asset(string name)=>Bytes(name);
  void DisconnectRemote(){remote?.Dispose();remote=null;}
  static void CheckRemote(){
   using(var test=new Passenger(IPAddress.Loopback,command=>command=="status"?"OK":"unexpected")){
    var uri=new Uri(test.Link);
    if(PairingImage(test.Link).Source==null)throw new IOException("QR image missing");
    var origin=uri.GetLeftPart(UriPartial.Authority);
    using(var client=new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler{UseProxy=false})){
     client.Timeout=TimeSpan.FromSeconds(5);
     if(!client.GetStringAsync(origin+"/").GetAwaiter().GetResult().Contains("Passenger"))throw new IOException("No remote page");
     client.DefaultRequestHeaders.Add("Origin",origin);
     using(var bad=client.PostAsync(origin+"/status",null).GetAwaiter().GetResult()){
      if((int)bad.StatusCode!=403)throw new IOException("Pairing was not required");
     }
     client.DefaultRequestHeaders.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",uri.Fragment.Substring(1));
     using(var ok=client.PostAsync(origin+"/status",null).GetAwaiter().GetResult()){
      if(ok.Content.ReadAsStringAsync().GetAwaiter().GetResult()!="OK")throw new IOException("Remote command failed");
     }
    }
   }
  }
  static Image PairingImage(string link){
   using(var generator=new QRCodeGenerator())
   using(var matrix=generator.CreateQrCode(link,QRCodeGenerator.ECCLevel.M))
   using(var png=new PngByteQRCode(matrix))
   using(var stream=new MemoryStream(png.GetGraphic(6))){
    var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.StreamSource=stream;img.EndInit();
    var qr=new Image{Source=img,Width=230,Height=230};RenderOptions.SetBitmapScalingMode(qr,BitmapScalingMode.NearestNeighbor);return qr;
   }
  }
 }
}