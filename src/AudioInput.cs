using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

interface IPreviewPlayback : IDisposable { void Push(float[] planar); }

// GStreamer queues are bounded so an unavailable/slow output cannot accumulate old audio.
sealed class GstPreviewPlayback : IPreviewPlayback {
    IntPtr pipeline,source,bus;
    public GstPreviewPlayback(string sink="wasapi2sink low-latency=true sync=false") {
        try {
            Native.gst_init(IntPtr.Zero,IntPtr.Zero); IntPtr error;
            pipeline=Native.gst_parse_launch("appsrc name=monitor is-live=true format=time do-timestamp=true max-buffers=4 max-bytes=0 max-time=0 leaky-type=downstream caps=\"audio/x-raw,format=F32LE,rate=48000,channels=2,layout=interleaved\" ! queue max-size-buffers=4 max-size-bytes=0 max-size-time=100000000 leaky=downstream ! audioconvert ! audioresample ! "+sink,out error);
            if(error!=IntPtr.Zero) { Native.g_error_free(error); throw new IOException("無法建立監聽播放器。"); }
            if(pipeline==IntPtr.Zero) throw new IOException("無法建立監聽播放器。");
            source=Native.gst_bin_get_by_name(pipeline,"monitor"); bus=Native.gst_element_get_bus(pipeline);
            if(source==IntPtr.Zero || Native.gst_element_set_state(pipeline,4)==0) throw new IOException("無法開啟電腦音效裝置。");
        } catch { Dispose(); throw; }
    }
    public void Push(float[] planar) {
        if(planar.Length==0 || planar.Length%2!=0 || planar.Length>9600) throw new ArgumentException("Invalid preview PCM");
        IntPtr message=Native.gst_bus_timed_pop_filtered(bus,0,2);
        if(message!=IntPtr.Zero) { Native.gst_mini_object_unref(message); throw new IOException("無法播放監聽聲音；請檢查電腦音效裝置，再重新勾選監聽。"); }
        var interleaved=new float[planar.Length]; int samples=planar.Length/2;
        for(int n=0;n<samples;n++) { interleaved[n*2]=planar[n]; interleaved[n*2+1]=planar[samples+n]; }
        var bytes=new byte[planar.Length*4]; Buffer.BlockCopy(interleaved,0,bytes,0,bytes.Length);
        IntPtr buffer=Native.gst_buffer_new_allocate(IntPtr.Zero,(UIntPtr)bytes.Length,IntPtr.Zero);
        if(buffer==IntPtr.Zero) throw new IOException("監聽緩衝區配置失敗。");
        Native.gst_buffer_fill(buffer,UIntPtr.Zero,bytes,(UIntPtr)bytes.Length);
        if(Native.gst_app_src_push_buffer(source,buffer)<0) throw new IOException("監聽播放器已停止。");
    }
    public void Dispose() {
        if(pipeline!=IntPtr.Zero) Native.gst_element_set_state(pipeline,1);
        if(source!=IntPtr.Zero) { Native.gst_object_unref(source); source=IntPtr.Zero; }
        if(bus!=IntPtr.Zero) { Native.gst_object_unref(bus); bus=IntPtr.Zero; }
        if(pipeline!=IntPtr.Zero) { Native.gst_object_unref(pipeline); pipeline=IntPtr.Zero; }
    }
}

sealed class PreviewAudio : IDisposable {
    readonly Func<IPreviewPlayback> factory;
    IPreviewPlayback player;
    bool enabled,failed;
    public string Error;
    public PreviewAudio(Func<IPreviewPlayback> factory=null) { this.factory=factory??(()=>new GstPreviewPlayback()); }
    public void SetEnabled(bool value) {
        if(enabled==value) return;
        enabled=value; Reset(); failed=false; Error=null;
    }
    public void Push(float[] samples) {
        if(!enabled || failed) return;
        try { if(player==null) player=factory(); player.Push(samples); }
        catch(Exception) { Reset(); failed=true; Error="無法播放監聽聲音；請檢查電腦音效裝置，再重新勾選監聽。"; }
    }
    public void Reset() { if(player!=null) { player.Dispose(); player=null; } }
    public void Dispose() { enabled=false; Reset(); }
}

