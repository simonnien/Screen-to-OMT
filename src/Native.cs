using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[StructLayout(LayoutKind.Sequential)]
struct Frame {
    public int Type; public long Timestamp; public int Codec, Width, Height, Stride, Flags, FrameRateN, FrameRateD;
    public float AspectRatio; public int ColorSpace, SampleRate, Channels, SamplesPerChannel;
    public IntPtr Data; public int DataLength; public IntPtr CompressedData; public int CompressedLength;
    public IntPtr FrameMetadata; public int FrameMetadataLength;
}
static class Native {
    [DllImport("libomt",CallingConvention=CallingConvention.Cdecl)] public static extern void omt_setloggingfilename(string filename);
    [DllImport("libgstreamer-1.0-0.dll",CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr gst_element_get_bus(IntPtr element);
    [DllImport("libgstreamer-1.0-0.dll",CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr gst_bus_timed_pop_filtered(IntPtr bus,ulong timeout,int types);
    [DllImport("libgstreamer-1.0-0.dll",CallingConvention=CallingConvention.Cdecl)] public static extern void gst_mini_object_unref(IntPtr value);
    [DllImport("libglib-2.0-0.dll",CallingConvention=CallingConvention.Cdecl)] public static extern void g_error_free(IntPtr error);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint processId);
    [StructLayout(LayoutKind.Sequential)] public struct BasicJob { public long A,B; public uint Flags; public UIntPtr Min,Max; public uint Processes; public UIntPtr Affinity; public uint Priority,Scheduling; }
    [StructLayout(LayoutKind.Sequential)] public struct IoCounters { public ulong A,B,C,D,E,F; }
    [StructLayout(LayoutKind.Sequential)] public struct JobLimits { public BasicJob Basic; public IoCounters Io; public UIntPtr A,B,C,D; }
    [DllImport("kernel32", CharSet=CharSet.Unicode)] public static extern IntPtr CreateJobObject(IntPtr attributes,string name);
    [DllImport("kernel32")] public static extern bool SetInformationJobObject(IntPtr job,int kind,ref JobLimits limits,uint length);
    [DllImport("kernel32")] public static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
    [DllImport("kernel32")] public static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32", CharSet=CharSet.Unicode)] public static extern bool SetDllDirectory(string path);
    [DllImport("libomt", CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr omt_send_create(string name, int quality);
    [DllImport("libomt", CallingConvention=CallingConvention.Cdecl)] public static extern void omt_send_destroy(IntPtr sender);
    [DllImport("libomt", CallingConvention=CallingConvention.Cdecl)] public static extern int omt_send(IntPtr sender, ref Frame frame);
    [DllImport("libomt", CallingConvention=CallingConvention.Cdecl)] public static extern int omt_send_getaddress(IntPtr sender, StringBuilder address, int length);
    [DllImport("libomt", CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr omt_receive_create(string address, int types, int format, int flags);
    [DllImport("libomt", CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr omt_receive(IntPtr receiver, int types, int timeout);
    [DllImport("libomt", CallingConvention=CallingConvention.Cdecl)] public static extern void omt_receive_destroy(IntPtr receiver);
    [DllImport("libgstreamer-1.0-0.dll", CallingConvention=CallingConvention.Cdecl)] public static extern void gst_init(IntPtr argc, IntPtr argv);
    [DllImport("libgstreamer-1.0-0.dll", CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr gst_parse_launch(string description, out IntPtr error);
    [DllImport("libgstreamer-1.0-0.dll", CallingConvention=CallingConvention.Cdecl)] public static extern int gst_element_set_state(IntPtr element, int state);
    [DllImport("libgstreamer-1.0-0.dll", CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr gst_bin_get_by_name(IntPtr bin, string name);
    [DllImport("libgstreamer-1.0-0.dll", CallingConvention=CallingConvention.Cdecl)] public static extern IntPtr gst_buffer_new_allocate(IntPtr allocator, UIntPtr size, IntPtr parameters);
    [DllImport("libgstreamer-1.0-0.dll", CallingConvention=CallingConvention.Cdecl)] public static extern UIntPtr gst_buffer_fill(IntPtr buffer, UIntPtr offset, byte[] data, UIntPtr size);
    [DllImport("libgstapp-1.0-0.dll", CallingConvention=CallingConvention.Cdecl)] public static extern int gst_app_src_push_buffer(IntPtr source, IntPtr buffer);
    [DllImport("libgstreamer-1.0-0.dll", CallingConvention=CallingConvention.Cdecl)] public static extern void gst_object_unref(IntPtr value);
}

