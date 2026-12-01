using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

sealed class SmartViewSession {
    const string PackageName="WirelessScreenToOMT.MiracastReceiver";
    public readonly PipeSecurity Security;
    readonly string controlName="LOCAL\\WirelessScreenControl-"+Guid.NewGuid().ToString("N");
    readonly NamedPipeServerStream control;
    readonly InputChannel input;
    Task reader;
    StreamWriter writer;
    volatile bool stopping;
    public volatile string Status="正在開啟 Smart View 接收器";
    [DllImport("userenv.dll",CharSet=CharSet.Unicode)] static extern int DeriveAppContainerSidFromAppContainerName(string name,out IntPtr sid);
    [DllImport("advapi32.dll")] static extern IntPtr FreeSid(IntPtr sid);

    public SmartViewSession(InputChannel channel) {
        input=channel;
        string family=FindPackageFamily();
        IntPtr sid;
        if(DeriveAppContainerSidFromAppContainerName(family,out sid)!=0) throw new Exception("無法識別 Smart View 接收元件。");
        try {
            Security=new PipeSecurity();
            Security.SetAccessRuleProtection(true,false);
            Security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
            Security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(sid),PipeAccessRights.ReadWrite|PipeAccessRights.Synchronize,AccessControlType.Allow));
            // Only this package and the current user can access the two random
            // local pipes. The low label permits the package's sandbox token.
            Security.SetSecurityDescriptorSddlForm("S:(ML;;NW;;;LW)",AccessControlSections.Audit);
        } finally { FreeSid(sid); }
        control=new NamedPipeServerStream(controlName,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,4096,Security);
    }
    static string FindPackageFamily() {
        var info=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"WindowsPowerShell","v1.0","powershell.exe")) {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
            Arguments="-NoProfile -NonInteractive -Command \"Get-AppxPackage -Name '"+PackageName+"' | Select-Object -First 1 -ExpandProperty PackageFamilyName\""
        };
        using(var process=Process.Start(info)) {
            if(!process.WaitForExit(10000)) { process.Kill(); throw new Exception("檢查 Smart View 接收元件逾時。"); }
            string family=process.StandardOutput.ReadToEnd().Trim();
            if(process.ExitCode!=0 || !family.StartsWith(PackageName+"_",StringComparison.Ordinal) || family.Length>128)
                throw new Exception("請先依 docs/SMART_VIEW.md 安裝 Smart View 接收元件，再選直接接收。");
            foreach(char c in family) if(!char.IsLetterOrDigit(c) && c!='.' && c!='_' && c!='-') throw new Exception("無效的接收元件識別。");
            return family;
        }
    }
    public void Start() {
        reader=Task.Run(async delegate {
            try {
                var connection=control.BeginWaitForConnection(null,null);
                var clock=Stopwatch.StartNew();
                while(!stopping && !connection.AsyncWaitHandle.WaitOne(100))
                    if(clock.Elapsed.TotalSeconds>=30) throw new IOException("接收元件未能啟動，請確認已完成安裝。");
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
                    }
                }
                if(!stopping && input.Error==null) { input.Error="Smart View 接收元件已結束"; input.MarkDisconnected(); }
            } catch(Exception ex) { if(!stopping) { input.Error=ex.Message; input.MarkDisconnected(); } }
            await Task.FromResult(0);
        });
        string uri="wstosmartview://start?pipe="+Uri.EscapeDataString(input.PipeName)+"&control="+Uri.EscapeDataString(controlName)+
            "&name="+Uri.EscapeDataString(input.Name)+"&width="+input.Width+"&height="+input.Height+"&fps="+input.Fps;
        Process.Start(new ProcessStartInfo(uri) { UseShellExecute=true });
    }
    public async Task Stop() {
        stopping=true;
        try { if(writer!=null) writer.WriteLine("STOP"); } catch(IOException) {} catch(ObjectDisposedException) {}
        // The helper closes its video pipe, restores its temporary receiver
        // settings and exits when it reads STOP or loses this control pipe.
        if(reader!=null) await Task.WhenAny(reader,Task.Delay(1500));
        control.Dispose();
        if(reader!=null) { await reader; reader=null; }
    }
}
