using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

sealed class AudioEndpoint {
    public string Id,Name;
    public override string ToString() { return Name; }
    public bool IsVirtualCable { get { return Regex.IsMatch(Name,@"CABLE|Voicemeeter|Virtual Line",RegexOptions.IgnoreCase); } }
}

static class AudioEndpoints {
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices {
        [PreserveSig] int EnumAudioEndpoints(int flow,uint states,out ICollection devices);
    }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICollection {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index,out IDevice device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice {
        [PreserveSig] int Activate(ref Guid iid,uint context,IntPtr parameters,out IntPtr value);
        [PreserveSig] int OpenPropertyStore(uint access,out IProperties properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }
    [StructLayout(LayoutKind.Sequential)] struct Key { public Guid Id; public uint Number; }
    [StructLayout(LayoutKind.Explicit,Size=24)] struct Value {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public IntPtr Text;
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IProperties {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index,out Key key);
        [PreserveSig] int GetValue(ref Key key,out Value value);
    }
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref Value value);
    static string Property(IProperties store,uint number) {
        var key=new Key { Id=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),Number=number };
        Value value; Marshal.ThrowExceptionForHR(store.GetValue(ref key,out value));
        try { return value.Type==31?Marshal.PtrToStringUni(value.Text):null; }
        finally { PropVariantClear(ref value); }
    }
    public static List<AudioEndpoint> List(bool recording=false) {
        var result=new List<AudioEndpoint>(); IDevices enumerator=null; ICollection devices=null;
        try {
            enumerator=(IDevices)new Enumerator();
            Marshal.ThrowExceptionForHR(enumerator.EnumAudioEndpoints(recording?1:0,1,out devices));
            uint count; Marshal.ThrowExceptionForHR(devices.GetCount(out count));
            for(uint n=0;n<count;n++) {
                IDevice device=null; IProperties properties=null;
                try {
                    Marshal.ThrowExceptionForHR(devices.Item(n,out device)); string id;
                    Marshal.ThrowExceptionForHR(device.GetId(out id));
                    Marshal.ThrowExceptionForHR(device.OpenPropertyStore(0,out properties));
                    string name=Property(properties,14);
                    if(string.IsNullOrEmpty(name)) name=Property(properties,2);
                    result.Add(new AudioEndpoint {Id=id,Name=name??"音效裝置"});
                } finally {
                    if(properties!=null) Marshal.ReleaseComObject(properties);
                    if(device!=null) Marshal.ReleaseComObject(device);
                }
            }
        } finally {
            if(devices!=null) Marshal.ReleaseComObject(devices);
            if(enumerator!=null) Marshal.ReleaseComObject(enumerator);
        }
        return result;
    }
    public static string Sink(string id) {
        // Explicit render endpoint only. Never fall back to the system speakers.
        if(id==null || !Regex.IsMatch(id,@"\A\{0\.0\.0\.[0-9a-fA-F]{8}\}\.\{[0-9a-fA-F-]{36}\}\z"))
            throw new ArgumentException("請先選擇有效的虛擬音效線播放裝置。");
        return "wasapi2sink device=\""+id+"\" low-latency=true sync=false continue-on-error=false";
    }
}

