using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
static class WindowSources {
    public sealed class WindowChoice {
        public IntPtr Handle; public string Title;
        public override string ToString() { return Title; }
    }
    delegate bool EnumCallback(IntPtr window,IntPtr parameter);
    [DllImport("user32")] static extern bool EnumWindows(EnumCallback callback,IntPtr parameter);
    [DllImport("user32")] static extern bool EnumChildWindows(IntPtr parent,EnumCallback callback,IntPtr parameter);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int count);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    static string WindowProcess(IntPtr window) {
        uint id; GetWindowThreadProcessId(window,out id);
        try { using(var process=Process.GetProcessById((int)id)) return process.ProcessName; }
        catch(ArgumentException) { return ""; }
        catch(InvalidOperationException) { return ""; }
        catch(System.ComponentModel.Win32Exception) { return ""; }
    }
    static bool ProjectionProcess(string process) {
        return process.Equals("Receiver",StringComparison.OrdinalIgnoreCase) ||
            process.Equals("WirelessDisplay",StringComparison.OrdinalIgnoreCase) ||
            process.IndexOf("PPIProjection",StringComparison.OrdinalIgnoreCase)>=0;
    }
    static bool ProjectionTitle(string title) {
        return title.Contains("連線") || title.Contains("連接") || title.Contains("连接") ||
            title.Contains("無線顯示器") || title.Contains("无线显示器") ||
            title.IndexOf("Connect",StringComparison.OrdinalIgnoreCase)>=0 ||
            title.IndexOf("Wireless Display",StringComparison.OrdinalIgnoreCase)>=0;
    }
    public static System.Collections.Generic.List<WindowChoice> GetReceiverWindows(IntPtr excludedWindow,bool showAll) {
        var result=new System.Collections.Generic.List<WindowChoice>();
        EnumWindows(delegate(IntPtr window,IntPtr unused) {
            if(window==excludedWindow || !IsWindowVisible(window)) return true;
            var title=new StringBuilder(512); GetWindowText(window,title,512);
            string process=WindowProcess(window);
            bool receiver=ProjectionProcess(process) || ProjectionTitle(title.ToString());
            // UWP can put the receiver inside ApplicationFrameHost and change
            // the outer caption to the connected device's name. Check children.
            if(!receiver && process.Equals("ApplicationFrameHost",StringComparison.OrdinalIgnoreCase)) {
                EnumChildWindows(window,delegate(IntPtr child,IntPtr ignored) {
                    if(ProjectionProcess(WindowProcess(child))) { receiver=true; return false; }
                    return true;
                },IntPtr.Zero);
            }
            if(receiver || (showAll && title.Length>0)) {
                string text=title.Length>0?title.ToString():"未命名接收視窗";
                result.Add(new WindowChoice { Handle=window, Title=text+"（"+process+"）" });
            }
            return true;
        },IntPtr.Zero);
        return result;
    }
    public static void ValidatePassword(string password) {
        if(password.Length<8 || password.Length>64) throw new ArgumentException("密碼請設定為 8–64 位。");
        foreach(char c in password) if(c<33 || c>126 || c=='"' || c=='\\') throw new ArgumentException("密碼可使用英數及符號，但不能含空格、雙引號或反斜線。");
    }
}
