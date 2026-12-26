using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Net;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

static class Video {
    public const int Width=1280, Height=720, Fps=60, Bytes=Width*Height*2;
    public static readonly Stopwatch Clock=Stopwatch.StartNew();
    public static byte[] Black(int width,int height=Height) {
        var data=new byte[width*height*2];
        for(int i=0;i<data.Length;i+=2) { data[i]=128; data[i+1]=16; }
        return data;
    }
    public static Frame Frame(byte[] data,IntPtr pointer,int width) {
        return new Frame { Type=2, Timestamp=(long)(Clock.Elapsed.TotalSeconds*10000000), Codec=0x59565955,
            Width=width, Height=Height, Stride=width*2, FrameRateN=Fps, FrameRateD=1,
            AspectRatio=(float)width/Height, ColorSpace=709, Data=pointer, DataLength=data.Length };
    }
    public static void Configure(string root) {
        var gst=Path.Combine(root,"vendor","uxplay");
        Native.SetDllDirectory(gst);
        Environment.SetEnvironmentVariable("PATH",Path.Combine(root,"vendor","omt","Libraries","Winx64")+";"+gst+";"+Environment.GetEnvironmentVariable("PATH"));
        Environment.SetEnvironmentVariable("GST_PLUGIN_PATH_1_0",Path.Combine(gst,"lib","gstreamer-1.0"));
        Environment.SetEnvironmentVariable("GST_PLUGIN_SYSTEM_PATH_1_0",Path.Combine(gst,"lib","gstreamer-1.0"));
        Directory.CreateDirectory(Path.Combine(root,"state"));
        Environment.SetEnvironmentVariable("GST_REGISTRY",Path.Combine(root,"state","gst-registry.bin"));
    }
}

static class AirPlayPorts {
    public static int Select(int index,Func<int,bool> available=null) {
        if(index<0 || index>3) throw new ArgumentOutOfRangeException("index");
        if(available==null) available=CanBind;
        for(int attempt=0;attempt<100;attempt++) {
            int candidate=attempt==0?7800+index*10:17800+index*10+(attempt-1)*100;
            if(available(candidate)) return candidate;
        }
        throw new IOException("找不到可用的 AirPlay 連接埠，請停止其他接收器後再試。");
    }
    internal static bool CanBind(int first) {
        if(first<1024 || first>65533) return false;
        var sockets=new List<Socket>();
        try {
            for(int port=first;port<first+3;port++) foreach(var type in new[]{SocketType.Stream,SocketType.Dgram}) {
                var socket=new Socket(AddressFamily.InterNetwork,type,type==SocketType.Stream?ProtocolType.Tcp:ProtocolType.Udp);
                sockets.Add(socket); socket.ExclusiveAddressUse=true; socket.Bind(new IPEndPoint(IPAddress.Any,port));
            }
            return true;
        } catch(SocketException) { return false; }
        finally { foreach(var socket in sockets) socket.Dispose(); }
    }
}

