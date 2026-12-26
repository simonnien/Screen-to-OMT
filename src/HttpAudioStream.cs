using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

// An ordinary local MP3 radio stream consumed by FreeShow's built-in Audio
// streams drawer. No virtual device, driver, or FreeShow modification is used.
sealed class HttpAudioStream : IPreviewPlayback {
    static class Lame {
        const string Dll="libmp3lame-0.dll";
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern IntPtr lame_init();
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern int lame_set_in_samplerate(IntPtr p,int n);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern int lame_set_out_samplerate(IntPtr p,int n);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern int lame_set_num_channels(IntPtr p,int n);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern int lame_set_brate(IntPtr p,int n);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern int lame_set_quality(IntPtr p,int n);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern int lame_set_bWriteVbrTag(IntPtr p,int n);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern int lame_set_disable_reservoir(IntPtr p,int n);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern int lame_init_params(IntPtr p);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern int lame_encode_buffer_ieee_float(IntPtr p,IntPtr left,IntPtr right,int samples,[Out] byte[] output,int length);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] internal static extern int lame_close(IntPtr p);
    }
    sealed class Client {
        public TcpClient Socket;
        public readonly BlockingCollection<byte[]> Queue=new BlockingCollection<byte[]>(8);
        public bool Ready;
    }
    readonly object gate=new object(),encoderGate=new object();
    readonly List<Client> clients=new List<Client>();
    readonly TcpListener listener;
    IntPtr encoder;
    volatile bool closed;
    public readonly int Port;
    public string Url { get { return "http://127.0.0.1:"+Port+"/audio.mp3"; } }
    public int Clients { get { lock(gate) { int count=0; foreach(var client in clients) if(client.Ready) count++; return count; } } }
    public bool Running { get { return !closed; } }
    static void Good(int value) { if(value<0) throw new IOException("無法設定 MP3 音訊編碼。"); }
    public HttpAudioStream(int requestedPort=19765) {
        try {
            encoder=Lame.lame_init(); if(encoder==IntPtr.Zero) throw new IOException("無法啟動 MP3 編碼。");
            Good(Lame.lame_set_in_samplerate(encoder,48000)); Good(Lame.lame_set_out_samplerate(encoder,48000));
            Good(Lame.lame_set_num_channels(encoder,2)); Good(Lame.lame_set_brate(encoder,192));
            Good(Lame.lame_set_quality(encoder,2)); Good(Lame.lame_set_bWriteVbrTag(encoder,0));
            // New listeners can decode immediately without a previous frame's reservoir.
            Good(Lame.lame_set_disable_reservoir(encoder,1)); Good(Lame.lame_init_params(encoder));
            if(requestedPort<0 || requestedPort>65435) throw new ArgumentOutOfRangeException("requestedPort");
            for(int attempt=0;attempt<100;attempt++) {
                var candidate=new TcpListener(IPAddress.Loopback,requestedPort==0?0:requestedPort+attempt);
                try { candidate.ExclusiveAddressUse=true; candidate.Start(8); listener=candidate; break; }
                catch(SocketException) { candidate.Stop(); }
            }
            if(listener==null) throw new IOException("找不到可用的本機音訊串流連接埠。");
            Port=((IPEndPoint)listener.LocalEndpoint).Port;
            Task.Run((Func<Task>)Accept);
        } catch { Dispose(); throw; }
    }
    async Task Accept() {
        while(!closed) {
            TcpClient socket;
            try { socket=await listener.AcceptTcpClientAsync(); }
            catch(ObjectDisposedException) { break; }
            catch(SocketException) { if(closed) break; continue; }
            var client=new Client {Socket=socket};
            lock(gate) {
                if(closed || clients.Count>=8) { socket.Close(); client.Queue.Dispose(); continue; }
                clients.Add(client);
            }
            StartClient(client);
        }
    }
    void StartClient(Client client) { Task.Run(()=>Serve(client)); }
    static void Reply(NetworkStream stream,string status,string headers="") {
        byte[] bytes=Encoding.ASCII.GetBytes("HTTP/1.0 "+status+"\r\nContent-Type: audio/mpeg\r\nCache-Control: no-store, no-cache\r\nAccess-Control-Allow-Origin: *\r\nAccess-Control-Allow-Headers: Range\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n"+headers+"\r\n");
        stream.Write(bytes,0,bytes.Length);
    }
    void Serve(Client client) {
        try {
            client.Socket.ReceiveTimeout=2500; client.Socket.SendTimeout=1000; client.Socket.SendBufferSize=4096; client.Socket.NoDelay=true;
            var stream=client.Socket.GetStream(); var header=new StringBuilder();
            while(header.Length<4096) {
                int next=stream.ReadByte(); if(next<0) return; header.Append((char)next);
                if(header.Length>=4 && header.ToString(header.Length-4,4)=="\r\n\r\n") break;
            }
            if(header.Length>=4096) { Reply(stream,"431 Request Header Fields Too Large","Content-Length: 0\r\n"); return; }
            var lines=header.ToString().Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            if(lines.Length==0) { Reply(stream,"400 Bad Request","Content-Length: 0\r\n"); return; }
            var line=lines[0].Split(' ');
            if(line.Length!=3) { Reply(stream,"400 Bad Request","Content-Length: 0\r\n"); return; }
            if(line[1].Split('?')[0]!="/audio.mp3") { Reply(stream,"404 Not Found","Content-Length: 0\r\n"); return; }
            if(line[0]=="OPTIONS") { Reply(stream,"204 No Content","Content-Length: 0\r\n"); return; }
            if(line[0]!="GET" && line[0]!="HEAD") { Reply(stream,"405 Method Not Allowed","Content-Length: 0\r\n"); return; }
            Reply(stream,"200 OK","icy-name: Screen to OMT\r\nicy-br: 192\r\n");
            if(line[0]=="HEAD") return;
            lock(gate) { if(closed) return; client.Ready=true; }
            foreach(byte[] packet in client.Queue.GetConsumingEnumerable()) stream.Write(packet,0,packet.Length);
        } catch(IOException) { }
        catch(SocketException) { }
        catch(ObjectDisposedException) { }
        finally {
            lock(gate) clients.Remove(client);
            client.Socket.Close(); client.Queue.Dispose();
        }
    }
    public void Push(float[] planar) {
        if(planar==null || planar.Length==0 || planar.Length%2!=0 || planar.Length>9600) throw new ArgumentException("Invalid stream PCM");
        byte[] encoded;
        lock(encoderGate) {
            if(closed) return;
            int count=planar.Length/2; var buffer=new byte[(int)(count*1.25)+7200];
            var pin=GCHandle.Alloc(planar,GCHandleType.Pinned); int written;
            try { written=Lame.lame_encode_buffer_ieee_float(encoder,pin.AddrOfPinnedObject(),IntPtr.Add(pin.AddrOfPinnedObject(),count*4),count,buffer,buffer.Length); }
            finally { pin.Free(); }
            if(written<0) throw new IOException("MP3 音訊編碼失敗。");
            if(written==0) return;
            encoded=new byte[written]; Buffer.BlockCopy(buffer,0,encoded,0,written);
        }
        lock(gate) foreach(var client in clients) {
            if(!client.Ready || client.Queue.IsAddingCompleted) continue;
            if(!client.Queue.TryAdd(encoded)) { byte[] old; client.Queue.TryTake(out old); client.Queue.TryAdd(encoded); }
        }
    }
    public void Dispose() {
        lock(encoderGate) {
            if(closed) return; closed=true;
            if(listener!=null) listener.Stop();
            if(encoder!=IntPtr.Zero) { Lame.lame_close(encoder); encoder=IntPtr.Zero; }
        }
        lock(gate) foreach(var client in clients) { client.Socket.Close(); client.Queue.CompleteAdding(); }
    }
}
