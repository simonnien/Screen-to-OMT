using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

sealed class SmartViewSession {
    public readonly PipeSecurity Security;
    readonly string controlName="LOCAL\\WirelessScreenControl-"+Guid.NewGuid().ToString("N");
    readonly NamedPipeServerStream control;
    readonly InputChannel input;
    readonly string helperPath;
    readonly string performancePath;
    Process process;
    public uint ProcessId { get { return process==null?0:(uint)process.Id; } }
    Task reader;
    StreamWriter writer;
    volatile bool stopping;
    public volatile string Status="正在開啟 Smart View 接收器";

    public SmartViewSession(InputChannel channel,string root) {
        input=channel;
        performancePath=Path.Combine(root,"state","smartview-performance-"+input.Index+".log");
        helperPath=Path.Combine(root,"vendor","smartview","SmartViewReceiver.exe");
        if(!File.Exists(helperPath)) helperPath=Path.Combine(root,"dist","SmartViewReceiver","SmartViewReceiver.exe");
        if(!File.Exists(helperPath)) throw new IOException("找不到 Smart View 接收元件，詳見 docs/SMART_VIEW.md。");
        Security=CreatePipeSecurity();
        control=CreatePipe(controlName,PipeDirection.InOut,4096,Security);
    }
    internal static PipeSecurity CreatePipeSecurity() {
        var security=new PipeSecurity();
        security.SetAccessRuleProtection(true,false);
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
        return security;
    }
    internal static NamedPipeServerStream CreatePipe(string name,PipeDirection direction,int capacity,PipeSecurity security) {
        return new NamedPipeServerStream(name,direction,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,capacity,capacity,security);
    }
    public void Start(IntPtr job) {
        reader=Task.Run(async delegate {
            try {
                var connection=control.BeginWaitForConnection(null,null);
                var clock=Stopwatch.StartNew();
                while(!stopping && !connection.AsyncWaitHandle.WaitOne(100))
                                        if(clock.Elapsed.TotalSeconds>=15 || (process!=null && process.HasExited)) throw new IOException("Smart View 接收元件無法啟動，請確認使用最新版元件。");
                if(stopping) return;
                control.EndWaitForConnection(connection);
                writer=new StreamWriter(control,new UTF8Encoding(false),1024,true) { AutoFlush=true };
                using(var lines=new StreamReader(control,Encoding.UTF8,false,1024,true)) {
                    while(!stopping) {
                        // Bound helper messages; no device names or logs are
                        // required by the IPC protocol.
                        var text=new StringBuilder(); int value;
                        while((value=lines.Read())>=0 && value!='\n') {
                            if(text.Length>=256) throw new IOException("接收元件訊息過長。");
                            if(value!='\r') text.Append((char)value);
                        }
                        if(value<0) break;
                        string line=text.ToString();
                        if(line=="LISTENING") Status="Smart View 中選「"+input.Name+"」";
                        else if(line.StartsWith("PIN:",StringComparison.Ordinal)) Status="手機配對 PIN："+line.Substring(4);
                        else if(line=="CONNECTED") Status="已連線，等待畫面";
                        else if(line=="DISCONNECTED") { input.MarkDisconnected(); Status="已斷線，等待重新連線"; }
                        else if(line.StartsWith("ERROR:",StringComparison.Ordinal)) { input.Error="Smart View："+line.Substring(6); input.MarkDisconnected(); }
                        else if(line.StartsWith("STATS:",StringComparison.Ordinal)) {
                            try { File.AppendAllText(performancePath,DateTime.UtcNow.ToString("o")+" "+line+Environment.NewLine); }
                            catch(IOException) {} catch(UnauthorizedAccessException) {}
                        }
                    }
                }
                if(!stopping && input.Error==null) { input.Error="Smart View 接收元件已結束"; input.MarkDisconnected(); }
            } catch(Exception ex) { if(!stopping) { input.Error=ex.Message; input.MarkDisconnected(); } }
            await Task.FromResult(0);
        });
        var info=new ProcessStartInfo(helperPath) {
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(helperPath),
            Arguments="--pipe "+input.PipeName+" --control "+controlName+" --name \""+input.Name+"\" --width "+input.Width+" --height "+input.Height+" --fps "+input.Fps+
                " --follow "+(input.FollowAspect?"1":"0")+" --audio "+(input.AudioEnabled && Environment.OSVersion.Version.Build>=20348?"1":"0")
        };
        process=Process.Start(info);
        if(!Native.AssignProcessToJobObject(job,process.Handle)) {
            process.Kill(); throw new IOException("無法管理 Smart View 接收元件。");
        }
    }
    public async Task Stop() {
        stopping=true;
        try { if(writer!=null) writer.WriteLine("STOP"); } catch(IOException) {} catch(ObjectDisposedException) {}
        // The helper closes its video pipe, restores its temporary receiver
        // settings and exits when it reads STOP or loses this control pipe.
        if(reader!=null) await Task.WhenAny(reader,Task.Delay(1500));
        control.Dispose();
        if(reader!=null) { await reader; reader=null; }
        if(process!=null) {
            try {
                bool exited=await Task.Run(()=>process.WaitForExit(5000));
                if(!exited) process.Kill();
            } catch(InvalidOperationException) {} finally { process.Dispose(); process=null; }
        }
    }
}