// Local-only transports carry dimensions with every format change. Never infer
// source geometry from black pixels: a black slide is valid image content.
sealed class SourceFrames {
    readonly Stream stream;
    readonly int limit;
    readonly bool gdp;
    int width,height;
    public SourceFrames(Stream input,int maximumEdge,bool useGdp) { stream=input; limit=maximumEdge; gdp=useGdp; }
    internal static bool ReadAll(Stream input,byte[] buffer) {
        int used=0;
        while(used<buffer.Length) {
            int n=input.Read(buffer,used,buffer.Length-used);
            if(n==0) { if(used!=0) throw new EndOfStreamException("Incomplete video packet"); return false; }
            used+=n;
        }
        return true;
    }
    void CheckSize(int w,int h) {
        if(w<2 || h<2 || w>limit || h>limit || (w&1)!=0) throw new InvalidDataException("Invalid video dimensions");
    }
    static int Big(byte[] b,int offset,int count) {
        long value=0; for(int i=0;i<count;i++) value=(value<<8)|b[offset+i];
        if(value>int.MaxValue) throw new InvalidDataException("Video packet too large");
        return (int)value;
    }
    static int CapsInt(string caps,string key) {
        var match=Regex.Match(caps,@"(?:^|,\s*)"+key+@"=\(int\)([0-9]+)(?:,|$)");
        int value;
        if(!match.Success || !int.TryParse(match.Groups[1].Value,out value)) throw new InvalidDataException("Missing video "+key);
        return value;
    }
    public bool Read(ref byte[] data,out int w,out int h) {
        w=width; h=height;
        if(!gdp) {
            var header=new byte[16]; if(!ReadAll(stream,header)) return false;
            if(Encoding.ASCII.GetString(header,0,4)!="STO1") throw new InvalidDataException("Unknown video protocol");
            w=BitConverter.ToInt32(header,4); h=BitConverter.ToInt32(header,8); CheckSize(w,h);
            if(BitConverter.ToInt32(header,12)!=w*h*2) throw new InvalidDataException("Invalid video length");
            if(data==null || data.Length!=w*h*2) data=new byte[w*h*2];
            if(!ReadAll(stream,data)) throw new EndOfStreamException("Missing video payload");
            return true;
        }
        var packet=new byte[62];
        while(ReadAll(stream,packet)) {
            // gdppay is configured without CRC. Reject unexpected versions or
            // flags instead of interpreting arbitrary bytes as dimensions.
            if(packet[0]!=1 || packet[1]!=0 || packet[2]!=0) throw new InvalidDataException("Unsupported GDP header");
            int type=Big(packet,4,2),length=Big(packet,6,4);
            if(type==1) {
                CheckSize(width,height); w=width; h=height;
                int stride=(w*2+3)&~3;
                if(length!=stride*h) throw new InvalidDataException("Invalid GDP video length");
                if(data==null || data.Length!=w*h*2) data=new byte[w*h*2];
                if(stride==w*2) {
                    if(!ReadAll(stream,data)) throw new EndOfStreamException("Missing GDP frame");
                } else {
                    var row=new byte[stride];
                    for(int y=0;y<h;y++) {
                        if(!ReadAll(stream,row)) throw new EndOfStreamException("Incomplete GDP row");
                        Buffer.BlockCopy(row,0,data,y*w*2,w*2);
                    }
                }
                return true;
            }
            if(length<0 || length>65536 || (type!=2 && type<64)) throw new InvalidDataException("Invalid GDP metadata");
            var payload=new byte[length]; if(!ReadAll(stream,payload)) throw new EndOfStreamException("Missing GDP metadata");
            if(type==2) {
                string caps=Encoding.UTF8.GetString(payload).TrimEnd('\0');
                if(!caps.StartsWith("video/x-raw,") || !Regex.IsMatch(caps,@"format=\(string\)UYVY(?:,|$)") ||
                    !Regex.IsMatch(caps,@"pixel-aspect-ratio=\(fraction\)1/1(?:,|$)")) throw new InvalidDataException("Unsupported GDP caps");
                width=CapsInt(caps,"width"); height=CapsInt(caps,"height"); CheckSize(width,height);
            }
        }
        return false;
    }
}

