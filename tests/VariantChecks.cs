using System;
using System.Reflection;
using System.Windows.Forms;

static class VariantChecks {
    [STAThread] static int Main(string[] args) {
        try {
            bool url=args[1]=="UrlAudio";
            var assembly=Assembly.LoadFile(System.IO.Path.GetFullPath(args[0]));
            foreach(string name in new[]{"HttpAudioStream","AudioMixOutput"})
                if((assembly.GetType(name)!=null)!=url) throw new Exception("Wrong type presence: "+name);
            var type=assembly.GetType("ScreenToOmt",true);
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            if((type.GetField("audioStreamUrl",flags)!=null)!=url) throw new Exception("Wrong URL control field");
            if((type.GetMethod("RefreshAudioStreamUrl",flags)!=null)!=url) throw new Exception("Wrong HTTP setup method");
            using(var form=(Form)Activator.CreateInstance(type,true)) {
                if(Contains(form,"開始音訊串流")!=url) throw new Exception("Wrong URL audio controls");
                if(!Contains(form,"傳送聲音") || !Contains(form,"放大預覽") || !Contains(form,"靜音"))
                    throw new Exception("Common input/audio controls missing");
                if(!form.Text.Contains(url?"網址音訊版":"標準版")) throw new Exception("Variant title missing");
            }
            Console.WriteLine("PASS: "+args[1]+" executable types, controls, title and common audio/preview");
            return 0;
        } catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    static bool Contains(Control parent,string text) {
        if(parent.Text==text) return true;
        foreach(Control child in parent.Controls) if(Contains(child,text)) return true;
        return false;
    }
}
