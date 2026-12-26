using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

static class HttpAudioChecks {
    [DllImport("libmp3lame-0.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr hip_decode_init();
    [DllImport("libmp3lame-0.dll",CallingConvention=CallingConvention.Cdecl)] static extern int hip_decode1(IntPtr decoder,byte[] data,UIntPtr length,[Out] short[] left,[Out] short[] right);
    [DllImport("libmp3lame-0.dll",CallingConvention=CallingConvention.Cdecl)] static extern int hip_decode_exit(IntPtr decoder);
    static double DecodeRms(byte[] mp3) {
        IntPtr decoder=hip_decode_init(); Check(decoder!=IntPtr.Zero,"MP3 decoder unavailable");
        try {
            var left=new short[1152]; var right=new short[1152]; double sum=0; int count=0;
            for(int n=0;n<32;n++) {
                int used=hip_decode1(decoder,n==0?mp3:new byte[0],n==0?(UIntPtr)mp3.Length:UIntPtr.Zero,left,right);
                Check(used>=0 && used<=1152,"Invalid decoded MP3 frame"); if(used==0) { if(n==0) continue; break; }
                for(int p=0;p<used;p++) { sum+=(double)left[p]*left[p]+(double)right[p]*right[p]; count+=2; }
            }
            Check(count>0,"MP3 contained no decoded samples"); return Math.Sqrt(sum/count)/32768;
        } finally { hip_decode_exit(decoder); }
    }
    static void Check(bool ok,string text) { if(!ok) throw new Exception(text); }
    static TcpClient Connect(int port,string method="GET",string path="/audio.mp3") {
        var client=new TcpClient(); client.Connect(IPAddress.Loopback,port); client.ReceiveTimeout=2500;
        byte[] request=Encoding.ASCII.GetBytes(method+" "+path+" HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n"); client.GetStream().Write(request,0,request.Length); return client;
    }
    static string Header(TcpClient client) {
        var header=new StringBuilder(); var stream=client.GetStream();
        while(header.Length<4096) {
            int b=stream.ReadByte(); Check(b>=0,"HTTP response ended early"); header.Append((char)b);
            if(header.Length>=4 && header.ToString(header.Length-4,4)=="\r\n\r\n") return header.ToString();
        }
        throw new Exception("HTTP response too large");
    }
    static byte[] ReadMp3(TcpClient client) {
        var bytes=new byte[576*8]; int used=0;
        while(used<bytes.Length) { int n=client.GetStream().Read(bytes,used,bytes.Length-used); Check(n>0,"MP3 stream ended"); used+=n; }
        bool valid=false;
        for(int n=0;n<bytes.Length-580;n++) {
            if(bytes[n]!=255 || (bytes[n+1]&254)!=250 || ((bytes[n+2]>>2)&3)!=1) continue;
            int rate=new[]{0,32,40,48,56,64,80,96,112,128,160,192,224,256,320,0}[bytes[n+2]>>4];
            int length=144000*rate/48000+((bytes[n+2]>>1)&1);
            if(rate==192 && (bytes[n+3]>>6)!=3 && n+length<bytes.Length && bytes[n+length]==255 && (bytes[n+length+1]&254)==250) { valid=true; break; }
        }
        Check(valid,"No consecutive MPEG1 Layer3 stereo 48k/192kbps frames"); return bytes;
    }
    [STAThread] static int Main(string[] args) {
        try { Run(args).GetAwaiter().GetResult(); return 0; } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static async Task Run(string[] args) {
        Video.Configure(args[0]); HttpAudioStream server=null; var mixer=new AudioMixOutput(); bool producing=true;
        mixer.StartStream(()=> { var stream=new HttpAudioStream(0); server=stream; return stream; });
        for(int n=0;n<100 && server==null;n++) { if(mixer.Error!=null) throw new Exception(mixer.Error); await Task.Delay(20); }
        Check(server!=null,"Stream startup timed out"); int port=server.Port;
        var producer=Task.Run(async delegate {
            long frame=0;
            while(producing) {
                var first=new float[1920]; var second=new float[1920];
                for(int n=0;n<960;n++,frame++) {
                    first[n]=(float)(.1*Math.Sin(2*Math.PI*1000*frame/48000)); first[960+n]=first[n];
                    second[n]=(float)(.05*Math.Sin(2*Math.PI*2000*frame/48000)); second[960+n]=second[n];
                }
                mixer.Push(0,first); mixer.Push(1,second); await Task.Delay(20);
            }
        });
        try {
            using(var first=Connect(port)) using(var second=Connect(port)) {
                Check(Header(first).Contains("200 OK"),"First listener rejected");
                Check(Header(second).Contains("audio/mpeg"),"MP3 MIME missing");
                var bytes=await Task.Run(()=>ReadMp3(first)); await Task.Run(()=>ReadMp3(second));
                double active=DecodeRms(bytes); Check(active>.005 && active<.2,"Encoded mix was silent or incorrectly scaled");
                File.WriteAllBytes(Path.Combine(args[0],"tests","bin","http-audio-check.mp3"),bytes);
                Check(server.Clients==2,"Listener count is wrong");
                using(var head=Connect(port,"HEAD")) Check(Header(head).Contains("200 OK"),"HEAD rejected");
                using(var notFound=Connect(port,"GET","/other")) Check(Header(notFound).Contains("404"),"Invalid path accepted");
                using(var invalid=Connect(port,"POST")) Check(Header(invalid).Contains("405"),"Unexpected method accepted");
                using(var range=Connect(port,"GET","/audio.mp3?cache=1")) { Check(Header(range).Contains("200 OK"),"Cache query rejected"); await Task.Run(()=>ReadMp3(range)); }
                producing=false; await producer; mixer.Clear(0); mixer.Clear(1); await Task.Delay(200);
                using(var silent=Connect(port)) {
                    Header(silent); var silence=await Task.Run(()=>ReadMp3(silent));
                    Check(DecodeRms(silence)<.001,"Disconnected sources retained audio in a new listener");
                }
                Console.WriteLine("PASS MP3 decode: active RMS="+active.ToString("F5")+", cleared sources decode to silence");
                await mixer.Stop();
            }
            using(var reopened=new HttpAudioStream(port)) Check(reopened.Port==port,"Port was not released");
            Console.WriteLine("PASS: loopback HTTP MP3, real two-source mix, live stereo frames, multiple listeners, HEAD/path/method/query checks, idle stream, stop and port release");
        } finally { producing=false; mixer.Stop().GetAwaiter().GetResult(); }
    }
}
