using System;
using System.Drawing;
using System.Windows.Forms;
static class FakeScrcpy {
    [STAThread] static void Main(string[] args) {
        string title="Fixture";
        bool follows=true;
        foreach(var arg in args) if(arg.StartsWith("--window-title=")) title=arg.Substring(15);
        foreach(var arg in args) if(arg.StartsWith("--window-width=")) follows=false;
        var form=new Form {Text=title,Width=640,Height=360,FormBorderStyle=FormBorderStyle.None,BackColor=Color.FromArgb(60,160,80)};
        if(follows) form.Size=new Size(480,640);
        int frame=0; var timer=new Timer {Interval=16};
        timer.Tick+=delegate {
            form.BackColor=Color.FromArgb(60,140+(++frame%30),80);
            if(follows && frame%60==0) form.Size=frame%120==0?new Size(480,640):new Size(640,480);
        }; timer.Start();
        Application.Run(form);
    }
}
