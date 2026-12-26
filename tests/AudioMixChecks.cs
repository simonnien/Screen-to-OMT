using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

static class AudioMixChecks {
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
        Console.WriteLine("PASS: stereo mixing, independent clear, bounded latency, silence on underflow, clipping and finite samples");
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
        var sink=new Sink(); var output=new AudioMixOutput(); var clock=Stopwatch.StartNew();
        output.StartStream(()=>sink); await Task.Delay(400); await output.Stop();
        Check(sink.Samples>AudioPcm.Rate*.25 && sink.Samples<AudioPcm.Rate*clock.Elapsed.TotalSeconds*1.15,"Mixer sample rate follows timer ticks instead of elapsed time");
        Check(sink.Disposed==1 && !output.Running && sink.Peak==0,"Idle/stop is not silent or failed cleanup");
        var failed=new AudioMixOutput(); failed.StartStream(()=> { throw new IOException("fixture"); });
        await Task.Delay(80); Check(failed.Error!=null && !failed.Running,"Output failure did not surface"); await failed.Stop();
        Console.WriteLine("PASS: real-time sample budget, idle silence, independent stop and output failure isolation");
    }
    [STAThread] static int Main(string[] args) {
        try { Run(args).GetAwaiter().GetResult(); return 0; } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static async Task Run(string[] args) {
        BufferChecks(); await RouteChecks(args[0]); await ClockChecks();
    }
}
