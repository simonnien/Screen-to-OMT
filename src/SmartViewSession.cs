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
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string text,uint revision,out IntPtr descriptor,out uint size);
    [DllImport("advapi32.dll",SetLastError=true)] static extern bool GetSecurityDescriptorSacl(IntPtr descriptor,out bool present,out IntPtr sacl,out bool defaulted);
    [DllImport("advapi32.dll")] static extern uint SetSecurityInfo(IntPtr handle,int type,uint information,IntPtr owner,IntPtr group,IntPtr dacl,IntPtr sacl);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);

    public SmartViewSession(InputChannel channel) {
        input=channel;
        string family=FindPackageFamily();
        IntPtr sid;
        if(DeriveAppContainerSidFromAppContainerName(family,out sid)!=0) throw new Exception("無法識別 Smart View 接收元件。");
        try {
            Security=CreatePipeSecurity(new SecurityIdentifier(sid));
        } finally { FreeSid(sid); }
        control=CreatePipe(controlName,PipeDirection.InOut,4096,Security);
    }
    internal static PipeSecurity CreatePipeSecurity(SecurityIdentifier packageSid) {
        var security=new PipeSecurity();
        security.SetAccessRuleProtection(true,false);
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,PipeAccessRights.FullControl,AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(packageSid,PipeAccessRights.ReadWrite|PipeAccessRights.Synchronize,AccessControlType.Allow));
        // Only this package and the current user can access the two random
        // local pipes. The low label permits the package's sandbox token.
        return security;
    }
    internal static NamedPipeServerStream CreatePipe(string name,PipeDirection direction,int capacity,PipeSecurity security) {
        var pipe=new NamedPipeServerStream(name,direction,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,capacity,capacity,security,
            HandleInheritability.None,PipeAccessRights.TakeOwnership);
        IntPtr descriptor=IntPtr.Zero;
        try {
            uint size; bool present,defaulted; IntPtr sacl;
            if(!ConvertStringSecurityDescriptorToSecurityDescriptor("S:(ML;;NW;;;LW)",1,out descriptor,out size) ||
                !GetSecurityDescriptorSacl(descriptor,out present,out sacl,out defaulted) || !present)
                throw new IOException("無法建立接收元件的管線標籤。");
            // LABEL_SECURITY_INFORMATION changes only the integrity label.
            // .NET's Audit setter requests SeSecurityPrivilege unnecessarily.
            uint result=SetSecurityInfo(pipe.SafePipeHandle.DangerousGetHandle(),6,0x10,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,sacl);
            if(result!=0) throw new IOException("無法設定接收管線標籤："+result);
            return pipe;
        } catch { pipe.Dispose(); throw; }
        finally { if(descriptor!=IntPtr.Zero) LocalFree(descriptor); }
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
