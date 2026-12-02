using System;
using System.Drawing;
using System.Windows.Forms;
static class FakeScrcpy {
    [STAThread] static void Main(string[] args) {
        string title="Fixture";
        foreach(var arg in args) if(arg.StartsWith("--window-title=")) title=arg.Substring(15);
        var form=new Form {Text=title,Width=640,Height=360,FormBorderStyle=FormBorderStyle.None,BackColor=Color.FromArgb(60,160,80)};
        int frame=0; var timer=new Timer {Interval=16};
        timer.Tick+=delegate { form.BackColor=Color.FromArgb(60,140+(++frame%30),80); }; timer.Start();
        Application.Run(form);
    }
}
