using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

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

sealed class AudioMixOutput : IDisposable {
    readonly AudioMixBuffer mix=new AudioMixBuffer();
    CancellationTokenSource cancellation;
    Task worker;
    public volatile bool Running;
    public volatile string Error;
    public volatile float Peak;
    public bool Started { get { return worker!=null; } }
    public void StartStream(Func<IPreviewPlayback> open) {
        if(worker!=null) throw new InvalidOperationException("請先停止上一個音訊輸出。");
        mix.ClearAll(); Error=null; Peak=0; Running=true;
        cancellation=new CancellationTokenSource(); var token=cancellation.Token;
        worker=Task.Run(async delegate {
            IPreviewPlayback player=null;
            try {
                player=open(); var clock=Stopwatch.StartNew(); long sent=0;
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
            catch(Exception) { Error="音訊串流輸出失敗；請停止後重試，或確認程式資料夾包含 MP3 元件。"; }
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
