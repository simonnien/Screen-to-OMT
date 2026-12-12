using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
[StructLayout(LayoutKind.Sequential)]
struct ProbeFrame {
 public int Type; public long Timestamp; public int Codec,Width,Height,Stride,Flags,FrameRateN,FrameRateD;
 public float AspectRatio; public int ColorSpace,SampleRate,Channels,SamplesPerChannel;
 public IntPtr Data; public int DataLength; public IntPtr CompressedData; public int CompressedLength;
 public IntPtr Metadata; public int MetadataLength;
}
static class OmtReceiveProbe {
 [DllImport("kernel32",CharSet=CharSet.Unicode)] static extern bool SetDllDirectory(string path);
 [DllImport("libomt",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr omt_discovery_getaddresses(out int count);
 [DllImport("libomt",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr omt_receive_create(byte[] address,int types,int format,int flags);
 [DllImport("libomt",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr omt_receive(IntPtr receiver,int types,int timeout);
 [DllImport("libomt",CallingConvention=CallingConvention.Cdecl)] static extern void omt_receive_destroy(IntPtr receiver);
 static string Utf8(IntPtr p) { int n=0; while(Marshal.ReadByte(p,n)!=0 && n<2048)n++;byte[] b=new byte[n];Marshal.Copy(p,b,0,n);return Encoding.UTF8.GetString(b); }
 static int Main() {
  IntPtr rx=IntPtr.Zero;
  try {
   SetDllDirectory(AppDomain.CurrentDomain.BaseDirectory);var clock=Stopwatch.StartNew();string address=null;
   while(clock.Elapsed.TotalSeconds<6 && address==null){int count;IntPtr list=omt_discovery_getaddresses(out count);for(int i=0;i<count;i++){string s=Utf8(Marshal.ReadIntPtr(list,i*IntPtr.Size));if(s.EndsWith(" (OMT isolated QA)",StringComparison.Ordinal))address=s;}Thread.Sleep(50);}
   if(address==null)throw new Exception("QA source not discovered");
   rx=omt_receive_create(Encoding.UTF8.GetBytes(address+"\0"),2,2,0);if(rx==IntPtr.Zero)throw new Exception("Receiver creation failed");
   int frames=0;double maximumMean=0;
   while(clock.Elapsed.TotalSeconds<12 && frames<8){IntPtr p=omt_receive(rx,2,100);if(p==IntPtr.Zero)continue;var f=(ProbeFrame)Marshal.PtrToStructure(p,typeof(ProbeFrame));
    if(f.Width!=1920||f.Height!=540||f.Codec!=0x41524742)throw new Exception("Unexpected received format");
    byte[] b=new byte[f.DataLength];Marshal.Copy(f.Data,b,0,b.Length);long error=0,lit=0;int half=f.Width/2;
    for(int y=0;y<f.Height;y++)for(int x=0;x<half;x++){int l=y*f.Stride+x*4,r=l+half*4;for(int c=0;c<3;c++)error+=Math.Abs((int)b[l+c]-b[r+c]);if(b[l]+b[l+1]+b[l+2]>40)lit++;}
    if(lit<1000)continue;double mean=(double)error/(half*f.Height*3);maximumMean=Math.Max(maximumMean,mean);if(mean>3)throw new Exception("Mirrored received pixels differ");frames++;
   }
   if(frames<8)throw new Exception("Not enough nonblack OMT frames");Console.WriteLine("PASS OMT receive: frames="+frames+" size=1920x540 maxLeftRightMeanError="+maximumMean.ToString("F3"));return 0;
  } catch(Exception error){Console.Error.WriteLine(error.Message);return 1;} finally{if(rx!=IntPtr.Zero)omt_receive_destroy(rx);}
 }
}
