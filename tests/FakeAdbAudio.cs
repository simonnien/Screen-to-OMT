using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

// Host-only fixture for the exact scrcpy 5.0.1 raw audio transport.
static class FakeAdbAudio {
    static int Main(string[] args) {
        try {
            string portFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"fixture-port.txt");
            if(args.Length<3) return 1;
            if(args[2]=="push") return 0;
            if(args[2]=="forward") {
                if(args[3]=="--remove") { if(File.Exists(portFile)) File.Delete(portFile); return 0; }
                var reservation=new TcpListener(IPAddress.Loopback,0); reservation.Start(); int port=((IPEndPoint)reservation.LocalEndpoint).Port; reservation.Stop();
                File.WriteAllText(portFile,port.ToString()); Console.WriteLine(port); return 0;
            }
            if(args[2]=="shell" && args[3]=="rm") return 0;
            if(args[2]!="shell" || Array.IndexOf(args,"audio_codec=raw")<0 || Array.IndexOf(args,"video=false")<0 || Array.IndexOf(args,"5.0.1")<0) return 2;
            var listener=new TcpListener(IPAddress.Loopback,int.Parse(File.ReadAllText(portFile))); listener.Start();
            using(var client=listener.AcceptTcpClient()) {
                listener.Stop(); var stream=client.GetStream(); stream.Write(new byte[]{0,0,114,97,119},0,5);
                var packet=new byte[12+1920]; packet[10]=7; packet[11]=128;
                for(int n=12;n<packet.Length;n+=4) { packet[n+1]=64; packet[n+3]=224; }
                while(true) { stream.Write(packet,0,packet.Length); Thread.Sleep(10); }
            }
        } catch(IOException) { return 0; } catch(SocketException) { return 0; }
    }
}
