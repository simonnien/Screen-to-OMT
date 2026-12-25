using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

static class AirPlayStartupChecks {
    static int Main(string[] args) {
        try { Run(args[0]).GetAwaiter().GetResult(); return 0; }
        catch(Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
    static async Task Run(string root) {
        Video.Configure(root);
        var job=Native.CreateJobObject(IntPtr.Zero,null); var limits=new Native.JobLimits(); limits.Basic.Flags=0x2000;
        if(job==IntPtr.Zero || !Native.SetInformationJobObject(job,9,ref limits,(uint)Marshal.SizeOf(typeof(Native.JobLimits)))) throw new Exception("Cannot create test process job");
        ReceiverArgumentsLease lease=null; InputChannel input=null;
        try {
            lease=new ReceiverArgumentsLease(root);
            input=new InputChannel(root,0,"","AirPlay Startup Check",960,540,30) {AudioEnabled=true};
            input.Start(true,job); bool listening=false;
            for(int n=0;n<100;n++) {
                await Task.Delay(100);
                if(input.Error!=null) throw new Exception(input.Error);
                if(input.Receiver.HasExited) throw new Exception("AirPlay receiver exited before listening");
                listening=IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(p=>p.Port==input.AirPlayBasePort+1);
                if(listening) break;
            }
            if(!listening) throw new Exception("AirPlay receiver did not open its control socket");
            await Task.Delay(500);
            if(input.Error!=null) throw new Exception(input.Error);
            Console.WriteLine("PASS: real AirPlay receiver with audio enabled is listening on fallback block "+input.AirPlayBasePort+"-"+(input.AirPlayBasePort+2));
        } finally {
            try { if(input!=null) input.Stop().GetAwaiter().GetResult(); }
            finally { if(lease!=null) lease.Restore(); Native.CloseHandle(job); }
        }
    }
}
