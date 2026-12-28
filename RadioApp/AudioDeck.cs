using System;
using NAudio.Wave;
using NAudio.Dsp;
namespace Covenant {
 internal sealed class AudioDeck:IDisposable,ISampleProvider {
  AudioFileReader file;
  WaveOutEvent output;
  volatile BiQuadFilter[][] filters;
  volatile float volume;
  public WaveFormat WaveFormat=>file.WaveFormat;
  public double Duration=>file.TotalTime.TotalSeconds;
  public double Position{get=>file.CurrentTime.TotalSeconds;set=>file.CurrentTime=TimeSpan.FromSeconds(Math.Max(0,Math.Min(Duration,value)));}
  public bool Ended=>output.PlaybackState==PlaybackState.Stopped;
  public double Gain{set=>volume=(float)Math.Max(0,Math.Min(1,value));}
  public AudioDeck(string path){
   try{
    file=new AudioFileReader(path);
    output=new WaveOutEvent{DesiredLatency=140};
    output.Init(new NAudio.Wave.SampleProviders.SampleToWaveProvider16(this));
   }catch{Dispose();throw;}
  }
  public void Tune(double bass,double mid,double high){
   if(bass==0&&mid==0&&high==0){filters=null;return;}
   var channels=new BiQuadFilter[WaveFormat.Channels][];
   int rate=WaveFormat.SampleRate;
   for(int i=0;i<channels.Length;i++)
    channels[i]=new[]{BiQuadFilter.PeakingEQ(rate,110,.75f,(float)bass),BiQuadFilter.PeakingEQ(rate,1200,.8f,(float)mid),BiQuadFilter.PeakingEQ(rate,Math.Min(rate*.4f,7500),.75f,(float)high)};
   filters=channels;
  }
  public int Read(float[] samples,int offset,int count){
   var n=file.Read(samples,offset,count);
   var bands=filters;float gain=volume;
   for(int i=0;i<n;i++){
    float v=samples[offset+i];
    if(bands!=null)foreach(var filter in bands[i%bands.Length])v=filter.Transform(v);
    samples[offset+i]=Math.Min(1,Math.Max(-1,v*gain));
   }
   return n;
  }
  public void Play()=>output.Play();
  public void Pause()=>output.Pause();
  public void Dispose(){output?.Stop();output?.Dispose();file?.Dispose();}
 }
}