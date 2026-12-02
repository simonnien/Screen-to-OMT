using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

static class SmartViewSmoke {
    static int Main(string[] args) {
        try { Run(args[0]).GetAwaiter().GetResult(); return 0; }
        catch(Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
    static async Task Run(string root) {
        Video.Configure(root);
        IntPtr job=Native.CreateJobObject(IntPtr.Zero,null);
        var limits=new Native.JobLimits(); limits.Basic.Flags=0x2000;
        if(job==IntPtr.Zero || !Native.SetInformationJobObject(job,9,ref limits,(uint)Marshal.SizeOf(typeof(Native.JobLimits)))) throw new Exception("Job creation failed");
        var input=new InputChannel(root,90,"","Smart View Test",1280,720,60,true);
        try {
            input.Start(true,job);
            for(int attempt=0;attempt<180;attempt++) {
                if(input.Error!=null) throw new Exception(input.Error);
                if(input.SmartView.Status.StartsWith("Smart View 中選",StringComparison.Ordinal)) {
                    await Task.Delay(3000);
                    if(input.Error!=null) throw new Exception(input.Error);
                    Console.WriteLine("PASS: desktop Miracast listener ready, no registration or window capture");
                    return;
                }
                await Task.Delay(100);
            }
            throw new Exception("Miracast listener did not become ready: "+input.SmartView.Status);
        } finally { input.Stop().GetAwaiter().GetResult(); Native.CloseHandle(job); }
    }
}
