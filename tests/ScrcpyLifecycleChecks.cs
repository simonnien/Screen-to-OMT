using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
static class ScrcpyLifecycleChecks {
    static int Main(string[] args) {
        try { Run(args[0]).GetAwaiter().GetResult(); return 0; }
        catch(Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
    static async Task Run(string root) {
        string fixture=Path.Combine(root,"tests","bin","scrcpy-fixture");
        Directory.CreateDirectory(Path.Combine(fixture,"vendor","scrcpy"));
        File.Copy(Path.Combine(root,"tests","bin","FakeScrcpy.exe"),Path.Combine(fixture,"vendor","scrcpy","scrcpy.exe"),true);
        Video.Configure(root);
        IntPtr job=Native.CreateJobObject(IntPtr.Zero,null);
        var limits=new Native.JobLimits(); limits.Basic.Flags=0x2000;
        if(job==IntPtr.Zero || !Native.SetInformationJobObject(job,9,ref limits,(uint)Marshal.SizeOf(typeof(Native.JobLimits)))) throw new Exception("Cannot create test job");
        var first=new InputChannel(root,94,"","scrcpy fixture first",960,540,60);
        var second=new InputChannel(root,95,"","scrcpy fixture second",960,540,60,false,true);
        try {
            first.Scrcpy=new ScrcpySession(fixture,"USB001",960,540,60);
            second.Scrcpy=new ScrcpySession(fixture,"192.168.1.20:37123",960,540,60,true);
            first.CaptureHwnd=await first.Scrcpy.Start(job); second.CaptureHwnd=await second.Scrcpy.Start(job);
            if(first.CaptureHwnd==second.CaptureHwnd) throw new Exception("Inputs captured the same window");
            first.Start(true,job); second.Start(true,job);
            for(int i=0;i<150 && (Interlocked.Read(ref first.Frames)<3 || Interlocked.Read(ref second.Frames)<3);i++) {
                if(first.Error!=null || second.Error!=null) throw new Exception(first.Error??second.Error);
                if(first.Receiver.HasExited || second.Receiver.HasExited) throw new Exception("Capture process exited before producing frames");
                await Task.Delay(100);
            }
            if(first.Frames<3 || second.Frames<3) throw new Exception("Selected-window capture did not deliver frames");
            lock(first.FrameLock) if(first.Latest[(540/2*960+960/2)*2+1]<40) throw new Exception("Capture is black instead of fixture content");
            bool portrait=false,landscape=false;
            for(int i=0;i<70 && !(portrait && landscape);i++) {
                lock(second.FrameLock) {
                    portrait|=second.Width==720 && second.Height==960;
                    landscape|=second.Width==960 && second.Height==720;
                }
                await Task.Delay(100);
            }
            if(!portrait || !landscape) throw new Exception("Real window capture did not follow source rotation");
            Console.WriteLine("PASS: real Windows Graphics Capture + Python framed pipe follows portrait and landscape");
            var firstSession=first.Scrcpy;
            await first.Stop();
            if(!firstSession.HasExited) throw new Exception("Stopped session is still alive");
            long before=Interlocked.Read(ref second.Frames); await Task.Delay(700);
            if(second.Scrcpy.HasExited || Interlocked.Read(ref second.Frames)<=before) throw new Exception("Stopping one device interrupted the other");
            Console.WriteLine("PASS: owned scrcpy windows, USB/network selection, capture-to-OMT frames and independent process stop");
        } finally { first.Stop().GetAwaiter().GetResult(); second.Stop().GetAwaiter().GetResult(); Native.CloseHandle(job); }
    }
}