// Each source supplies stereo S16LE at 48 kHz. Its gain/mute also feeds monitoring and the virtual microphone mix.
static class AudioPcm {
    public const int Rate=48000, Channels=2;
    public static float[] Planar(byte[] pcm,int count,int volume,bool muted) {
        if(count<4 || count>pcm.Length || count%4!=0 || volume<0 || volume>100) throw new ArgumentException("Invalid PCM format");
        int samples=count/4; var result=new float[samples*2];
        float gain=muted?0:volume/(100f*32768f);
        for(int n=0;n<samples;n++) for(int c=0;c<2;c++) {
            int p=n*4+c*2; short value=(short)(pcm[p]|pcm[p+1]<<8);
            result[c*samples+n]=value*gain;
        }
        return result;
    }
    public static async Task ReadExactly(System.IO.Stream stream,byte[] bytes,int count) {
        int used=0;
        while(used<count) { int n=await stream.ReadAsync(bytes,used,count-used); if(n==0) throw new EndOfStreamException(); used+=n; }
    }
    public static int PacketLength(byte[] header) {
        if(header==null || header.Length!=12) throw new IOException("Invalid scrcpy audio header");
        uint length=(uint)header[8]<<24|(uint)header[9]<<16|(uint)header[10]<<8|header[11];
        // scrcpy 5.0.1 raw audio packets contain at most 1024 stereo samples.
        if(header.Length!=12 || (header[0]&0xe0)!=0 || length==0 || length>4096 || length%4!=0) throw new IOException("Invalid scrcpy audio packet");
        return (int)length;
    }
}

sealed class AndroidAudio {
    readonly string root,serial;
    readonly Action<byte[],int> deliver;
    readonly Action<string> status;
    readonly AdbClient adb;
    readonly string remote="/data/local/tmp/sto-audio-"+Guid.NewGuid().ToString("N")+".jar";
    Process server;
    TcpClient socket;
    readonly object connectionLock=new object();
    Task reader;
    volatile bool stopping;
    int port;
    public AndroidAudio(string root,string serial,Action<byte[],int> deliver,Action<string> status) {
        AdbClient.ValidateSerial(serial); this.root=root; this.serial=serial; this.deliver=deliver; this.status=status; adb=new AdbClient(root);
    }
    public async Task Start(IntPtr job) {
        status("音訊連線中…");
        await adb.Run("-s "+serial+" push \""+Path.Combine(root,"vendor","scrcpy","scrcpy-server")+"\" "+remote,null,15000);
        string scid=(BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(),0)&0x7fffffff).ToString("x8");
        string response=await adb.Run("-s "+serial+" forward tcp:0 localabstract:scrcpy_"+scid,null,10000);
        if(!int.TryParse(response.Trim(),out port) || port<1 || port>65535) throw new IOException("無法建立 Android 音訊通道。");
        server=new Process { StartInfo=new ProcessStartInfo(Path.Combine(root,"vendor","scrcpy","adb.exe"),
            "-s "+serial+" shell CLASSPATH="+remote+" app_process / com.genymobile.scrcpy.Server 5.0.1 scid="+scid+
            " video=false audio=true control=false audio_codec=raw audio_source=output tunnel_forward=true send_device_meta=false send_dummy_byte=true send_stream_meta=true send_frame_meta=true cleanup=false") {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true } };
        server.OutputDataReceived+=delegate {}; server.ErrorDataReceived+=delegate {};
        server.Start(); server.BeginOutputReadLine(); server.BeginErrorReadLine();
        if(job!=IntPtr.Zero && !Native.AssignProcessToJobObject(job,server.Handle)) throw new IOException("無法管理 Android 音訊程序。");
        reader=Task.Run(async delegate {
            try {
                // ADB accepts TCP before the Android abstract socket exists; probe the dummy byte.
                for(int attempt=0;attempt<100 && !stopping;attempt++) {
                    var candidate=new TcpClient(); lock(connectionLock) { if(stopping) { candidate.Close(); return; } socket=candidate; }
                    try {
                        await candidate.ConnectAsync(IPAddress.Loopback,port);
                        candidate.ReceiveTimeout=500;
                        if(candidate.GetStream().ReadByte()==0) break;
                    } catch(IOException) {} catch(SocketException) {}
                    candidate.Close(); socket=null; await Task.Delay(100);
                }
                if(stopping) return;
                if(socket==null) throw new IOException("音訊通道未回應");
                var stream=socket.GetStream(); var codec=new byte[4]; await AudioPcm.ReadExactly(stream,codec,4);
                if(codec[0]!=0 || codec[1]!='r' || codec[2]!='a' || codec[3]!='w') throw new IOException("手機不支援音訊擷取");
                var header=new byte[12]; var pcm=new byte[4096];
                while(!stopping) {
                    await AudioPcm.ReadExactly(stream,header,12); int count=AudioPcm.PacketLength(header);
                    await AudioPcm.ReadExactly(stream,pcm,count);
                    if(!stopping) { deliver(pcm,count); status("音訊傳送中"); }
                }
            } catch(Exception) { if(!stopping) status("音訊中斷／不可用；需 Android 11+，請解鎖手機後重啟此路。"); }
        });
    }
    public async Task Stop() {
        lock(connectionLock) { stopping=true; if(socket!=null) socket.Close(); }
        if(server!=null) { try { if(!server.HasExited) server.Kill(); } catch(InvalidOperationException) {} server.Dispose(); server=null; }
        if(reader!=null) { await reader; reader=null; }
        try { if(port>0) await adb.Run("-s "+serial+" forward --remove tcp:"+port,null,3000); } catch(IOException) {}
        try { await adb.Run("-s "+serial+" shell rm -f "+remote,null,3000); } catch(IOException) {}
    }
}

