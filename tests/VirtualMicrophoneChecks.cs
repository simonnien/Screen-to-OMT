using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

static class VirtualMicrophoneChecks {
    const string FakeId="{0.0.0.00000000}.{00000000-0000-0000-0000-000000000000}";
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
    static float[] Constant(float left,float right,int count=960) {
        var values=new float[count*2]; for(int n=0;n<count;n++) { values[n]=left; values[count+n]=right; } return values;
    }
    static bool Near(float value,float expected) { return Math.Abs(value-expected)<.0001f; }
    sealed class Sink : IPreviewPlayback {
        public int Samples,Packets,Disposed;
        public float Peak;
        public void Push(float[] values) { Samples+=values.Length/2; Packets++; foreach(float value in values) Peak=Math.Max(Peak,Math.Abs(value)); }
        public void Dispose() { Disposed++; }
    }
    static void BufferChecks() {
        var mix=new AudioMixBuffer();
        mix.Push(0,Constant(.2f,-.1f)); mix.Push(1,Constant(.3f,.4f));
        var values=mix.Read(480); Check(Near(values[0],.5f) && Near(values[480],.3f),"Stereo mixing lost channel order/gain");
        mix.Clear(0); values=mix.Read(480); Check(Near(values[0],.3f) && Near(values[480],.4f),"Stopping one input changed the other");
        values=mix.Read(480); Check(Near(values[0],0) && Near(values[480],0),"Old audio was repeated after underflow");
        mix.Push(0,Constant(.8f,-.8f)); mix.Push(1,Constant(.8f,-.8f));
        values=mix.Read(480); Check(values[0]==1 && values[480]==-1,"Mix exceeded valid output range");
        mix.ClearAll();
        for(int n=0;n<1000;n++) mix.Push(0,Constant(.1f,.2f));
        Check(mix.Queued(0)<=AudioMixBuffer.Capacity,"Audio backlog is unbounded");
        mix.ClearAll(); mix.Push(0,Constant(float.NaN,float.PositiveInfinity)); values=mix.Read(480);
        Check(values[0]==0 && values[480]==0,"Nonfinite samples escaped mixer");
        bool rejected=false; try { AudioEndpoints.Sink("bad\" ! autoaudiosink"); } catch(ArgumentException) { rejected=true; }
        Check(rejected,"Endpoint injection accepted");
        Console.WriteLine("PASS: stereo mixing, independent clear, bounded latency, silence on underflow, clipping and endpoint validation");
    }
    static async Task RouteChecks(string root) {
        Video.Configure(root); var mix=new AudioMixBuffer();
        var input=new InputChannel(root,0,"","Microphone route"); input.AudioEnabled=true; input.RouteAudio=mix.Push; input.ClearRoutedAudio=mix.Clear;
        var pcm=new byte[3840]; for(int n=0;n<960;n++) { pcm[n*4+1]=64; pcm[n*4+3]=224; }
        input.Start(false,IntPtr.Zero);
        try {
            input.SetAudio(50,false); input.AcceptAudio(pcm,pcm.Length); var data=mix.Read(480);
            Check(Near(data[0],.25f) && Near(data[480],-.125f),"Routed source gain lost");
            input.SetAudio(0,false); Check(mix.Queued(0)==0,"Volume change retained old audio");
            input.AcceptAudio(pcm,pcm.Length); data=mix.Read(480); Check(data[0]==0,"Zero volume leaked audio");
            input.SetAudio(100,true); input.AcceptAudio(pcm,pcm.Length); data=mix.Read(480); Check(data[0]==0,"Mute leaked audio");
            input.SetAudio(100,false); input.AcceptAudio(pcm,pcm.Length); Check(mix.Queued(0)>0,"Unmute did not route");
            input.MarkDisconnected(); Check(mix.Queued(0)==0,"Disconnect retained buffered audio");
            input.AcceptAudio(pcm,pcm.Length); await input.Stop(); Check(mix.Queued(0)==0,"Stop retained buffered audio");
        } finally { input.Stop().GetAwaiter().GetResult(); }
        Console.WriteLine("PASS: InputChannel gain/mute, disconnect/stop clears and OMT coexistence");
    }
    static async Task ClockChecks() {
        var sink=new Sink(); var output=new VirtualMicrophone(id=>sink); var clock=Stopwatch.StartNew();
        output.Start(FakeId); await Task.Delay(400); await output.Stop();
        Check(sink.Samples>AudioPcm.Rate*.25 && sink.Samples<AudioPcm.Rate*clock.Elapsed.TotalSeconds*1.15,"Mixer sample rate follows timer ticks instead of elapsed time");
        Check(sink.Disposed==1 && !output.Running && sink.Peak==0,"Idle/stop is not silent or failed cleanup");
        var failed=new VirtualMicrophone(id=> { throw new IOException("fixture"); }); failed.Start(FakeId);
        await Task.Delay(80); Check(failed.Error!=null && !failed.Running,"Output failure did not surface"); await failed.Stop();
        Console.WriteLine("PASS: real-time sample budget, idle silence, independent stop and output failure isolation");
    }
    [DllImport("libgstapp-1.0-0.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr gst_app_sink_try_pull_sample(IntPtr sink,ulong timeout);
    [DllImport("libgstreamer-1.0-0.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr gst_sample_get_buffer(IntPtr sample);
    [DllImport("libgstreamer-1.0-0.dll",CallingConvention=CallingConvention.Cdecl)] static extern UIntPtr gst_buffer_get_size(IntPtr buffer);
    [DllImport("libgstreamer-1.0-0.dll",CallingConvention=CallingConvention.Cdecl)] static extern UIntPtr gst_buffer_extract(IntPtr buffer,UIntPtr offset,[Out] byte[] data,UIntPtr size);
    static double CaptureRms(IntPtr sink,int milliseconds) {
        var clock=Stopwatch.StartNew(); double square=0; long count=0;
        while(clock.ElapsedMilliseconds<milliseconds) {
            IntPtr sample=gst_app_sink_try_pull_sample(sink,50000000); if(sample==IntPtr.Zero) continue;
            try {
                var buffer=gst_sample_get_buffer(sample); ulong size=gst_buffer_get_size(buffer).ToUInt64();
                Check(size>0 && size<1024*1024 && size%4==0,"Invalid capture PCM");
                var bytes=new byte[(int)size]; gst_buffer_extract(buffer,UIntPtr.Zero,bytes,(UIntPtr)size);
                var values=new float[bytes.Length/4]; Buffer.BlockCopy(bytes,0,values,0,bytes.Length);
                foreach(float value in values) { square+=value*value; count++; }
            } finally { Native.gst_mini_object_unref(sample); }
        }
        return count==0?-1:Math.Sqrt(square/count);
    }
    static async Task Hardware(string renderId,string captureId) {
        // Explicit virtual endpoints only; never record a default/physical microphone.
        Native.gst_init(IntPtr.Zero,IntPtr.Zero); IntPtr error;
        string pipelineText="wasapi2src device=\""+captureId+"\" low-latency=true ! audioconvert ! audioresample ! audio/x-raw,format=F32LE,rate=48000,channels=2,layout=interleaved ! appsink name=check sync=false max-buffers=8 drop=true";
        IntPtr pipeline=Native.gst_parse_launch(pipelineText,out error);
        Check(error==IntPtr.Zero && pipeline!=IntPtr.Zero,"Cannot build virtual capture pipeline");
        IntPtr capture=Native.gst_bin_get_by_name(pipeline,"check"); var output=new VirtualMicrophone(); bool producing=true;
        try {
            Check(Native.gst_element_set_state(pipeline,4)!=0,"Cannot open virtual capture endpoint");
            output.Start(renderId);
            var producer=Task.Run(async delegate {
                long frame=0;
                while(producing) {
                    var samples=new float[1920];
                    for(int n=0;n<960;n++,frame++) { samples[n]=(float)(.08*Math.Sin(2*Math.PI*1000*frame/48000)); samples[960+n]=(float)(.06*Math.Sin(2*Math.PI*1500*frame/48000)); }
                    output.Push(0,samples); await Task.Delay(20);
                }
            });
            await Task.Delay(350); double active=await Task.Run(()=>CaptureRms(capture,1200));
            producing=false; await producer; output.Clear(0); await Task.Delay(350);
            double silent=await Task.Run(()=>CaptureRms(capture,350));
            Console.WriteLine("Virtual endpoint RMS: active="+active.ToString("F5")+", stopped="+silent.ToString("F5")+"; error="+output.Error);
            Check(output.Error==null && active>.008 && silent>=0 && silent<.001,"Virtual playback-to-recording path did not carry clean audio/silence");
            Console.WriteLine("PASS: actual selected virtual render -> recording endpoint, stereo PCM and stop silence");
        } finally {
            producing=false; output.Stop().GetAwaiter().GetResult(); Native.gst_element_set_state(pipeline,1);
            Native.gst_object_unref(capture); Native.gst_object_unref(pipeline);
        }
    }
    [STAThread] static int Main(string[] args) {
        try { Run(args).GetAwaiter().GetResult(); return 0; } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static async Task Run(string[] args) {
        BufferChecks(); await RouteChecks(args[0]); await ClockChecks();
        var render=AudioEndpoints.List(); var capture=AudioEndpoints.List(true);
        foreach(var endpoint in render) Console.WriteLine("Render: "+endpoint.Name+" | "+endpoint.Id);
        foreach(var endpoint in capture) if(endpoint.IsVirtualCable) Console.WriteLine("Virtual recording: "+endpoint.Name+" | "+endpoint.Id);
        if(args.Length>1 && args[1]=="hardware") {
            var output=render.Find(x=>x.Name.IndexOf("System Virtual Line",StringComparison.OrdinalIgnoreCase)>=0);
            var input=capture.Find(x=>x.Name.IndexOf("System Virtual Line",StringComparison.OrdinalIgnoreCase)>=0);
            Check(output!=null && input!=null,"No System Virtual Line pair available; hardware check not run");
            await Hardware(output.Id,input.Id);
        }
    }
}
