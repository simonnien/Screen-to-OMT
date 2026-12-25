using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

static class AspectChecks {
    [DllImport("libgstreamer-1.0-0.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr gst_caps_from_string(string caps);
    [DllImport("libgstapp-1.0-0.dll",CallingConvention=CallingConvention.Cdecl)] static extern void gst_app_src_set_caps(IntPtr source,IntPtr caps);
    static void Assert(bool ok,string message) { if(!ok) throw new Exception(message); }
    static void Header(Stream output,int w,int h) {
        var bytes=System.Text.Encoding.ASCII.GetBytes("STO1"); output.Write(bytes,0,4);
        foreach(int value in new[]{w,h,w*h*2}) { bytes=BitConverter.GetBytes(value); output.Write(bytes,0,4); }
    }
    static void Bounds() {
        foreach(int width in new[]{0,3,1922,int.MaxValue}) {
            using(var stream=new MemoryStream()) {
                Header(stream,width,720); stream.Position=0;
                byte[] data=null; int w,h; bool rejected=false;
                try { new SourceFrames(stream,1920,false).Read(ref data,out w,out h); } catch(InvalidDataException) { rejected=true; }
                Assert(rejected,"Malformed dimensions accepted");
            }
        }
        using(var stream=new MemoryStream()) {
            Header(stream,640,480); stream.WriteByte(0); stream.Position=0;
            byte[] data=null; int w,h; bool rejected=false;
            try { new SourceFrames(stream,1920,false).Read(ref data,out w,out h); } catch(EndOfStreamException) { rejected=true; }
            Assert(rejected,"Truncated video accepted");
        }
        Console.WriteLine("PASS: bounded dimensions, odd-width rejection and truncated-frame rejection");
    }
    static async Task Wait(InputChannel input,int width,int height,long previous) {
        for(int n=0;n<100;n++) {
            lock(input.FrameLock) if(input.Frames>previous && input.Width==width && input.Height==height && input.Latest.Length==width*height*2) return;
            if(input.Error!=null) throw new Exception(input.Error);
            await Task.Delay(30);
        }
        throw new Exception("No frame at "+width+"x"+height+"; got "+input.Width+"x"+input.Height);
    }
    static void ExpectOmt(IntPtr receiver,int width,int height,int y) {
        for(int n=0;n<150;n++) {
            var pointer=Native.omt_receive(receiver,2,25); if(pointer==IntPtr.Zero) continue;
            var frame=(Frame)Marshal.PtrToStructure(pointer,typeof(Frame));
            if(frame.Width==width && frame.Height==height && Math.Abs(Marshal.ReadByte(frame.Data,1)-y)<8) {
                Assert(Math.Abs(frame.AspectRatio-(float)width/height)<.001,"Wrong OMT aspect ratio"); return;
            }
        }
        throw new Exception("OMT did not deliver "+width+"x"+height+" luminance "+y);
    }
    static int Main(string[] args) {
        try { Run(args[0]).GetAwaiter().GetResult(); return 0; } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
    static async Task Run(string root) {
        Bounds(); Video.Configure(root); Native.gst_init(IntPtr.Zero,IntPtr.Zero);
        // Exercise the exact AirPlay GDP sink with live GStreamer caps changes,
        // including oversized source downscaling and stride-padded even widths.
        var input=new InputChannel(root,94,"","Aspect checks",1280,720,60,false,true);
        input.Start(false,IntPtr.Zero); IntPtr receiver=input.Output.OpenReceiver(),pipeline=IntPtr.Zero,source=IntPtr.Zero;
        try {
            IntPtr error;
            pipeline=Native.gst_parse_launch("appsrc name=video_source is-live=true format=time ! "+input.Sink(),out error);
            if(error!=IntPtr.Zero) throw new Exception("GStreamer: "+Marshal.PtrToStringAnsi(Marshal.ReadIntPtr(error,8)));
            source=Native.gst_bin_get_by_name(pipeline,"video_source"); Native.gst_element_set_state(pipeline,4);
            await Task.Delay(500); ExpectOmt(receiver,1280,720,16);
            foreach(var size in new[]{new[]{640,480},new[]{480,640},new[]{640,360},new[]{642,480},new[]{1920,1440},new[]{1080,1920}}) {
                int w=size[0],h=size[1],stride=(w*2+3)&~3;
                var caps=gst_caps_from_string("video/x-raw,format=UYVY,width="+w+",height="+h+",framerate=60/1,pixel-aspect-ratio=1/1");
                gst_app_src_set_caps(source,caps); Native.gst_mini_object_unref(caps);
                byte[] data=new byte[stride*h]; for(int p=0;p<data.Length;p+=2) { data[p]=128; data[p+1]=170; }
                int ow=w,oh=h; if(Math.Max(w,h)>1280) { ow=(w*1280/Math.Max(w,h))/2*2; oh=h*1280/Math.Max(w,h); }
                long previous=input.Frames;
                for(int n=0;n<8;n++) {
                    var buffer=Native.gst_buffer_new_allocate(IntPtr.Zero,(UIntPtr)data.Length,IntPtr.Zero);
                    Native.gst_buffer_fill(buffer,UIntPtr.Zero,data,(UIntPtr)data.Length);
                    Assert(Native.gst_app_src_push_buffer(source,buffer)==0,"GStreamer rejected frame"); await Task.Delay(20);
                }
                await Wait(input,ow,oh,previous); ExpectOmt(receiver,ow,oh,170);
                Console.WriteLine("PASS: live GDP + OMT "+w+"x"+h+" -> "+ow+"x"+oh);
            }
            int lastWidth=input.Width,lastHeight=input.Height;
            Native.gst_element_set_state(pipeline,1); ExpectOmt(receiver,lastWidth,lastHeight,16);
            Console.WriteLine("PASS: disconnect black retains last rotated format");
        } finally {
            if(pipeline!=IntPtr.Zero) { Native.gst_element_set_state(pipeline,1); Native.gst_object_unref(pipeline); }
            if(source!=IntPtr.Zero) Native.gst_object_unref(source);
            input.Stop().GetAwaiter().GetResult(); Native.omt_receive_destroy(receiver);
        }
        // Window capture / native Smart View use framed local UYVY, with raw
        // legacy transport retained when fixed 16:9 is selected.
        input=new InputChannel(root,95,"","Framed checks",1280,720,60,false,true); input.CaptureHwnd=new IntPtr(1); input.Start(false,IntPtr.Zero);
        receiver=input.Output.OpenReceiver();
        try {
            using(var pipe=new NamedPipeClientStream(".",input.PipeName,PipeDirection.Out)) {
                pipe.Connect(5000); await Task.Delay(500); ExpectOmt(receiver,1280,720,16);
                foreach(var size in new[]{new[]{960,1280},new[]{1280,960},new[]{720,1280}}) {
                    long previous=input.Frames; Header(pipe,size[0],size[1]); byte[] frame=Video.Black(size[0],size[1]); for(int p=1;p<frame.Length;p+=2) frame[p]=180;
                    pipe.Write(frame,0,frame.Length); pipe.Flush(); await Wait(input,size[0],size[1],previous); ExpectOmt(receiver,size[0],size[1],180);
                }
                var stop=input.Stop(); ExpectOmt(receiver,720,1280,16); await stop;
            }
            Console.WriteLine("PASS: framed source rotates on one OMT receiver; final black retains aspect");
        } finally { input.Stop().GetAwaiter().GetResult(); Native.omt_receive_destroy(receiver); }
    }
}
