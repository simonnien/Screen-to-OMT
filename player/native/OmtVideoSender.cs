using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Diagnostics;

[StructLayout(LayoutKind.Sequential)]
struct OmtFrame {
    public int Type; public long Timestamp; public int Codec,Width,Height,Stride,Flags,FrameRateN,FrameRateD;
    public float AspectRatio; public int ColorSpace,SampleRate,Channels,SamplesPerChannel;
    public IntPtr Data; public int DataLength; public IntPtr CompressedData; public int CompressedLength;
    public IntPtr Metadata; public int MetadataLength;
}
static class OmtVideoSender {
    [DllImport("kernel32",CharSet=CharSet.Unicode)] static extern bool SetDllDirectory(string path);
    [DllImport("libomt",EntryPoint="omt_send_create",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr Create(byte[] name,int quality);
    [DllImport("libomt",CallingConvention=CallingConvention.Cdecl)] static extern int omt_send(IntPtr sender,ref OmtFrame frame);
    [DllImport("libomt",CallingConvention=CallingConvention.Cdecl)] static extern void omt_send_destroy(IntPtr sender);
    static readonly object gate=new object();
    static readonly Stopwatch clock=Stopwatch.StartNew();
    static volatile bool running;
    static double last=-100;
    static IntPtr sender;
    static byte[] black,latest;
    static int width,height,fps;
    static bool Read(Stream stream,byte[] bytes) {
        int used=0; while(used<bytes.Length) { int n=stream.Read(bytes,used,bytes.Length-used); if(n==0) return false; used+=n; } return true;
    }
    static void Send(byte[] bytes) {
        var pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
        try {
            var frame=new OmtFrame {Type=2,Timestamp=(long)(clock.Elapsed.TotalSeconds*10000000),Codec=0x41524742,
                Width=width,Height=height,Stride=width*4,FrameRateN=fps,FrameRateD=1,AspectRatio=(float)width/height,ColorSpace=709,Data=pin.AddrOfPinnedObject(),DataLength=bytes.Length};
            omt_send(sender,ref frame);
        } finally { pin.Free(); }
    }
    static int Main(string[] args) {
        Thread heartbeat=null;
        try {
            if(args.Length!=4 || args[0].Length<1 || args[0].Length>40) throw new ArgumentException("Invalid sender settings");
            width=int.Parse(args[1]); height=int.Parse(args[2]); fps=int.Parse(args[3]);
            if(!((width==1920 && height==540)||(width==2560 && height==720)||(width==3840 && height==1080)) || (fps!=30 && fps!=60)) throw new ArgumentException("Unsupported format");
            if(Marshal.SizeOf(typeof(OmtFrame))!=112) throw new Exception("Invalid OMT ABI");
            SetDllDirectory(AppDomain.CurrentDomain.BaseDirectory);
            sender=Create(Encoding.UTF8.GetBytes(args[0]+"\0"),0); if(sender==IntPtr.Zero) throw new Exception("Could not create OMT sender");
            black=new byte[width*height*4]; for(int i=3;i<black.Length;i+=4) black[i]=255;
            running=true;
            heartbeat=new Thread(delegate() { while(running) { lock(gate) if(running && clock.Elapsed.TotalSeconds-last>.25) Send(latest??black); Thread.Sleep(100); } });
            heartbeat.IsBackground=true; heartbeat.Start();
            Console.Error.WriteLine("READY");
            var buffer=new byte[black.Length]; var header=new byte[8];
            using(var input=Console.OpenStandardInput()) {
                while(Read(input,header)) {
                    if(BitConverter.ToInt32(header,0)!=width || BitConverter.ToInt32(header,4)!=height || !Read(input,buffer)) break;
                    lock(gate) { Send(buffer); var old=latest; latest=buffer; buffer=old??new byte[black.Length]; last=clock.Elapsed.TotalSeconds; }
                }
            }
            return 0;
        } catch(Exception) { Console.Error.WriteLine("OMT source could not start or input ended."); return 1; }
        finally {
            running=false; if(heartbeat!=null) heartbeat.Join();
            if(sender!=IntPtr.Zero) {
                if(black!=null) for(int n=0;n<6;n++) { lock(gate) Send(black); Thread.Sleep(40); }
                omt_send_destroy(sender);
            }
        }
    }
}
