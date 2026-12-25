using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

static class PreviewChecks {
    [STAThread] static int Main() {
        try { Run(); return 0; }
        catch(Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
    static void Run() {
        var aspectRow=new InputRow(0); aspectRow.Aspect.SelectedIndex=1;
        aspectRow.InspectImage(); Application.DoEvents();
        aspectRow.SetImage(new Bitmap(480,640)); Application.DoEvents();
        if(aspectRow.Viewer.ClientSize.Width>=aspectRow.Viewer.ClientSize.Height) throw new Exception("Portrait preview window did not follow source");
        aspectRow.Viewer.ToggleFullscreen(); Rectangle fullscreenBounds=aspectRow.Viewer.Bounds;
        aspectRow.SetImage(new Bitmap(800,600)); Application.DoEvents();
        if(aspectRow.Viewer.Bounds!=fullscreenBounds) throw new Exception("Source rotation resized fullscreen monitor bounds");
        aspectRow.Viewer.HandlePreviewKey(Keys.Escape); Application.DoEvents();
        if(aspectRow.Viewer.ClientSize.Width<=aspectRow.Viewer.ClientSize.Height) throw new Exception("Exiting fullscreen did not follow current source");
        aspectRow.Aspect.SelectedIndex=0; Rectangle fixedBounds=aspectRow.Viewer.Bounds;
        aspectRow.SetImage(new Bitmap(480,640)); Application.DoEvents();
        if(aspectRow.Viewer.Bounds!=fixedBounds) throw new Exception("Fixed mode resized preview window");
        aspectRow.Viewer.Close(); aspectRow.SetImage(null); aspectRow.Panel.Dispose();
        Console.WriteLine("PASS: optional portrait/landscape preview sizing, fullscreen stability and fixed mode");
        var previewRow=new InputRow(0); bool monitoring=false; int changes=0;
        previewRow.MonitorChanged=delegate(bool value) { monitoring=value; changes++; };
        previewRow.InspectImage(); Application.DoEvents();
        if(!monitoring || previewRow.Monitor==null || !previewRow.Monitor.Checked) throw new Exception("Opening preview did not enable monitoring");
        Rectangle normalBounds=previewRow.Viewer.Bounds;
        previewRow.FullscreenButton.PerformClick(); Application.DoEvents();
        if(!previewRow.Viewer.IsFullscreen || previewRow.Viewer.FormBorderStyle!=FormBorderStyle.None || previewRow.Viewer.Bounds!=Screen.FromControl(previewRow.Viewer).Bounds)
            throw new Exception("Fullscreen does not cover the viewer's current monitor");
        if(previewRow.FullscreenButton.Parent.Visible || previewRow.Monitor.Visible || previewRow.LargePreview.Bounds!=previewRow.Viewer.ClientRectangle)
            throw new Exception("Fullscreen retained the control bar or reserved its space");
        if(!monitoring || changes!=1) throw new Exception("Fullscreen interrupted audio monitoring");
        previewRow.Monitor.Focus();
        if(!previewRow.Viewer.HandlePreviewKey(Keys.Escape)) throw new Exception("Escape did not exit fullscreen");
        Application.DoEvents();
        if(previewRow.Viewer.IsFullscreen || previewRow.Viewer.Bounds!=normalBounds) throw new Exception("Fullscreen did not restore normal bounds");
        if(!previewRow.FullscreenButton.Parent.Visible || !previewRow.Monitor.Visible) throw new Exception("Exiting fullscreen did not restore controls");
        previewRow.Viewer.WindowState=FormWindowState.Maximized; Application.DoEvents();
        previewRow.Viewer.HandlePreviewKey(Keys.F11); previewRow.Viewer.HandlePreviewKey(Keys.Escape); Application.DoEvents();
        if(previewRow.Viewer.WindowState!=FormWindowState.Maximized) throw new Exception("Fullscreen did not restore maximized state");
        previewRow.Viewer.WindowState=FormWindowState.Normal;
        Console.WriteLine("PASS: fullscreen button, F11/Escape, current monitor bounds, window restore and uninterrupted monitoring");
        previewRow.Monitor.Checked=false;
        if(monitoring) throw new Exception("Preview monitor switch did not stop monitoring");
        previewRow.Monitor.Checked=true; previewRow.Viewer.Close(); Application.DoEvents();
        if(monitoring || previewRow.Viewer!=null || changes!=4) throw new Exception("Closing preview did not stop monitoring");
        previewRow.Panel.Dispose();
        Console.WriteLine("PASS: opening, toggling and closing enlarged preview routes monitor state");
        using(var form=new ScreenToOmt()) {
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var inputs=(InputChannel[])typeof(ScreenToOmt).GetField("inputs",flags).GetValue(form);
            var rows=(InputRow[])typeof(ScreenToOmt).GetField("rows",flags).GetValue(form);
            var input=new InputChannel(AppDomain.CurrentDomain.BaseDirectory,0,"","Preview fixture",1280,720,60);
            for(int p=1;p<input.Latest.Length;p+=2) input.Latest[p]=150;
            inputs[0]=input;
            var watch=Stopwatch.StartNew(); int displayed=0; Image previous=null,staticImage=null; string failure=null;
            using(var producer=new Timer {Interval=15}) {
                producer.Tick+=delegate {
                    if(watch.Elapsed.TotalSeconds<2.5) {
                        input.Frames++; input.LastFrameTime=Video.Clock.Elapsed.TotalSeconds;
                        if(rows[0].Preview.Image!=null && !ReferenceEquals(previous,rows[0].Preview.Image)) { displayed++; previous=rows[0].Preview.Image; }
                    } else if(watch.Elapsed.TotalSeconds<2.7) {
                        // Let the last background conversion finish.
                    } else if(watch.Elapsed.TotalSeconds<3.1) {
                        if(staticImage==null) staticImage=rows[0].Preview.Image;
                        else if(!ReferenceEquals(staticImage,rows[0].Preview.Image)) failure="An unchanged frame was repeatedly converted";
                    } else if(watch.Elapsed.TotalSeconds<3.4) {
                        rows[0].PreviewQuality.SelectedIndex=0;
                        if(watch.Elapsed.TotalSeconds>3.25 && (rows[0].Preview.Image==null || rows[0].Preview.Image.Width!=320)) failure="Preview quality did not update on a static source";
                    } else if(watch.Elapsed.TotalSeconds<3.8) {
                        input.LastFrameTime=-100;
                        if(watch.Elapsed.TotalSeconds>3.6 && rows[0].Preview.Image!=null) failure="Disconnected preview retained an old frame";
                    } else {
                        producer.Stop(); inputs[0]=null; form.Close();
                    }
                };
                form.Shown+=delegate { watch.Restart(); producer.Start(); };
                Application.Run(form);
            }
            double fps=displayed/2.5;
            Console.WriteLine("Preview refresh under moving source: "+fps.ToString("F1")+" fps");
            if(fps<20) throw new Exception("Preview is capped below 20 fps despite continuously arriving frames");
            if(failure!=null) throw new Exception(failure);
            Console.WriteLine("PASS: static frame reuse, live quality changes and disconnect clearing");
        }
    }
}
