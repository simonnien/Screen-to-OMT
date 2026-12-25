using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

sealed class ScrcpySession {
    readonly string executable,serial;
    readonly int width,height,fps;
    readonly bool followAspect;
    Process process;
    public ScrcpySession(string root,string device,int outputWidth,int outputHeight,int rate,bool autoAspect=false) {
        followAspect=autoAspect;
        AdbClient.ValidateSerial(device);
        executable=Path.Combine(root,"vendor","scrcpy","scrcpy.exe"); serial=device; width=outputWidth; height=outputHeight; fps=rate;
    }
    internal static string Arguments(string serial,string title,int width,int height,int fps,bool followAspect=false) {
        AdbClient.ValidateSerial(serial);
        if(!System.Text.RegularExpressions.Regex.IsMatch(title,@"\AWSO-[a-f0-9]{32}\z") ||
            !((width==960 && height==540)||(width==1280 && height==720)||(width==1920 && height==1080)) || (fps!=0 && fps!=30 && fps!=60))
            throw new ArgumentException("Invalid scrcpy capture settings");
        return "--serial="+serial+" --window-title="+title+" --window-borderless"+(followAspect?"":" --window-width="+width+" --window-height="+height)+
            " --max-size="+width+" --video-codec=h264 --video-bit-rate=12M --no-audio --no-control"+(fps==0?"":" --max-fps="+fps);
    }
    public bool HasExited { get { try { return process==null || process.HasExited; } catch(InvalidOperationException) { return true; } } }
    public async Task<IntPtr> Start(IntPtr job) {
        if(!File.Exists(executable)) throw new IOException("缺少 scrcpy 元件，請放入 vendor/scrcpy。");
        string title="WSO-"+Guid.NewGuid().ToString("N");
        process=new Process { StartInfo=new ProcessStartInfo(executable,Arguments(serial,title,width,height,fps,followAspect)) {
            WorkingDirectory=Path.GetDirectoryName(executable),UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true } };
        process.StartInfo.EnvironmentVariables["ADB"]=Path.Combine(Path.GetDirectoryName(executable),"adb.exe");
        // Drain output without saving device identifiers or screen information.
        process.OutputDataReceived+=delegate {}; process.ErrorDataReceived+=delegate {};
        process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine();
        if(!Native.AssignProcessToJobObject(job,process.Handle)) { process.Kill(); throw new IOException("無法管理 scrcpy 接收程序。"); }
        for(int attempt=0;attempt<150;attempt++) {
            if(HasExited) throw new IOException("scrcpy 未能開啟畫面，請解鎖手機、確認偵錯授權，再更新裝置清單。");
            foreach(var window in WindowSources.GetReceiverWindows(IntPtr.Zero,true))
                if(window.Title.StartsWith(title+"（",StringComparison.Ordinal)) return window.Handle;
            await Task.Delay(100);
        }
        throw new IOException("等待 scrcpy 畫面逾時，請確認手機已授權。");
    }
    public async Task Stop() {
        if(process==null) return;
        try {
            if(!process.HasExited) { process.CloseMainWindow(); if(!await Task.Run(()=>process.WaitForExit(2000))) { process.Kill(); await Task.Run(()=>process.WaitForExit(3000)); } }
        } catch(InvalidOperationException) {} finally { process.Dispose(); process=null; }
    }
}