// Four bounded stereo rings. Source gain/mute has already been applied by
// InputChannel; no system mix or microphone is captured by this mixer.
sealed class AudioMixBuffer {
    internal const int Capacity=5760,Prefill=960; // 120 ms bound / 20 ms startup
    sealed class Ring {
        public readonly float[] Left=new float[Capacity],Right=new float[Capacity];
        public int Head,Count;
        public bool Primed;
    }
    readonly Ring[] rings={new Ring(),new Ring(),new Ring(),new Ring()};
    readonly object gate=new object();
    static void Index(int index) { if(index<0 || index>=4) throw new ArgumentOutOfRangeException("index"); }
    public void Push(int index,float[] planar) {
        Index(index);
        if(planar==null || planar.Length==0 || planar.Length%2!=0 || planar.Length>9600) throw new ArgumentException("Invalid mixer PCM");
        int frames=planar.Length/2;
        lock(gate) {
            var ring=rings[index];
            if(ring.Count+frames>Capacity) {
                int drop=Math.Max(0,ring.Count-Prefill);
                ring.Head=(ring.Head+drop)%Capacity; ring.Count-=drop;
            }
            for(int n=0;n<frames;n++) {
                int p=(ring.Head+ring.Count+n)%Capacity;
                float left=planar[n],right=planar[frames+n];
                ring.Left[p]=float.IsNaN(left)||float.IsInfinity(left)?0:left;
                ring.Right[p]=float.IsNaN(right)||float.IsInfinity(right)?0:right;
            }
            ring.Count+=frames;
        }
    }
    public float[] Read(int frames) {
        if(frames<1 || frames>4800) throw new ArgumentOutOfRangeException("frames");
        var mix=new float[frames*2];
        lock(gate) foreach(var ring in rings) {
            if(!ring.Primed) { if(ring.Count<Prefill) continue; ring.Primed=true; }
            int take=Math.Min(frames,ring.Count);
            for(int n=0;n<take;n++) {
                int p=(ring.Head+n)%Capacity; mix[n]+=ring.Left[p]; mix[frames+n]+=ring.Right[p];
            }
            ring.Head=(ring.Head+take)%Capacity; ring.Count-=take;
            if(take<frames) ring.Primed=false;
        }
        for(int n=0;n<mix.Length;n++) mix[n]=Math.Max(-1,Math.Min(1,mix[n]));
        return mix;
    }
    public void Clear(int index) { Index(index); lock(gate) { rings[index].Head=0; rings[index].Count=0; rings[index].Primed=false; } }
    public void ClearAll() { for(int n=0;n<4;n++) Clear(n); }
    internal int Queued(int index) { Index(index); lock(gate) return rings[index].Count; }
}

sealed class VirtualMicrophone : IDisposable {
    readonly AudioMixBuffer mix=new AudioMixBuffer();
    readonly Func<string,IPreviewPlayback> factory;
    CancellationTokenSource cancellation;
    Task worker;
    public volatile bool Running;
    public volatile string Error;
    public volatile float Peak;
    public bool Started { get { return worker!=null; } }
    public VirtualMicrophone(Func<string,IPreviewPlayback> factory=null) {
        this.factory=factory??(id=>new GstPreviewPlayback(AudioEndpoints.Sink(id)));
    }
    public void Start(string id) {
        if(worker!=null) throw new InvalidOperationException("請先停止上一個虛擬麥克風輸出。");
        AudioEndpoints.Sink(id); mix.ClearAll(); Error=null; Peak=0; Running=true;
        cancellation=new CancellationTokenSource(); var token=cancellation.Token;
        worker=Task.Run(async delegate {
            IPreviewPlayback player=null;
            try {
                player=factory(id); var clock=Stopwatch.StartNew(); long sent=0;
                while(!token.IsCancellationRequested) {
                    await Task.Delay(10,token);
                    // Derive the sample count from elapsed time, not the number
                    // of timer ticks (Windows scheduling may use 15.6 ms ticks).
                    long target=(long)(clock.Elapsed.TotalSeconds*AudioPcm.Rate);
                    int count=(int)Math.Min(4800,Math.Max(0,target-sent));
                    if(count==0) continue; sent=target;
                    var samples=mix.Read(count); float peak=0;
                    foreach(float value in samples) peak=Math.Max(peak,Math.Abs(value));
                    Peak=peak; player.Push(samples);
                }
            } catch(OperationCanceledException) { }
            catch(Exception) { Error="虛擬麥克風輸出失敗；請停止輸出、更新裝置清單後重試。"; }
            finally {
                Running=false; Peak=0;
                if(player!=null) { try { player.Push(new float[960]); } catch(Exception) {} try { player.Dispose(); } catch(Exception) {} }
                mix.ClearAll();
            }
        });
    }
    public void Push(int index,float[] samples) { if(Running) mix.Push(index,samples); }
    public void Clear(int index) { mix.Clear(index); }
    public async Task Stop() {
        Running=false;
        if(cancellation!=null) cancellation.Cancel();
        if(worker!=null) await worker;
        worker=null;
        if(cancellation!=null) { cancellation.Dispose(); cancellation=null; }
        mix.ClearAll(); Peak=0;
    }
    public void Dispose() { Stop().GetAwaiter().GetResult(); }
}
