using System;
using NAudio.CoreAudioApi;
using NAudio.Wave;
class Track {
 public WasapiCapture input;
 BufferedWaveProvider q;
 int channels;
 byte[] bytes;
 float[] samples;
 public static volatile float SystemGain=.74f;
 bool isMic;
 public Track(MMDevice dev,Engine owner){
  bool mic=dev.DataFlow==DataFlow.Capture;
  input=mic?new WasapiCapture(dev):new WasapiLoopbackCapture(dev);
  var f=input.WaveFormat;
  if(f.BitsPerSample!=32||f.Encoding!=WaveFormatEncoding.IeeeFloat)throw new Exception("Требуется Float32: "+dev.FriendlyName);
  channels=f.Channels;isMic=mic;
  bytes=new byte[f.SampleRate/50*f.BlockAlign];samples=new float[bytes.Length/4];
  q=new BufferedWaveProvider(f){BufferDuration=TimeSpan.FromSeconds(.6),DiscardOnBufferOverflow=true,ReadFully=true};
  input.DataAvailable+=(s,e)=>q.AddSamples(e.Buffer,0,e.BytesRecorded);
  input.RecordingStopped+=(s,e)=>{if(!owner.stopping)owner.error="Устройство отключено: "+dev.FriendlyName;};
 }
 public void Mix(float[] dest){
  if(q.BufferedBytes==0)return;
  q.Read(bytes,0,bytes.Length);
  Buffer.BlockCopy(bytes,0,samples,0,bytes.Length);
  MixBlock(samples,channels,isMic?1f:SystemGain,dest);
 }
 public static void MixBlock(float[] src,int c,float gain,float[] dst){
  int frames=src.Length/c;
  for(int n=0;n<960;n++){
   int a=n*frames/960,b=Math.Max(a+1,(n+1)*frames/960);
   float l=0,r=0;
   for(int k=a*c;k<b*c;k+=c){
    l+=src[k];r+=src[c==1?k:k+1];
    if(c>=6){float mid=.707f*src[k+2]+.25f*src[k+3];l+=mid+.55f*src[k+4];r+=mid+.55f*src[k+5];}
    if(c>=8){l+=.55f*src[k+6];r+=.55f*src[k+7];}
   }
   dst[n*2]+=l*gain/(b-a);dst[n*2+1]+=r*gain/(b-a);
  }
 }
}

