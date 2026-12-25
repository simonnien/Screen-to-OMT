using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

static class AudioChecks {
    sealed class FakePreview : IPreviewPlayback {
        public int Frames,Stops;
        public float Left,Right;
        public void Push(float[] samples) { Frames++; Left=samples[0]; Right=samples[samples.Length/2]; }
        public void Dispose() { Stops++; }
    }
    static void CheckPreviewMonitor() {
        var sink=new FakePreview(); bool unavailable=false;
        var first=new PreviewAudio(()=> { if(unavailable) throw new IOException("fixture"); return sink; });
        var otherSink=new FakePreview(); var second=new PreviewAudio(()=>otherSink);
        float[] samples=AudioPcm.Planar(Pcm(),1920,50,false);
        first.Push(samples); Assert(sink.Frames==0,"Closed preview played audio");
        first.SetEnabled(true); second.SetEnabled(true); first.Push(samples); second.Push(samples);
        Assert(sink.Frames==1 && sink.Left==.25f && sink.Right==-.125f,"Preview did not follow source gain/stereo");
        first.Push(AudioPcm.Planar(Pcm(),1920,100,true)); Assert(sink.Left==0 && sink.Right==0,"Preview did not follow mute");
        first.SetEnabled(false); int before=sink.Frames; first.Push(samples); second.Push(samples);
        Assert(sink.Frames==before && sink.Stops==1 && otherSink.Frames==2,"Closing one preview affected another source");
        unavailable=true; first.SetEnabled(true); first.Push(samples); Assert(first.Error!=null,"Monitor failure not reported");
        first.SetEnabled(false); unavailable=false; first.SetEnabled(true); first.Push(samples); Assert(first.Error==null && sink.Frames==before+1,"Preview retry failed");
        first.Dispose(); second.Dispose();
    }
    static void Assert(bool valid,string reason) { if(!valid) throw new Exception(reason); }
    static byte[] Pcm(int samples=480) {
        var bytes=new byte[samples*4];
        for(int n=0;n<samples;n++) { bytes[n*4+1]=64; bytes[n*4+3]=224; }
        return bytes;
    }
    static void Expect(InputChannel input,IntPtr receiver,float left,float right) {
        for(int n=0;n<120;n++) {
            input.AcceptAudio(Pcm(),1920);
            IntPtr pointer=Native.omt_receive(receiver,4,25); if(pointer==IntPtr.Zero) continue;
            var frame=(Frame)Marshal.PtrToStructure(pointer,typeof(Frame));
            Assert(frame.Type==4 && frame.Codec==0x31415046 && frame.SampleRate==48000 && frame.Channels==2,"Wrong audio format");
            Assert(frame.DataLength==frame.SamplesPerChannel*8 && frame.Timestamp>0,"Wrong audio size/timestamp");
            var values=new float[frame.SamplesPerChannel*2]; Marshal.Copy(frame.Data,values,0,values.Length);
            if(Math.Abs(values[0]-left)<.0001 && Math.Abs(values[frame.SamplesPerChannel]-right)<.0001) return;
        }
        throw new Exception("Expected stereo "+left+", "+right);
    }
    static int Main(string[] args) {
        try { Run(args[0],args.Length>1).GetAwaiter().GetResult(); Console.WriteLine("PASS: stereo PCM/FPA1, channel isolation, live gain, mute/unmute, source pipe, idle/final silence and malformed packets"); return 0; }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static async Task Run(string root,bool systemPlayback) {
        CheckPreviewMonitor();
        var converted=AudioPcm.Planar(Pcm(2),8,50,false);
        Assert(converted.Length==4 && converted[0]==.25f && converted[2]==-.125f,"Planar conversion/gain");
        Assert(AudioPcm.Planar(Pcm(2),8,100,true)[0]==0,"Mute conversion");
        foreach(int length in new[]{0,3,4097,0x7fffffff}) {
            var header=new byte[12]; header[8]=(byte)(length>>24); header[9]=(byte)(length>>16); header[10]=(byte)(length>>8); header[11]=(byte)length;
            bool rejected=false; try { AudioPcm.PacketLength(header); } catch(IOException) { rejected=true; } Assert(rejected,"Malformed packet accepted");
        }
        bool truncated=false; try { await AudioPcm.ReadExactly(new MemoryStream(new byte[3]),new byte[4],4); } catch(EndOfStreamException) { truncated=true; } Assert(truncated,"Truncated PCM accepted");
        Video.Configure(root);
        using(var playback=new GstPreviewPlayback("fakesink sync=false")) {
            for(int n=0;n<6;n++) { playback.Push(new float[960]); await Task.Delay(20); }
        }
        Console.WriteLine("PASS: preview monitor routing, stereo gain/mute, independent close, retry and native bounded PCM playback pipeline");
        if(systemPlayback) {
            using(var playback=new GstPreviewPlayback()) {
                for(int n=0;n<30;n++) { playback.Push(new float[960]); await Task.Delay(20); }
            }
            Console.WriteLine("PASS: Windows default audio output accepted silent monitor PCM without changing system volume");
        }
        var first=new InputChannel(root,90,"","Audio check 1",960,540,30) {AudioEnabled=true};
        var second=new InputChannel(root,91,"","Audio check 2",960,540,30) {AudioEnabled=true};
        first.Start(false,IntPtr.Zero); second.Start(false,IntPtr.Zero);
        var a=first.Output.OpenAudioReceiver(); var b=second.Output.OpenAudioReceiver();
        try {
            Expect(first,a,.5f,-.25f); Expect(second,b,.5f,-.25f);
            await CheckAndroidProtocol(first,a);
            await CheckGStreamerPipe(first);
            first.SetAudio(50,false); Expect(first,a,.25f,-.125f); Expect(second,b,.5f,-.25f);
            first.SetAudio(50,true); Expect(first,a,0,0); Expect(second,b,.5f,-.25f);
            first.SetAudio(0,false); Expect(first,a,0,0); first.SetAudio(100,false); Expect(first,a,.5f,-.25f);
            // Exercise the actual AirPlay S16LE pipe receiver, not just conversion.
            var pipeSource=new PipeAudio(first.AcceptAudio,s=>{}); pipeSource.Start();
            using(var client=new NamedPipeClientStream(".",pipeSource.Name,PipeDirection.Out)) {
                client.Connect(3000); byte[] pcm=Pcm(); client.Write(pcm,0,pcm.Length); client.Flush();
                await Task.Delay(50);
            }
            await pipeSource.Stop();
            Task stopping=first.Stop();
            bool silent=false;
            for(int i=0;i<100;i++) {
                var pointer=Native.omt_receive(a,4,20); if(pointer==IntPtr.Zero) continue;
                var frame=(Frame)Marshal.PtrToStructure(pointer,typeof(Frame)); var values=new float[frame.DataLength/4]; Marshal.Copy(frame.Data,values,0,values.Length);
                silent=Array.TrueForAll(values,value=>value==0); if(silent) break;
            }
            Assert(silent,"Final audio not silent");
            await stopping; Expect(second,b,.5f,-.25f);
        } finally { first.Stop().GetAwaiter().GetResult(); second.Stop().GetAwaiter().GetResult(); Native.omt_receive_destroy(a); Native.omt_receive_destroy(b); }
    }
    static async Task CheckAndroidProtocol(InputChannel input,IntPtr receiver) {
        string fixture=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"audio-fixture-"+Guid.NewGuid().ToString("N"));
        string runtime=Path.Combine(fixture,"vendor","scrcpy"); Directory.CreateDirectory(runtime);
        File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"FakeAdbAudio.exe"),Path.Combine(runtime,"adb.exe"));
        File.WriteAllText(Path.Combine(runtime,"scrcpy-server"),"fixture");
        int received=0;
        var source=new AndroidAudio(fixture,"USBTEST",delegate(byte[] pcm,int count) { input.AcceptAudio(pcm,count); Interlocked.Increment(ref received); },s=>{});
        try {
            await source.Start(IntPtr.Zero);
            for(int n=0;n<100 && received<3;n++) await Task.Delay(30);
            Assert(received>=3,"Android framed stream did not deliver PCM");
            await source.Stop(); int stopped=received; await Task.Delay(80);
            Assert(stopped==received,"Android audio callback after stop");
            Assert(!File.Exists(Path.Combine(runtime,"fixture-port.txt")),"ADB forward not removed");
        } finally {
            source.Stop().GetAwaiter().GetResult();
            // This exact, newly created fixture is under tests/bin; never delete a caller-supplied path.
            string parent=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            if(Path.GetFullPath(fixture).StartsWith(parent,StringComparison.OrdinalIgnoreCase)) Directory.Delete(fixture,true);
        }
    }
    static async Task CheckGStreamerPipe(InputChannel input) {
        int packets=0;
        var source=new PipeAudio(delegate(byte[] pcm,int count) { input.AcceptAudio(pcm,count); Interlocked.Increment(ref packets); },s=>{});
        source.Start(); IntPtr pipeline=IntPtr.Zero,producer=IntPtr.Zero;
        try {
            Native.gst_init(IntPtr.Zero,IntPtr.Zero); IntPtr error;
            pipeline=Native.gst_parse_launch("appsrc name=audio_source is-live=true format=time caps=\"audio/x-raw,format=S16LE,rate=48000,channels=2,layout=interleaved\" ! "+source.Sink,out error);
            if(error!=IntPtr.Zero) { string message=Marshal.PtrToStringAnsi(Marshal.ReadIntPtr(error,8)); Native.g_error_free(error); throw new Exception("GStreamer PCM audio pipeline: "+message); }
            Assert(pipeline!=IntPtr.Zero && Native.gst_element_set_state(pipeline,4)!=0,"GStreamer audio pipeline did not start");
            producer=Native.gst_bin_get_by_name(pipeline,"audio_source"); Assert(producer!=IntPtr.Zero,"GStreamer producer missing");
            byte[] pcm=Pcm();
            for(int n=0;n<100 && packets<3;n++) {
                IntPtr buffer=Native.gst_buffer_new_allocate(IntPtr.Zero,(UIntPtr)pcm.Length,IntPtr.Zero);
                Native.gst_buffer_fill(buffer,UIntPtr.Zero,pcm,(UIntPtr)pcm.Length); Native.gst_app_src_push_buffer(producer,buffer);
                await Task.Delay(10);
            }
            Assert(packets>=3,"Bundled GStreamer audio pipeline delivered no PCM");
        } finally {
            if(producer!=IntPtr.Zero) Native.gst_object_unref(producer);
            if(pipeline!=IntPtr.Zero) { Native.gst_element_set_state(pipeline,1); Native.gst_object_unref(pipeline); }
            source.Stop().GetAwaiter().GetResult();
        }
    }
}
