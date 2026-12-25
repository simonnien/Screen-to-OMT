using System;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

static class BlackFrameChecks {
    static void Expect(IntPtr rx,int width,int height,int luminance) {
        for(int attempt=0;attempt<80;attempt++) {
            IntPtr p=Native.omt_receive(rx,2,50); if(p==IntPtr.Zero) continue;
            var frame=(Frame)Marshal.PtrToStructure(p,typeof(Frame));
            if(frame.Width!=width || frame.Height!=height) throw new Exception("Wrong dimensions");
            if(Math.Abs(Marshal.ReadByte(frame.Data,1)-luminance)<6) return;
        }
        throw new Exception("Expected luminance "+luminance);
    }
    static NamedPipeClientStream Connect(InputChannel input) {
        var pipe=new NamedPipeClientStream(".",input.PipeName,PipeDirection.Out);
        pipe.Connect(5000); return pipe;
    }
    static void Write(NamedPipeClientStream pipe,int width,int height,int luminance) {
        byte[] data=Video.Black(width,height);
        for(int p=1;p<data.Length;p+=2) data[p]=(byte)luminance;
        pipe.Write(data,0,data.Length); pipe.Flush();
    }
    static int Main(string[] args) {
        try { Run(args.Length>0?args[0]:AppDomain.CurrentDomain.BaseDirectory).GetAwaiter().GetResult(); return 0; }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static async Task Run(string root) {
        CheckAirPlayPorts();
        CheckDirectPipePermissions();
        Video.Configure(root);
        foreach(int width in new[]{960,1280,1920}) {
            int height=width*9/16;
            var first=new InputChannel(root,80,"","Black test",width,height,60);
            var second=new InputChannel(root,81,"","Other input",960,540,30);
            first.Start(false,IntPtr.Zero); second.Start(false,IntPtr.Zero);
            IntPtr rx=first.Output.OpenReceiver(),other=second.Output.OpenReceiver();
            NamedPipeClientStream a=null,b=null;
            try {
                a=Connect(first); b=Connect(second);
                // Wait for OMT receiver handshakes before sending a one-off static frame.
                Expect(rx,width,height,16); Expect(other,960,540,16);
                Write(a,width,height,170); Write(b,960,540,90);
                Expect(rx,width,height,170); Expect(other,960,540,90);
                // A static screen must remain visible while its pipe is open.
                await Task.Delay(350);
                lock(first.FrameLock) if(first.LastFrameTime<0) throw new Exception("Static screen cleared");
                a.Dispose(); a=null;
                Expect(rx,width,height,16);
                lock(second.FrameLock) if(second.LastFrameTime<0 || second.Latest[1]!=90) throw new Exception("Other input affected");
                // Reconnection must replace the idle black output immediately.
                a=Connect(first); Write(a,width,height,190); Expect(rx,width,height,190);
                // Stop with an open source: the receiver's final image is black.
                Task stop=first.Stop(); Expect(rx,width,height,16); await stop;
                Console.WriteLine("PASS "+width+"x"+height+": disconnect black, reconnect, final stop black, static image and other input preserved");
            } finally {
                if(a!=null) a.Dispose(); if(b!=null) b.Dispose();
                first.Stop().GetAwaiter().GetResult(); second.Stop().GetAwaiter().GetResult();
                Native.omt_receive_destroy(rx); Native.omt_receive_destroy(other);
            }
        }
        await CheckMaximum(root);
    }
    static void CheckAirPlayPorts() {
        if(AirPlayPorts.Select(0,p=>p==17800)!=17800 || AirPlayPorts.Select(3,p=>p==17830)!=17830)
            throw new Exception("AirPlay fallback selection lost input isolation");
        bool exhausted=false; try { AirPlayPorts.Select(0,p=>false); } catch(System.IO.IOException) { exhausted=true; }
        if(!exhausted) throw new Exception("Port exhaustion did not fail clearly");
        int first=AirPlayPorts.Select(0);
        var tcp=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Any,first+1);
        try {
            tcp.ExclusiveAddressUse=true; tcp.Start();
            if(AirPlayPorts.CanBind(first) || AirPlayPorts.Select(0)==first) throw new Exception("Occupied TCP port was selected");
        } finally { tcp.Stop(); }
        using(var udp=new System.Net.Sockets.UdpClient(first+2)) {
            if(AirPlayPorts.CanBind(first) || AirPlayPorts.Select(0)==first) throw new Exception("Occupied UDP port was selected");
        }
        if(!AirPlayPorts.CanBind(first)) throw new Exception("Probe leaked a bound socket");
        Console.WriteLine("PASS: AirPlay skips reserved/occupied TCP+UDP blocks and releases probes; usable base "+first);
    }
    static void CheckDirectPipePermissions() {
        var security=SmartViewSession.CreatePipeSecurity();
        var rules=security.GetAccessRules(true,true,typeof(SecurityIdentifier));
        if(rules.Count!=1 || !security.AreAccessRulesProtected) throw new Exception("Direct receiver pipe has unexpected access rules");
        foreach(PipeAccessRule rule in rules) {
            if(!rule.IdentityReference.Equals(WindowsIdentity.GetCurrent().User))
                throw new Exception("Direct pipe permits an unrelated identity");
        }
        string pipeName="LOCAL\\WirelessScreenControl-"+Guid.NewGuid().ToString("N");
        using(var server=SmartViewSession.CreatePipe(pipeName,PipeDirection.InOut,4096,security)) {
            var connected=server.BeginWaitForConnection(null,null);
            using(var client=new NamedPipeClientStream(".",pipeName,PipeDirection.InOut)) {
                client.Connect(2000); server.EndWaitForConnection(connected);
                client.WriteByte(42); client.Flush();
                if(server.ReadByte()!=42) throw new Exception("Direct LOCAL pipe did not transfer data");
            }
        }
        Console.WriteLine("PASS: protected LOCAL pipe creation, current-user-only ACL and IPC");
    }
    static async Task CheckMaximum(string root) {
        var input=new InputChannel(root,82,"","Maximum test",960,540,0);
        if(input.RequestedFps!=255) throw new Exception("Wrong AirPlay maximum request");
        input.Start(false,IntPtr.Zero);
        try {
            using(var pipe=Connect(input)) {
                byte[] frame=Video.Black(960,540); frame[1]=180;
                var clock=Stopwatch.StartNew();
                for(int i=0;i<240;i++) {
                    pipe.Write(frame,0,frame.Length); pipe.Flush();
                    while(clock.Elapsed.TotalSeconds<(i+1)/120.0) Thread.Sleep(1);
                }
                for(int i=0;i<100 && Interlocked.Read(ref input.Frames)<240;i++) await Task.Delay(10);
                long frames=Interlocked.Read(ref input.Frames);
                if(frames!=240 || input.OutputFps<=60) throw new Exception("Maximum mode did not preserve a >60fps synthetic source: "+frames+" frames, "+input.OutputFps+" metadata fps");
                Console.WriteLine("PASS maximum: all "+frames+" frames delivered; measured OMT rate "+input.OutputFps+" fps; AirPlay request 255");
            }
        } finally { input.Stop().GetAwaiter().GetResult(); }
    }
}