sealed class OmtOutput : IDisposable {
    [DllImport("libomt",EntryPoint="omt_send_create",CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr CreateUtf8(byte[] name,int quality);
    [DllImport("libomt",EntryPoint="omt_send_getaddress",CallingConvention=CallingConvention.Cdecl)]
    static extern int AddressUtf8(IntPtr sender,[Out] byte[] address,int length);
    [DllImport("libomt",EntryPoint="omt_receive_create",CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr ReceiveUtf8(byte[] address,int types,int format,int flags);
    public IntPtr Handle;
    public string Address;
    public OmtOutput(string name) {
        Native.omt_setloggingfilename(null);
        Handle=CreateUtf8(Encoding.UTF8.GetBytes(name+"\0"),0);
        if(Handle==IntPtr.Zero) throw new Exception("無法建立 OMT："+name);
        var address=new byte[1024]; AddressUtf8(Handle,address,address.Length);
        int end=Array.IndexOf(address,(byte)0); Address=Encoding.UTF8.GetString(address,0,end<0?address.Length:end);
    }
    public IntPtr OpenReceiver() { return ReceiveUtf8(Encoding.UTF8.GetBytes(Address+"\0"),2,0,0); }
    public IntPtr OpenAudioReceiver() { return ReceiveUtf8(Encoding.UTF8.GetBytes(Address+"\0"),4,0,0); }
    public void SendAudio(float[] samples,int rate=48000,int channels=2) {
        if(rate<8000 || channels<1 || channels>32 || samples.Length==0 || samples.Length%channels!=0) throw new ArgumentException("Invalid audio format");
        var pin=GCHandle.Alloc(samples,GCHandleType.Pinned);
        try {
            var frame=new Frame { Type=4,Timestamp=(long)(Video.Clock.Elapsed.TotalSeconds*10000000),Codec=0x31415046,
                SampleRate=rate,Channels=channels,SamplesPerChannel=samples.Length/channels,Data=pin.AddrOfPinnedObject(),DataLength=samples.Length*4 };
            Native.omt_send(Handle,ref frame);
        } finally { pin.Free(); }
    }
    public void Send(byte[] bytes,int width,int height=Video.Height,int fps=Video.Fps) {
        var pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
        try { var frame=Video.Frame(bytes,pin.AddrOfPinnedObject(),width); frame.Height=height; frame.FrameRateN=fps; frame.AspectRatio=(float)width/height; Native.omt_send(Handle,ref frame); }
        finally { pin.Free(); }
    }
    public void Dispose() { if(Handle!=IntPtr.Zero) { Native.omt_send_destroy(Handle); Handle=IntPtr.Zero; } }
}

sealed class InputChannel {
    public readonly int Index;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public readonly int Fps,MaximumEdge;
    public readonly bool FollowAspect;
    public readonly string Name,PipeName;
    public readonly object FrameLock=new object();
    public byte[] Latest=Video.Black(Video.Width);
    public double LastFrameTime=-100;
    public long Frames;
    public volatile bool Running;
    public string Error;
    public OmtOutput Output;
    public Process Receiver;
    public string ConfigPath;
    public int AirPlayBasePort;
    public IntPtr CaptureHwnd;
    public readonly bool UseSmartView;
    public SmartViewSession SmartView;
    public string ScrcpySerial;
    public ScrcpySession Scrcpy;
    public bool AudioEnabled;
    public volatile string AudioStatus="聲音已關閉";
    internal readonly PreviewAudio PreviewAudio=new PreviewAudio();
    public Action<int,float[]> RouteAudio;
    public Action<int> ClearRoutedAudio;
    public bool HasLocalSourceAudio { get { return UseSmartView || (CaptureHwnd!=IntPtr.Zero && ScrcpySerial==null); } }
    public void SetPreviewMonitoring(bool enabled) {
        lock(outputLock) PreviewAudio.SetEnabled(enabled && AudioEnabled && !HasLocalSourceAudio && Running);
    }
    int volume=100;
    bool muted;
    double lastAudio=-100;
    PipeAudio pipeAudio;
    AndroidAudio androidAudio;
    readonly float[] silence=new float[9600];
    public void SetAudio(int level,bool mute) {
        if(level<0 || level>100) throw new ArgumentOutOfRangeException("level");
        lock(outputLock) {
            if(muted!=mute || level==0) PreviewAudio.Reset();
            if((volume!=level || muted!=mute) && ClearRoutedAudio!=null) ClearRoutedAudio(Index);
            volume=level; muted=mute;
        }
    }
    public void AcceptAudio(byte[] pcm,int count) {
        lock(outputLock) {
            if(!Running || !AudioEnabled || Output==null) return;
            var samples=AudioPcm.Planar(pcm,count,volume,muted);
            Output.SendAudio(samples); PreviewAudio.Push(samples); lastAudio=Video.Clock.Elapsed.TotalSeconds;
            if(RouteAudio!=null) RouteAudio(Index,samples);
        }
    }
    public async Task StartAudio(IntPtr job) {
        if(!AudioEnabled) return;
        try {
            AudioStatus="等待來源聲音";
            if(ScrcpySerial!=null) {
                androidAudio=new AndroidAudio(root,ScrcpySerial,AcceptAudio,s=>AudioStatus=s);
                await androidAudio.Start(job);
            } else if(CaptureHwnd!=IntPtr.Zero || UseSmartView) {
                pipeAudio=new PipeAudio(AcceptAudio,s=>AudioStatus=s); pipeAudio.Start();
                uint pid=SmartView!=null?SmartView.ProcessId:0;
                if(pid==0) Native.GetWindowThreadProcessId(CaptureHwnd,out pid);
                if(pid==0) throw new IOException("找不到音訊來源程序。");
                await Task.Run(()=>pipeAudio.CaptureProcess(pid));
            }
        } catch(Exception ex) {
            AudioStatus=ex.Message;
        }
    }
    NamedPipeServerStream pipe;
    Task reader,blackPump;
    readonly object outputLock=new object();
    byte[] black;
    int measuredFps=60;
    double rateStart=-1;
    int rateFrames;
    public int OutputFps { get { return Fps==0?measuredFps:Fps; } }
    // AirPlay's maxFPS is an advisory byte (1..255), not an unlimited mode.
    public int RequestedFps { get { return Fps==0?255:Fps; } }
    readonly string root;
    readonly object logLock=new object();
    readonly string password;
    readonly bool customName;
    public InputChannel(string directory,int index,string secret,string displayName=null,int width=1280,int height=720,int fps=60,bool smartView=false,bool followAspect=false) {
        if(!((width==960 && height==540) || (width==1280 && height==720) || (width==1920 && height==1080)) || (fps!=0 && fps!=30 && fps!=60)) throw new ArgumentException("Unsupported video format");
        MaximumEdge=width; FollowAspect=followAspect; Width=width; Height=height; Fps=fps; Latest=Video.Black(width,height); black=Video.Black(width,height);
        root=directory; Index=index; customName=displayName!=null; Name=displayName??(index==0?"Screen Input 1":"Screen Input 2"); password=secret;
        UseSmartView=smartView;
        PipeName=(smartView?"LOCAL\\":"")+"WirelessScreenVideo-"+Process.GetCurrentProcess().Id+"-"+index+"-"+Guid.NewGuid().ToString("N");
    }
    public string Sink() {
        string caps=FollowAspect?"width=(int)[2,"+MaximumEdge+",2],height=(int)[2,"+MaximumEdge+"]":"width="+Width+",height="+Height;
        return "videoconvert ! videoscale add-borders="+(FollowAspect?"false":"true")+" ! video/x-raw,format=UYVY,"+caps+",pixel-aspect-ratio=1/1 ! queue max-size-buffers=1 max-size-bytes=0 max-size-time=0 leaky=downstream ! "+(FollowAspect?"gdppay crc-header=false crc-payload=false ! ":"")+"filesink location=//./pipe/"+PipeName+" buffer-mode=unbuffered sync=false";
    }
    public void Start(bool engine,IntPtr job) {
        if(engine && FollowAspect && !UseSmartView && CaptureHwnd==IntPtr.Zero && !File.Exists(Path.Combine(root,"vendor","uxplay","lib","gstreamer-1.0","libgstgdp.dll")))
            throw new IOException("跟隨裝置比例需要 GDP 元件，請使用新版完整資料夾，或先選固定 16:9。");
        if(engine && UseSmartView) SmartView=new SmartViewSession(this,root);
        Output=new OmtOutput(customName?Name:(Index==0?"Screen Input 1":"Screen Input 2")); Running=true; reader=Task.Run((Action)ReadLoop);
        blackPump=Task.Run(async delegate {
            while(Running) {
                lock(outputLock) {
                    byte[] idle=null; int frameWidth,frameHeight;
                    lock(FrameLock) {
                        frameWidth=Width; frameHeight=Height;
                        if(LastFrameTime<0) idle=black;
                        else if(Video.Clock.Elapsed.TotalSeconds-LastFrameTime>.15) idle=Latest;
                    }
                    if(Running && Output!=null && idle!=null) Output.Send(idle,frameWidth,frameHeight,OutputFps);
                    if(Running && AudioEnabled && Output!=null && Video.Clock.Elapsed.TotalSeconds-lastAudio>.15) Output.SendAudio(silence);
                }
                await Task.Delay(100);
            }
        });
        if(!engine) return;
        if(UseSmartView) { SmartView.Start(job); return; }
        if(CaptureHwnd!=IntPtr.Zero) { StartCapture(job); return; }
        string configName="input-"+Index+".uxplayrc";
        ConfigPath=Path.Combine(root,configName);
        // Separate names, device identities and ports are required for two iPads.
        // Stable per-workspace identities avoid impersonating the real network card.
        string identityFile=Path.Combine(root,"state","airplay-identity-"+Index+".txt");
        string identity;
        if(File.Exists(identityFile)) identity=File.ReadAllText(identityFile).Trim();
        else { var random=Guid.NewGuid().ToByteArray(); identity="02:"+BitConverter.ToString(random,0,5).Replace('-',':'); File.WriteAllText(identityFile,identity); }
        if(AudioEnabled) { pipeAudio=new PipeAudio(AcceptAudio,s=>AudioStatus=s); pipeAudio.Start(); AudioStatus="等待 AirPlay 聲音"; }
        AirPlayBasePort=AirPlayPorts.Select(Index);
        var config="n \""+Name+"\"\nnh\nm "+identity+"\np "+AirPlayBasePort+"\ns "+Width+"x"+Height+"@"+RequestedFps+"\nfps "+RequestedFps+"\nvs \""+Sink()+"\"\nas \""+(pipeAudio==null?"fakesink":pipeAudio.Sink)+"\"\nvsync no\n";
        if(password.Length>0) config+="pw \""+password+"\"\n";
        File.WriteAllText(ConfigPath,config,new UTF8Encoding(false));
        var info=new ProcessStartInfo(Path.Combine(root,"vendor","uxplay","uxplay-windows.exe")) {
            UseShellExecute=false, WorkingDirectory=root, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true };
        info.EnvironmentVariables["UXPLAYRC"]=configName;
        var child=new Process { StartInfo=info };
        child.OutputDataReceived+=delegate(object s,DataReceivedEventArgs e) { Log(e.Data); };
        child.ErrorDataReceived+=delegate(object s,DataReceivedEventArgs e) { Log(e.Data); };
        child.Start(); Receiver=child;
        if(!Native.AssignProcessToJobObject(job,child.Handle)) throw new Exception("無法管理接收器子程序。");
        child.BeginOutputReadLine(); child.BeginErrorReadLine();
    }
    public void StartCapture(IntPtr job) {
        var info=new ProcessStartInfo(Path.Combine(root,"vendor","capture-python","python.exe")) {
            UseShellExecute=false, WorkingDirectory=root, CreateNoWindow=true, RedirectStandardOutput=true, RedirectStandardError=true,
            Arguments="\""+Path.Combine(root,"src","capture_smartview.py")+"\" --hwnd "+CaptureHwnd.ToInt64()+" --pipe "+PipeName+" --width "+Width+" --height "+Height+" --fps "+Fps+(FollowAspect?" --follow-aspect":"") };
        var child=new Process { StartInfo=info };
        child.OutputDataReceived+=delegate(object s,DataReceivedEventArgs e) { Log(e.Data); };
        child.ErrorDataReceived+=delegate(object s,DataReceivedEventArgs e) { Log(e.Data); };
        child.Start(); Receiver=child;
        if(!Native.AssignProcessToJobObject(job,child.Handle)) throw new Exception("無法管理 Samsung 視窗來源。");
        child.BeginOutputReadLine(); child.BeginErrorReadLine();
    }
    void Log(string line) {
        if(line==null) return;
        if(line.IndexOf("Error initialising socket",StringComparison.OrdinalIgnoreCase)>=0)
            Error="AirPlay 連接埠無法啟動，請停止後重新開始；工具會重新選擇可用連接埠。";
        if(password.Length>0) line=line.Replace(password,"<REDACTED>");
        try { lock(logLock) File.AppendAllText(Path.Combine(root,"state","input-receiver-"+Index+".log"),line+Environment.NewLine); }
        catch(IOException) { /* Logging must not terminate a video receiver. */ }
    }
    void ReadLoop() {
        byte[] scratch=Video.Black(Width,Height);
        try {
            while(Running) {
                using(var current=SmartView!=null?
                    SmartViewSession.CreatePipe(PipeName,PipeDirection.In,Width*Height*2,SmartView.Security):
                    new NamedPipeServerStream(PipeName,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,Width*Height*2,0)) {
                    pipe=current;
                    var connection=current.BeginWaitForConnection(null,null);
                    while(Running && !connection.AsyncWaitHandle.WaitOne(100)) {}
                    if(!Running) break;
                    current.EndWaitForConnection(connection);
                    var framed=FollowAspect?new SourceFrames(current,MaximumEdge,CaptureHwnd==IntPtr.Zero && !UseSmartView):null;
                    while(Running) {
                        int frameWidth=Width,frameHeight=Height;
                        if(framed!=null) {
                            if(!framed.Read(ref scratch,out frameWidth,out frameHeight)) break;
                        } else if(!SourceFrames.ReadAll(current,scratch)) break;
                        if(!Running) break;
                        lock(outputLock) {
                            if(Fps==0) {
                                double now=Video.Clock.Elapsed.TotalSeconds;
                                if(rateStart<0) { rateStart=now; rateFrames=0; }
                                else {
                                    rateFrames++;
                                    if(now-rateStart>=1) {
                                        measuredFps=Math.Max(1,Math.Min(1000,(int)Math.Round(rateFrames/(now-rateStart))));
                                        rateStart=now; rateFrames=0;
                                    }
                                }
                            }
                            if(Width!=frameWidth || Height!=frameHeight) black=Video.Black(frameWidth,frameHeight);
                            // Compression/network work must not hold the preview
                            // snapshot lock. Publish dimensions with pixels only.
                            Output.Send(scratch,frameWidth,frameHeight,OutputFps);
                            lock(FrameLock) {
                                Width=frameWidth; Height=frameHeight;
                                var old=Latest; Latest=scratch; scratch=old; LastFrameTime=Video.Clock.Elapsed.TotalSeconds;
                            }
                        }
                        Interlocked.Increment(ref Frames);
                    }
                    MarkDisconnected();
                }
            }
        } catch(Exception ex) { if(Running) { Error=ex.Message; MarkDisconnected(); } }
    }
    public void MarkDisconnected() {
        lock(outputLock) {
            PreviewAudio.Reset();
            if(ClearRoutedAudio!=null) ClearRoutedAudio(Index);
            lock(FrameLock) { LastFrameTime=-100; }
            rateStart=-1; rateFrames=0;
            if(Output!=null) Output.Send(black,Width,Height,OutputFps);
        }
    }
    public void CopyInto(byte[] canvas) {
        CopyInto(canvas,2);
    }
    public void CopyInto(byte[] canvas,int count) {
        if(count<1 || count>4 || Index>=count || canvas.Length!=Video.Bytes*count) throw new ArgumentException("Invalid input layout");
        lock(FrameLock) {
            // A static whiteboard may send no updates for a long time. Keep it
            // visible until the connection actually closes, not until a timer expires.
            if(LastFrameTime<0) return;
            for(int row=0;row<Video.Height;row++)
                Buffer.BlockCopy(Latest,row*Video.Width*2,canvas,row*Video.Width*2*count+Index*Video.Width*2,Video.Width*2);
        }
    }
    public async Task Stop() {
        Running=false;
        lock(outputLock) { PreviewAudio.Dispose(); if(ClearRoutedAudio!=null) ClearRoutedAudio(Index); }
        if(androidAudio!=null) { await androidAudio.Stop(); androidAudio=null; }
        if(pipeAudio!=null) { await pipeAudio.Stop(); pipeAudio=null; }
        if(Receiver!=null) {
            try { if(!Receiver.HasExited) Receiver.Kill(); await Task.Run(()=>Receiver.WaitForExit(5000)); }
            catch(InvalidOperationException) {} finally { Receiver.Dispose(); Receiver=null; }
        }
        if(pipe!=null) { try { pipe.Dispose(); } catch(ObjectDisposedException) {} }
        if(SmartView!=null) { await SmartView.Stop(); SmartView=null; }
        if(Scrcpy!=null) { await Scrcpy.Stop(); Scrcpy=null; }
        if(reader!=null) { await reader; reader=null; }
        if(blackPump!=null) { await blackPump; blackPump=null; }
        if(Output!=null) {
            // Give connected receivers time to consume a final black frame
            // before removing the sender. Never clear a merely static image.
            for(int i=0;i<6;i++) {
                MarkDisconnected();
                lock(outputLock) if(AudioEnabled) Output.SendAudio(silence);
                await Task.Delay(40);
            }
            lock(outputLock) { Output.Dispose(); Output=null; }
        }
        // The native engine requires a readable password while active. Remove
        // its per-run configuration when it stops; never store a user password.
        if(ConfigPath!=null && File.Exists(ConfigPath)) File.Delete(ConfigPath);
    }
}