// AirPlay already decodes audio with GStreamer; window sources use process-only loopback.
sealed class PipeAudio {
    public readonly string Name="ScreenToOmtAudio-"+Guid.NewGuid().ToString("N");
    readonly Action<byte[],int> deliver;
    readonly Action<string> status;
    readonly NamedPipeServerStream pipe;
    Task reader;
    volatile bool stopping;
    IntPtr pipeline;
    public PipeAudio(Action<byte[],int> deliver,Action<string> status) {
        this.deliver=deliver; this.status=status;
        pipe=new NamedPipeServerStream(Name,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,32768,0,SmartViewSession.CreatePipeSecurity());
    }
    public string Sink { get { return "audioconvert ! audioresample ! audio/x-raw,format=S16LE,rate=48000,channels=2,layout=interleaved ! queue max-size-time=100000000 max-size-buffers=0 max-size-bytes=0 leaky=downstream ! filesink location=//./pipe/"+Name+" buffer-mode=unbuffered sync=false"; } }
    public void Start() {
        reader=Task.Run(async delegate {
            while(!stopping) {
                try {
                    await Task.Factory.FromAsync(pipe.BeginWaitForConnection,pipe.EndWaitForConnection,null);
                    var pcm=new byte[1920];
                    while(!stopping) { await AudioPcm.ReadExactly(pipe,pcm,pcm.Length); if(!stopping) { deliver(pcm,pcm.Length); status("音訊傳送中"); } }
                } catch(Exception) { if(!stopping) status("等待來源聲音／重新連線"); }
                if(!stopping) { try { pipe.Disconnect(); } catch(InvalidOperationException) {} catch(IOException) {} await Task.Delay(50); }
            }
        });
    }
    public void CaptureProcess(uint pid) {
        // Never fall back to system loopback: that would mix other devices and FreeShow into this source.
        if(Environment.OSVersion.Version.Build<20348) throw new IOException("此 Windows 版本不支援獨立程式音訊；Android 請改用 scrcpy USB／網路。視窗音訊需 Windows 11。");
        Native.gst_init(IntPtr.Zero,IntPtr.Zero); IntPtr error;
        pipeline=Native.gst_parse_launch("wasapi2src loopback=true loopback-mode=include-process-tree loopback-target-pid="+pid+" low-latency=true ! "+Sink,out error);
        if(error!=IntPtr.Zero) { Native.g_error_free(error); throw new IOException("無法建立此程式的音訊擷取。"); }
        if(pipeline==IntPtr.Zero || Native.gst_element_set_state(pipeline,4)==0) throw new IOException("無法啟動此程式的音訊擷取。");
    }
    public async Task Stop() {
        stopping=true; pipe.Dispose();
        if(pipeline!=IntPtr.Zero) { Native.gst_element_set_state(pipeline,1); Native.gst_object_unref(pipeline); pipeline=IntPtr.Zero; }
        if(reader!=null) { await reader; reader=null; }
    }
}
