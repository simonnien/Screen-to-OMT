using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;

sealed class PreviewWindow : Form {
    Rectangle savedBounds;
    FormWindowState savedState;
    FormBorderStyle savedBorder;
    public bool IsFullscreen { get; private set; }
    public Action FullscreenChanged;
    public void ToggleFullscreen() {
        if(!IsFullscreen) {
            var screen=Screen.FromControl(this);
            savedState=WindowState; savedBounds=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;
            savedBorder=FormBorderStyle;
            WindowState=FormWindowState.Normal; FormBorderStyle=FormBorderStyle.None; Bounds=screen.Bounds;
            IsFullscreen=true;
        } else {
            FormBorderStyle=savedBorder; Bounds=savedBounds; WindowState=savedState; IsFullscreen=false;
        }
        if(FullscreenChanged!=null) FullscreenChanged();
    }
    internal bool HandlePreviewKey(Keys key) {
        if(key==Keys.F11 || (key==Keys.Escape && IsFullscreen)) { ToggleFullscreen(); return true; }
        return false;
    }
    protected override bool ProcessCmdKey(ref Message message,Keys key) {
        return HandlePreviewKey(key) || base.ProcessCmdKey(ref message,key);
    }
}

sealed class InputRow {
    public readonly GroupBox Panel=new GroupBox {Width=1010,Height=355,Margin=new Padding(0,0,0,8)};
    public readonly TextBox Name=new TextBox {Left=75,Top=25,Width=260,MaxLength=40};
    public readonly ComboBox Type=new ComboBox {Left=400,Top=23,Width=220,DropDownStyle=ComboBoxStyle.DropDownList};
    public readonly ComboBox Method=new ComboBox {Left=75,Top=65,Width=215,DropDownStyle=ComboBoxStyle.DropDownList};
    public readonly ComboBox Window=new ComboBox {Left=75,Top=105,Width=455,DropDownStyle=ComboBoxStyle.DropDownList};
    public readonly CheckBox UsePassword=new CheckBox {Left=20,Top=67,Width=150,Text="使用 AirPlay 密碼"};
    public readonly TextBox Password=new TextBox {Left=175,Top=65,Width=220,UseSystemPasswordChar=true,MaxLength=64};
    public readonly Label Help=new Label {Left=20,Top=108,Width=600,Height=42};
    public readonly Button Refresh=new Button {Left=540,Top=103,Width=90,Height=30,Text="更新清單"};
    public readonly Button Network=new Button {Left=305,Top=65,Width=115,Height=30,Text="網路配對"};
    public int SourceRequest;
    public readonly Button Start=new Button {Left=20,Top=308,Width=100,Height=32,Text="開始"};
    public readonly Button Stop=new Button {Left=130,Top=308,Width=100,Height=32,Text="停止",Enabled=false};
    public readonly Button Inspect=new Button {Left=240,Top=308,Width=110,Height=32,Text="放大預覽"};
    public readonly Label Status=new Label {Left=365,Top=310,Width=275,Height=43,Text="尚未開始"};
    public readonly PictureBox Preview=new PictureBox {Left=670,Top=26,Width=320,Height=180,BackColor=Color.Black,SizeMode=PictureBoxSizeMode.Zoom};
    public readonly Label WindowLabel=new Label {Left=20,Top=109,Width=55,Text="視窗"};
    public readonly ComboBox Aspect=new ComboBox {Left=70,Top=258,Width=285,DropDownStyle=ComboBoxStyle.DropDownList};
    public readonly ComboBox Quality=new ComboBox {Left=70,Top=163,Width=140,DropDownStyle=ComboBoxStyle.DropDownList};
    public readonly ComboBox Rate=new ComboBox {Left=265,Top=163,Width=125,DropDownStyle=ComboBoxStyle.DropDownList};
    public readonly ComboBox PreviewQuality=new ComboBox {Left=455,Top=163,Width=175,DropDownStyle=ComboBoxStyle.DropDownList};
    public readonly CheckBox AudioEnabled=new CheckBox {Left=20,Top=208,Width=110,Text="傳送聲音"};
    public readonly CheckBox Muted=new CheckBox {Left=140,Top=208,Width=75,Text="靜音"};
    public readonly TrackBar Volume=new TrackBar {Left=270,Top=200,Width=235,Minimum=0,Maximum=100,Value=100,TickFrequency=25,SmallChange=5,LargeChange=10,AccessibleName="此裝置的 OMT 音量"};
    public readonly Label VolumeLabel=new Label {Left=515,Top=210,Width=100,Text="100%"};
    public readonly Label AudioStatus=new Label {Left=670,Top=212,Width=320,Height=75,Text="聲音已關閉"};
    public PreviewWindow Viewer;
    public PictureBox LargePreview;
    public CheckBox Monitor;
    public Label MonitorStatus;
    public Button FullscreenButton;
    public Action<bool> MonitorChanged;
    public bool Busy;
    public bool PreviewBusy,PreviewExpanded;
    public long PreviewFrame=-1;
    public int PreviewMode=-1;
    public InputChannel PreviewSource;
    public byte[] PreviewSnapshot,PreviewPixels;
    public InputRow(int index) {
        Aspect.Items.AddRange(new object[]{"固定 16:9","跟隨裝置（預覽與 OMT）"}); Aspect.SelectedIndex=0;
        Panel.Controls.AddRange(new Control[]{new Label{Left=20,Top=262,Width=50,Text="比例"},Aspect});
        Quality.DropDownWidth=270;
        Quality.Items.AddRange(new object[]{"540p／長邊 960","720p／長邊 1280","1080p／長邊 1920"}); Quality.SelectedIndex=1;
        Rate.Items.AddRange(new object[]{"30 fps","60 fps","最大（依來源）"}); Rate.SelectedIndex=1;
        PreviewQuality.Items.AddRange(new object[]{"省資源（長邊 320）","自動（放大用原畫質）","原畫質"}); PreviewQuality.SelectedIndex=1;
        Panel.Controls.AddRange(new Control[]{new Label{Left=20,Top=167,Width=50,Text="輸出"},Quality,
            new Label{Left=220,Top=167,Width=45,Text="幀率"},Rate,new Label{Left=400,Top=167,Width=50,Text="預覽"},PreviewQuality});
        Panel.Controls.AddRange(new Control[]{AudioEnabled,Muted,new Label{Left=220,Top=210,Width=50,Text="音量"},Volume,VolumeLabel,AudioStatus});
        Panel.Text="輸入 "+(index+1); Name.Text="Screen Input "+(index+1);
        Type.Items.AddRange(new object[]{"Apple（AirPlay）","Android","Windows"}); Type.SelectedIndex=0;
        Method.Items.AddRange(new object[]{"無線顯示器視窗","其他程式視窗擷取","Smart View 直接接收","scrcpy USB","scrcpy 網路"}); Method.SelectedIndex=0;
        Panel.Controls.AddRange(new Control[]{new Label{Left=20,Top=28,Width=55,Text="名稱"},Name,
            new Label{Left=350,Top=28,Width=50,Text="裝置"},Type,Method,WindowLabel,Window,Refresh,
            UsePassword,Password,Help,Network,Start,Stop,Inspect,Status,Preview});
    }
    double viewerAspect;
    void FitViewer(Image image) {
        if(Aspect.SelectedIndex!=1 || image==null || Viewer==null || Viewer.IsFullscreen || Viewer.WindowState!=FormWindowState.Normal) return;
        double ratio=(double)image.Width/image.Height;
        if(Math.Abs(ratio-viewerAspect)<.005) return;
        viewerAspect=ratio;
        var area=Screen.FromControl(Viewer).WorkingArea;
        int h=Math.Min(720,Math.Max(200,area.Height-180)),w=(int)(h*ratio);
        if(w>area.Width-80) { w=area.Width-80; h=(int)(w/ratio); }
        Viewer.ClientSize=new Size(w,h+60);
        Viewer.Location=new Point(Math.Max(area.Left,Math.Min(Viewer.Left,area.Right-Viewer.Width)),Math.Max(area.Top,Math.Min(Viewer.Top,area.Bottom-Viewer.Height)));
    }
    public void SetImage(Bitmap image) {
        FitViewer(image);
        Image old=Preview.Image; Preview.Image=image; if(old!=null) old.Dispose();
        if(LargePreview!=null && !LargePreview.IsDisposed) {
            old=LargePreview.Image; LargePreview.Image=image==null?null:(Image)image.Clone(); if(old!=null) old.Dispose();
        }
    }
    public void InspectImage() {
        if(Viewer!=null && !Viewer.IsDisposed) { Viewer.Activate(); return; }
        Viewer=new PreviewWindow {Text=Name.Text+"｜預覽",Width=980,Height=600,KeyPreview=true,Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)};
        LargePreview=new PictureBox {Dock=DockStyle.Fill,BackColor=Color.Black,SizeMode=PictureBoxSizeMode.Zoom};
        if(Preview.Image!=null) LargePreview.Image=(Image)Preview.Image.Clone();
        Viewer.Controls.Add(LargePreview);
        var audioBar=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=48,MinimumSize=new Size(0,48),AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(8)};
        Monitor=new CheckBox {Text="監聽聲音",Checked=true,AutoSize=true};
        MonitorStatus=new Label {AutoSize=true,MaximumSize=new Size(680,40),Text="請先勾選此路「傳送聲音」並開始輸入。"};
        FullscreenButton=new Button {Text="全螢幕（F11）",AutoSize=true,Height=30};
        FullscreenButton.Click+=delegate { Viewer.ToggleFullscreen(); };
        Viewer.FullscreenChanged=delegate {
            audioBar.Visible=!Viewer.IsFullscreen;
            FullscreenButton.Text=Viewer.IsFullscreen?"退出全螢幕（Esc）":"全螢幕（F11）";
            FitViewer(Preview.Image);
        };
        audioBar.Controls.Add(FullscreenButton); audioBar.Controls.Add(Monitor); audioBar.Controls.Add(MonitorStatus); Viewer.Controls.Add(audioBar);
        Monitor.CheckedChanged+=delegate { if(MonitorChanged!=null) MonitorChanged(Monitor.Checked); };
        Viewer.FormClosed+=delegate { if(MonitorChanged!=null) MonitorChanged(false); if(LargePreview.Image!=null) LargePreview.Image.Dispose(); LargePreview=null; Viewer=null; Monitor=null; MonitorStatus=null; FullscreenButton=null; };
        viewerAspect=0; Viewer.Show(); FitViewer(Preview.Image);
        if(MonitorChanged!=null) MonitorChanged(true);
    }
}

sealed class ReceiverArgumentsLease {
    readonly string path,backup;
    public ReceiverArgumentsLease(string root) {
        path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"leapbtw","uxplay-windows","arguments.txt");
        backup=Path.Combine(root,"state","receiver-arguments.backup");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if(File.Exists(backup)) {
            if(File.Exists(path) && File.ReadAllText(path).Trim()!="-nh") throw new Exception("接收器設定與備份不同，請先確認 state 裡的 receiver-arguments.backup。");
        } else File.WriteAllBytes(backup,File.Exists(path)?File.ReadAllBytes(path):Encoding.UTF8.GetBytes("-n uxplay-windows -nh"));
        File.WriteAllText(path,"-nh",new UTF8Encoding(false));
    }
    public void Restore() {
        if(File.Exists(backup) && File.Exists(path) && File.ReadAllText(path).Trim()=="-nh") {
            File.WriteAllBytes(path,File.ReadAllBytes(backup)); File.Delete(backup);
        }
    }
}



sealed class ScreenToOmt : Form {
    const int MaximumInputs=4;

    readonly string root=AppDomain.CurrentDomain.BaseDirectory;
    readonly InputRow[] rows=new InputRow[MaximumInputs];
    readonly InputChannel[] inputs=new InputChannel[MaximumInputs];

    readonly NumericUpDown inputCount=new NumericUpDown {Minimum=1,Maximum=4,Value=2,Width=60};
    readonly FlowLayoutPanel list=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoScroll=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(12)};
    readonly Button startAll=new Button {Text="全部開始",Width=115,Height=32};
    readonly Button stopAll=new Button {Text="全部停止",Width=115,Height=32};
    readonly VirtualMicrophone microphone=new VirtualMicrophone();
    readonly ComboBox microphoneDevice=new ComboBox {Width=350,DropDownStyle=ComboBoxStyle.DropDownList,DropDownWidth=550};
    readonly Button microphoneRefresh=new Button {Text="更新音效裝置",Width=125,Height=30};
    readonly Button microphoneStart=new Button {Text="開始混音輸出",Width=125,Height=30};
    readonly Button microphoneStop=new Button {Text="停止混音輸出",Width=125,Height=30,Enabled=false};
    readonly Label microphoneStatus=new Label {Width=1000,Height=26,Text="虛擬麥克風未啟動；先勾選各路「傳送聲音」並開始。"};
    string preferredMicrophoneDevice;
    string microphoneHint;
    bool microphoneBusy;
    readonly Label status=new Label {Dock=DockStyle.Bottom,Height=42,Padding=new Padding(12,3,0,0)};
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer {Interval=15};

    readonly long[] previous=new long[MaximumInputs];
    readonly Stopwatch fpsClock=Stopwatch.StartNew();
    ReceiverArgumentsLease receiverSettings;


    IntPtr job;
    volatile bool running;
    bool loading=true,allBusy,closing;


    string PreferencesPath { get { return Path.Combine(root,"state","input-preferences.xml"); } }

    public ScreenToOmt() {
        Text="Screen to OMT｜螢幕輸入轉 OMT"; Width=1090; Height=850;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        MinimumSize=new Size(800,550); Font=new Font("Microsoft JhengHei UI",10);
        var header=new FlowLayoutPanel {Dock=DockStyle.Top,Height=225,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(12),WrapContents=true};
        header.Controls.AddRange(new Control[]{new Label{Text="輸入數量",Width=80,Height=30},inputCount,startAll,stopAll});
        var open=new Button {Text="開啟無線顯示器",Width=165,Height=32};
        var pin=new Button {Text="投影 PIN 設定",Width=145,Height=32};
        header.Controls.Add(open); header.Controls.Add(pin);
        header.Controls.Add(new Label {Width=1000,Height=32,Text="FreeShow 的 OMT 目前只收影像；聲音需使用支援 OMT 音訊的接收器。靜音／音量可即時調整。"});
        header.Controls.AddRange(new Control[]{new Label{Text="虛擬麥克風",Width=105,Height=28},microphoneDevice,microphoneRefresh,microphoneStart,microphoneStop});
        header.Controls.Add(microphoneStatus);
        var cableHelp=new LinkLabel {Text="設定方式：全部裝置混音 → 虛擬音效線播放端（如 CABLE Input）→ 其他程式的麥克風選 CABLE Output；安裝音效線",Width=1000,Height=30};
        cableHelp.LinkClicked+=delegate { Process.Start("https://vb-audio.com/Cable/"); };
        header.Controls.Add(cableHelp);
        Controls.Add(list); Controls.Add(header); Controls.Add(status);
        for(int i=0;i<rows.Length;i++) {
            int index=i; var row=rows[i]=new InputRow(i); list.Controls.Add(row.Panel);
            row.Type.SelectedIndexChanged+=delegate {
                if(!loading) row.Method.SelectedIndex=row.Type.SelectedIndex==1?2:row.Method.SelectedIndex>=2?0:row.Method.SelectedIndex;
                UpdateRows(); RefreshWindows(index); SavePreferences();
            };
            row.Method.SelectedIndexChanged+=delegate { UpdateRows(); RefreshWindows(index); SavePreferences(); };
            row.UsePassword.CheckedChanged+=delegate { UpdateRows(); SavePreferences(); };
            row.Name.Leave+=delegate { SavePreferences(); };
            row.Aspect.SelectedIndexChanged+=delegate { SavePreferences(); };
            row.Quality.SelectedIndexChanged+=delegate { SavePreferences(); };
            row.Rate.SelectedIndexChanged+=delegate { SavePreferences(); };
            row.PreviewQuality.SelectedIndexChanged+=delegate { SavePreferences(); };
            row.AudioEnabled.CheckedChanged+=delegate { UpdateRows(); SavePreferences(); };
            row.Muted.CheckedChanged+=delegate { if(inputs[index]!=null) inputs[index].SetAudio(row.Volume.Value,row.Muted.Checked); SavePreferences(); };
            row.Volume.ValueChanged+=delegate { row.VolumeLabel.Text=row.Volume.Value+"%"; if(inputs[index]!=null) inputs[index].SetAudio(row.Volume.Value,row.Muted.Checked); SavePreferences(); };
            row.Refresh.Click+=delegate { RefreshWindows(index); };
            row.Network.Click+=delegate { using(var dialog=new AndroidNetworkDialog(root)) { dialog.ShowDialog(this); } RefreshWindows(index); };
            row.Start.Click+=async delegate { await StartOne(index,true); };
            row.Stop.Click+=async delegate { await StopOne(index); };
            row.Inspect.Click+=delegate { row.InspectImage(); };
            row.MonitorChanged=delegate(bool enabled) { if(inputs[index]!=null) inputs[index].SetPreviewMonitoring(enabled); };
        }
        microphoneDevice.SelectedIndexChanged+=delegate { var selected=microphoneDevice.SelectedItem as AudioEndpoint; if(selected!=null) preferredMicrophoneDevice=selected.Id; SavePreferences(); };
        microphoneRefresh.Click+=delegate { RefreshMicrophoneDevices(); };
        microphoneStart.Click+=delegate {
            try {
                var selected=microphoneDevice.SelectedItem as AudioEndpoint;
                if(selected==null) throw new Exception("請先選擇虛擬音效線的播放裝置。");
                Video.Configure(root); microphoneHint=null; microphone.Start(selected.Id); UpdateMicrophoneControls();
            } catch(Exception ex) { microphoneStatus.Text=ex.Message; }
        };
        microphoneStop.Click+=async delegate {
            microphoneBusy=true; UpdateMicrophoneControls();
            try { await microphone.Stop(); }
            finally { microphoneBusy=false; UpdateMicrophoneControls(); }
        };
        LoadPreferences(); RefreshMicrophoneDevices(); loading=false;
        inputCount.ValueChanged+=delegate { UpdateRows(); SavePreferences(); };
        startAll.Click+=async delegate {
            if(allBusy) return; allBusy=true; UpdateRows();
            try { for(int i=0;i<(int)inputCount.Value;i++) if(!await StartOne(i,true)) break; }
            finally { allBusy=false; UpdateRows(); }
        };
        stopAll.Click+=async delegate { await StopAll(); };
        open.Click+=delegate { try { Process.Start("explorer.exe","shell:AppsFolder\\Microsoft.PPIProjection_cw5n1h2txyewy!Microsoft.PPIProjection"); } catch(Exception ex) { status.Text=ex.Message; } };
        pin.Click+=delegate { try { Process.Start("ms-settings:project"); } catch(Exception ex) { status.Text=ex.Message; } };
        timer.Tick+=delegate { TickPreview(); }; timer.Start();
        FormClosing+=async delegate(object sender,FormClosingEventArgs e) {
            if(closing) return;
            e.Cancel=true;
            if(allBusy || AnyBusy()) { status.Text="正在開始或停止，請稍後再關閉。"; return; }
            await StopAll(); SavePreferences(); closing=true;
            timer.Stop(); foreach(var row in rows) { if(row.Viewer!=null) row.Viewer.Close(); row.SetImage(null); }
            Close();
        };
        UpdateRows(); for(int i=0;i<4;i++) RefreshWindows(i);
    }
    bool AnyBusy() { if(microphoneBusy) return true; foreach(var row in rows) if(row.Busy) return true; return false; }
    void RefreshMicrophoneDevices() {
        if(microphone.Started) return;
        try {
            microphoneDevice.Items.Clear();
            foreach(var device in AudioEndpoints.List()) microphoneDevice.Items.Add(device);
            foreach(AudioEndpoint device in microphoneDevice.Items) if(device.Id==preferredMicrophoneDevice) { microphoneDevice.SelectedItem=device; break; }
            if(microphoneDevice.SelectedIndex<0 && string.IsNullOrEmpty(preferredMicrophoneDevice))
                foreach(AudioEndpoint device in microphoneDevice.Items) if(device.IsVirtualCable) { microphoneDevice.SelectedItem=device; break; }
            microphoneHint=microphoneDevice.SelectedIndex<0?"請選虛擬音效線播放端；沒有虛擬音效線時，可按下方連結安裝。":"全部裝置混音；先勾選各路「傳送聲音」並開始，再按「開始混音輸出」。";
        } catch(Exception) { microphoneHint="無法讀取音效裝置；請按更新音效裝置重試。"; }
        UpdateMicrophoneControls();
    }
    void UpdateMicrophoneControls() {
        microphoneDevice.Enabled=microphoneRefresh.Enabled=!microphone.Started && !microphoneBusy;
        microphoneStart.Enabled=!microphone.Started && !microphoneBusy && !allBusy && microphoneDevice.SelectedIndex>=0;
        microphoneStop.Enabled=microphone.Started && !microphoneBusy && !allBusy;
        if(microphone.Error!=null) microphoneStatus.Text=microphone.Error;
        else if(microphone.Started) microphoneStatus.Text=microphone.Running?(microphone.Peak>=.99f?"全部裝置混音輸出中；音量達上限，請降低各路音量。":microphone.Peak>.001f?"全部裝置混音輸出中｜有聲音":"全部裝置混音輸出中｜等待來源聲音") : "正在停止混音輸出…";
        else microphoneStatus.Text=microphoneHint??"虛擬麥克風未啟動；全部裝置混音輸出，音量／靜音跟隨各路設定。";
    }
    bool AnyInput() { foreach(var input in inputs) if(input!=null) return true; return false; }
    void UpdateRows() {
        UpdateMicrophoneControls();
        int count=(int)inputCount.Value;
        inputCount.Enabled=!running && !AnyBusy() && !allBusy;
        startAll.Enabled=stopAll.Enabled=!allBusy && !AnyBusy();
        for(int i=0;i<4;i++) {
            var row=rows[i]; if(row==null) continue;
            row.Panel.Visible=i<count;
            bool apple=row.Type.SelectedIndex==0, editable=inputs[i]==null && !AnyBusy() && !allBusy;
            row.AudioEnabled.Enabled=editable; row.Muted.Enabled=row.Volume.Enabled=row.AudioEnabled.Checked;
            row.Name.Enabled=row.Type.Enabled=row.Quality.Enabled=row.Rate.Enabled=row.Aspect.Enabled=editable;
            row.UsePassword.Visible=row.Password.Visible=apple;
            row.Method.Visible=row.Window.Visible=row.Refresh.Visible=row.WindowLabel.Visible=!apple;
            bool direct=!apple && row.Type.SelectedIndex==1 && row.Method.SelectedIndex==2;
            bool scrcpy=!apple && row.Type.SelectedIndex==1 && row.Method.SelectedIndex>=3;
            row.Network.Visible=scrcpy && row.Method.SelectedIndex==4; row.Network.Enabled=editable;
            row.WindowLabel.Text=scrcpy?"設備":"視窗";
            if(direct) row.Window.Visible=row.Refresh.Visible=row.WindowLabel.Visible=false;
            row.UsePassword.Enabled=editable; row.Password.Enabled=editable && row.UsePassword.Checked;
            row.Method.Enabled=row.Window.Enabled=row.Refresh.Enabled=editable;
            row.Help.Visible=apple || direct || scrcpy;
            row.Help.Top=scrcpy?140:108; row.Help.Height=scrcpy?21:42;
            row.Help.Text=direct?"先將 Windows「投影到此電腦」設為永遠關閉，再按開始。\n手機 Smart View 選此路名稱；配對 PIN 顯示在下方。":
                "密碼為 8–64 位英數／符號，不會儲存。\nAndroid／Windows 的投影 PIN 另由 Windows 設定。";
            if(scrcpy) row.Help.Text=row.Method.SelectedIndex==3?"USB：解鎖手機並允許 USB 偵錯，再更新清單。":"網路：先按網路配對完成連線，再更新清單。";
            row.Start.Enabled=editable; row.Stop.Enabled=inputs[i]!=null && !AnyBusy() && !allBusy;
        }
        status.Text=running?"各路獨立輸出中；FreeShow 的 OMT 清單選取各路名稱。":"選擇裝置、來源和畫質，再按單路開始或全部開始。";
    }
    async void RefreshWindows(int index) {
        var row=rows[index]; int request=++row.SourceRequest;
        if(row.Type.SelectedIndex==0 || row.Method.SelectedIndex==2) return;
        if(row.Type.SelectedIndex==1 && row.Method.SelectedIndex>=3) {
            var oldDevice=row.Window.SelectedItem as AndroidDevice;
            int method=row.Method.SelectedIndex; row.Window.Items.Clear();
            try {
                var devices=await new AdbClient(root).Devices();
                if(request!=row.SourceRequest || IsDisposed) return;
                foreach(var device in devices) if(device.Network==(method==4)) row.Window.Items.Add(device);
                if(oldDevice!=null) for(int n=0;n<row.Window.Items.Count;n++) if(((AndroidDevice)row.Window.Items[n]).Serial==oldDevice.Serial) row.Window.SelectedIndex=n;
                if(row.Window.SelectedIndex<0 && row.Window.Items.Count==1) row.Window.SelectedIndex=0;
                if(inputs[index]==null) row.Status.Text=row.Window.Items.Count==0?"未找到設備，請檢查授權／連線後更新。":"選擇設備後按開始。";
            } catch(Exception error) { if(request==row.SourceRequest && !IsDisposed) row.Status.Text=error.Message; }
            return;
        }
        var old=row.Window.SelectedItem as WindowSources.WindowChoice;
        row.Window.Items.Clear();
        foreach(var item in WindowSources.GetReceiverWindows(Handle,row.Method.SelectedIndex==1)) {
            bool own=false;
            foreach(var other in rows) if(other.Viewer!=null && other.Viewer.Handle==item.Handle) own=true;
            if(!own) row.Window.Items.Add(item);
        }
        row.Window.SelectedIndex=-1;
        if(old!=null) for(int i=0;i<row.Window.Items.Count;i++) if(((WindowSources.WindowChoice)row.Window.Items[i]).Handle==old.Handle) row.Window.SelectedIndex=i;
        if(row.Window.SelectedIndex<0 && row.Window.Items.Count>0 && row.Method.SelectedIndex==0) row.Window.SelectedIndex=0;
    }
    static string ValidateName(string value) {
        string name=(value??"").Trim().Normalize();
        if(name.Length<1 || name.Length>40) throw new ArgumentException("每個輸入名稱需填寫 1–40 個字。");
        if(name.StartsWith("-")) throw new ArgumentException("名稱不能以減號開頭。");
        foreach(char c in name) if(char.IsControl(c) || c=='"' || c=='\\') throw new ArgumentException("名稱不能包含換行、雙引號或反斜線。");

        return name;
    }
    void EnsureSession() {
        if(running) return;
        Video.Configure(root);
        job=Native.CreateJobObject(IntPtr.Zero,null); var limits=new Native.JobLimits(); limits.Basic.Flags=0x2000;
        if(job==IntPtr.Zero || !Native.SetInformationJobObject(job,9,ref limits,(uint)Marshal.SizeOf(typeof(Native.JobLimits)))) {
            if(job!=IntPtr.Zero) Native.CloseHandle(job); job=IntPtr.Zero; throw new Exception("無法建立接收器停止控制。");
        }
        running=true;
    }
    async Task<bool> StartOne(int index,bool engines) {
        var row=rows[index]; if(row.Busy || inputs[index]!=null) return true;
        row.Busy=true; UpdateRows(); InputChannel channel=null; Exception failure=null;
        try {
            string name=ValidateName(row.Name.Text);
            for(int i=0;i<(int)inputCount.Value;i++) if(i!=index && name.Equals(rows[i].Name.Text.Trim().Normalize(),StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("輸入名稱不能重複："+name);
            bool apple=row.Type.SelectedIndex==0;
            bool direct=row.Type.SelectedIndex==1 && row.Method.SelectedIndex==2;
            bool scrcpy=row.Type.SelectedIndex==1 && row.Method.SelectedIndex>=3;
            if(!apple && row.Type.SelectedIndex!=1 && row.Method.SelectedIndex>=2) throw new ArgumentException("此接收方式適用 Android，Windows 請選視窗擷取。");
            string secret=apple && row.UsePassword.Checked?row.Password.Text:"";
            if(apple && row.UsePassword.Checked) WindowSources.ValidatePassword(secret);
            var selected=row.Window.SelectedItem as WindowSources.WindowChoice;
            var device=row.Window.SelectedItem as AndroidDevice;
            if(scrcpy) {
                if(device==null) throw new ArgumentException("請先更新清單並選取 Android 設備。");
                var connected=await new AdbClient(root).Devices();
                if(!connected.Exists(d=>d.Serial==device.Serial && d.State=="device" && d.Network==(row.Method.SelectedIndex==4)))
                    throw new ArgumentException("設備尚未授權或已離線。請解鎖手機、允許偵錯，再更新清單。");
                for(int n=0;n<4;n++) if(n!=index && inputs[n]!=null && inputs[n].ScrcpySerial==device.Serial) throw new ArgumentException("該設備已用於其他輸入。");
            }
            if(!apple && !direct && !scrcpy && selected==null) throw new ArgumentException("請先選取輸入 "+(index+1)+" 的擷取視窗，再按開始。");
            if(!apple && row.Method.SelectedIndex<=2 && row.Method.SelectedIndex!=1)
                for(int i=0;i<4;i++) if(i!=index && inputs[i]!=null && rows[i].Type.SelectedIndex!=0 && rows[i].Method.SelectedIndex<=2 && rows[i].Method.SelectedIndex!=1)
                    throw new ArgumentException("目前一次使用一個 Miracast 接收來源；其他路請選其他程式視窗擷取。");
            if(!apple && !direct && !scrcpy && !IsWindow(selected.Handle)) throw new ArgumentException("選取的視窗已關閉，請更新清單。");
            EnsureSession();
            if(engines && apple && receiverSettings==null) receiverSettings=new ReceiverArgumentsLease(root);
            int[] widths={960,1280,1920},heights={540,720,1080};
            channel=new InputChannel(root,index,secret,name,widths[row.Quality.SelectedIndex],heights[row.Quality.SelectedIndex],row.Rate.SelectedIndex==0?30:row.Rate.SelectedIndex==1?60:0,direct,row.Aspect.SelectedIndex==1);
            channel.AudioEnabled=row.AudioEnabled.Checked; channel.SetAudio(row.Volume.Value,row.Muted.Checked);
            channel.RouteAudio=microphone.Push; channel.ClearRoutedAudio=microphone.Clear;
            if(scrcpy) {
                channel.ScrcpySerial=device.Serial;
                channel.Scrcpy=new ScrcpySession(root,device.Serial,channel.Width,channel.Height,channel.Fps,channel.FollowAspect);
                row.Status.Text="正在開啟手機畫面…";
                channel.CaptureHwnd=await channel.Scrcpy.Start(job);
            } else if(!apple && !direct) channel.CaptureHwnd=selected.Handle;
            channel.Start(engines,job);
            if(engines) await channel.StartAudio(job);
            inputs[index]=channel;
            channel.SetPreviewMonitoring(row.Monitor!=null && row.Monitor.Checked);
            previous[index]=0; row.Status.Text="已開始，等待畫面"; SavePreferences();
        } catch(Exception ex) { failure=ex; }
        if(failure!=null) {
            try { if(channel!=null) await channel.Stop(); await ReleaseUnusedSession(); }
            catch(Exception cleanup) { failure=new Exception(failure.Message+"；清理失敗："+cleanup.Message); }
            row.Status.Text="啟動失敗："+failure.Message;
            if(!closing) MessageBox.Show(this,failure.Message,"輸入 "+(index+1)+" 無法開始");
        }
        row.Busy=false; UpdateRows(); return failure==null;
    }
    [DllImport("user32")] static extern bool IsWindow(IntPtr window);
    async Task StopOne(int index) {
        var row=rows[index]; if(row.Busy) return;
        row.Busy=true; UpdateRows(); InputChannel channel;
        channel=inputs[index]; inputs[index]=null;
        try { if(channel!=null) await channel.Stop(); row.SetImage(null); row.Status.Text="已停止"; row.AudioStatus.Text="聲音已停止"; if(row.MonitorStatus!=null) row.MonitorStatus.Text="輸入已停止，監聽聲音也已停止。"; }
        catch(Exception ex) { row.Status.Text="停止時發生錯誤："+ex.Message; }
        try { await ReleaseUnusedSession(); }
        catch(Exception ex) { row.Status.Text="清理失敗："+ex.Message; }
        finally { row.Busy=false; UpdateRows(); }
    }
    Task ReleaseUnusedSession() {
        bool apple=false; foreach(var input in inputs) if(input!=null && input.CaptureHwnd==IntPtr.Zero && !input.UseSmartView && input.ScrcpySerial==null) apple=true;
        if(!apple && receiverSettings!=null) { receiverSettings.Restore(); receiverSettings=null; }
        if(AnyInput()) return Task.FromResult(0);
        running=false;


        if(job!=IntPtr.Zero) { Native.CloseHandle(job); job=IntPtr.Zero; }
        return Task.FromResult(0);
    }
    async Task StopAll() {
        if(allBusy || AnyBusy()) return;
        allBusy=true; UpdateRows();
        try { for(int i=0;i<4;i++) await StopOne(i); await microphone.Stop(); }
        finally { allBusy=false; UpdateRows(); }
    }
    static int Clip(int value) { return value<0?0:value>255?255:value; }
    static Bitmap PreviewBitmap(InputChannel input,bool fullSize,int previewQuality,byte[] snapshot,byte[] pixels) {
        int sourceWidth,sourceHeight;
        lock(input.FrameLock) {
            if(input.LastFrameTime<0) return null;
            sourceWidth=input.Width; sourceHeight=input.Height;
            if(snapshot==null || snapshot.Length!=input.Latest.Length) snapshot=new byte[input.Latest.Length];
            Buffer.BlockCopy(input.Latest,0,snapshot,0,snapshot.Length);
        }
        int edge=previewQuality==2 || (previewQuality==1 && fullSize)?Math.Max(sourceWidth,sourceHeight):previewQuality==0?320:640;
        int width=Math.Max(1,sourceWidth*edge/Math.Max(sourceWidth,sourceHeight));
        int height=Math.Max(1,sourceHeight*edge/Math.Max(sourceWidth,sourceHeight));
        if(pixels==null || pixels.Length!=width*height*3) pixels=new byte[width*height*3];
        // Convert outside the receiver lock so a detailed preview cannot block incoming frames.
        for(int y=0;y<height;y++) for(int x=0;x<width;x++) {
                int sx=x*sourceWidth/width;
                int source=((y*sourceHeight/height)*sourceWidth+(sx & ~1))*2, dest=(y*width+x)*3;
                int u=snapshot[source]-128, v=snapshot[source+2]-128;
                int c=snapshot[source+((sx & 1)==0?1:3)]-16;
                pixels[dest]=(byte)Clip((298*c+541*u+128)>>8);
                pixels[dest+1]=(byte)Clip((298*c-55*u-136*v+128)>>8);
                pixels[dest+2]=(byte)Clip((298*c+459*v+128)>>8);
        }
        var bitmap=new Bitmap(width,height,PixelFormat.Format24bppRgb);
        var data=bitmap.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format24bppRgb);
        try { for(int y=0;y<height;y++) Marshal.Copy(pixels,y*width*3,IntPtr.Add(data.Scan0,y*data.Stride),width*3); } finally { bitmap.UnlockBits(data); }
        return bitmap;
    }
    async void TickPreview() {
        double elapsed=fpsClock.Elapsed.TotalSeconds;
        bool measure=elapsed>=.5;
        if(measure) UpdateMicrophoneControls();
        if(measure) fpsClock.Restart();
        for(int i=0;i<4;i++) {
            var input=inputs[i]; if(input==null || rows[i].Busy) continue;
            rows[i].AudioStatus.Text=input.AudioEnabled?(rows[i].Muted.Checked?"靜音｜":"音量 "+rows[i].Volume.Value+"%｜")+input.AudioStatus:"聲音已關閉";
            if(rows[i].Monitor!=null) rows[i].Monitor.Enabled=input.AudioEnabled && !input.HasLocalSourceAudio;
            if(rows[i].MonitorStatus!=null) rows[i].MonitorStatus.Text=!input.AudioEnabled?"請先停止此路，勾選「傳送聲音」後重新開始。":input.HasLocalSourceAudio?"此來源由原程式播放聲音，這裡不重複播放。":input.PreviewAudio.Error??(rows[i].Monitor.Checked?"監聽此路聲音；跟隨該路音量／靜音，關閉視窗即停止監聽。":"監聽已關閉；OMT 輸出繼續。");
            bool exited=false;
            try { exited=(input.Receiver!=null && input.Receiver.HasExited) || (input.Scrcpy!=null && input.Scrcpy.HasExited); } catch(InvalidOperationException) { exited=true; }
            if(exited || input.Error!=null) {
                if(input.LastFrameTime>=0) input.MarkDisconnected();
                if(rows[i].Preview.Image!=null) rows[i].SetImage(null);
                rows[i].Status.Text=input.Error??"來源已中斷，請停止後重啟"; continue;
            }
            long frames=Interlocked.Read(ref input.Frames);
            string directStatus=input.SmartView==null?null:input.SmartView.Status;
            var row=rows[i];
            if(measure || input.LastFrameTime<0) {
                row.Status.Text=input.LastFrameTime<0?(directStatus??"等待來源畫面"):input.Width+"×"+input.Height+"｜"+((frames-previous[i])/elapsed).ToString("F1")+" fps";
                if(measure) previous[i]=frames;
            }
            if(input.LastFrameTime<0) { if(row.Preview.Image!=null) row.SetImage(null); continue; }
            int quality=row.PreviewQuality.SelectedIndex; bool expanded=row.Viewer!=null;
            if(row.PreviewBusy || (ReferenceEquals(row.PreviewSource,input) && row.PreviewFrame==frames && row.PreviewMode==quality && row.PreviewExpanded==expanded)) continue;
            lock(input.FrameLock) {
                int edge=quality==2 || (quality==1 && expanded)?Math.Max(input.Width,input.Height):quality==0?320:640;
                int max=Math.Max(input.Width,input.Height);
                int bytes=Math.Max(1,input.Width*edge/max)*Math.Max(1,input.Height*edge/max)*3;
                if(row.PreviewSnapshot==null || row.PreviewSnapshot.Length!=input.Latest.Length) row.PreviewSnapshot=new byte[input.Latest.Length];
                if(row.PreviewPixels==null || row.PreviewPixels.Length!=bytes) row.PreviewPixels=new byte[bytes];
            }
            row.PreviewSource=input; row.PreviewFrame=frames; row.PreviewMode=quality; row.PreviewExpanded=expanded; row.PreviewBusy=true;
            try {
                var image=await Task.Run(()=>PreviewBitmap(input,expanded,quality,row.PreviewSnapshot,row.PreviewPixels));
                if(!closing && !IsDisposed && ReferenceEquals(inputs[i],input) && input.LastFrameTime>=0 && input.Error==null &&
                    row.PreviewQuality.SelectedIndex==quality && (row.Viewer!=null)==expanded) row.SetImage(image);
                else if(image!=null) image.Dispose();
            } catch(Exception) { if(!closing && !IsDisposed && ReferenceEquals(inputs[i],input)) row.Status.Text="預覽暫時無法更新；可降低預覽畫質。"; }
            finally { row.PreviewBusy=false; }
        }

    }
    void LoadPreferences() {
        if(!File.Exists(PreferencesPath)) return;
        try {
            var doc=new XmlDocument(); doc.XmlResolver=null;
            using(var reader=XmlReader.Create(PreferencesPath,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null})) doc.Load(reader);
            preferredMicrophoneDevice=doc.DocumentElement.GetAttribute("microphoneDevice");
            int count; if(int.TryParse(doc.DocumentElement.GetAttribute("count"),out count) && count>=1 && count<=4) inputCount.Value=count;
            foreach(XmlElement item in doc.DocumentElement.SelectNodes("Input")) {
                int index; if(!int.TryParse(item.GetAttribute("index"),out index) || index<0 || index>=4) continue;
                var row=rows[index]; row.Name.Text=item.GetAttribute("name");
                string type=item.GetAttribute("type");
                row.Type.SelectedIndex=type=="Windows"?2:(type=="Android" || type=="Samsung")?1:0;
                string capture=item.GetAttribute("capture");
                row.Method.SelectedIndex=capture=="scrcpy-usb"?3:capture=="scrcpy-network"?4:capture=="smartview"?2:capture=="program"?1:0;
                row.AudioEnabled.Checked=item.GetAttribute("audioEnabled")=="true";
                row.Muted.Checked=item.GetAttribute("muted")=="true";
                int level; if(int.TryParse(item.GetAttribute("volume"),out level) && level>=0 && level<=100) row.Volume.Value=level;
                row.UsePassword.Checked=item.GetAttribute("passwordEnabled")=="true";
                int value;
                if(int.TryParse(item.GetAttribute("quality"),out value) && value>=0 && value<=2) row.Quality.SelectedIndex=value;
                row.Aspect.SelectedIndex=item.GetAttribute("followAspect")=="true"?1:0;
                row.Rate.SelectedIndex=item.GetAttribute("fps")=="auto"?2:item.GetAttribute("fps")=="30"?0:1;
                if(int.TryParse(item.GetAttribute("previewQuality"),out value) && value>=0 && value<=2) row.PreviewQuality.SelectedIndex=value;
            }
        } catch(XmlException) {} catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void SavePreferences() {
        if(loading) return;
        try {
            Directory.CreateDirectory(Path.Combine(root,"state"));
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencesPath));
            var doc=new XmlDocument(); var settings=doc.CreateElement("Inputs"); settings.SetAttribute("count",inputCount.Value.ToString()); doc.AppendChild(settings);
            if(!string.IsNullOrEmpty(preferredMicrophoneDevice)) settings.SetAttribute("microphoneDevice",preferredMicrophoneDevice);
            for(int i=0;i<4;i++) {
                var row=rows[i]; var item=doc.CreateElement("Input"); item.SetAttribute("index",i.ToString()); item.SetAttribute("name",row.Name.Text);
                item.SetAttribute("type",row.Type.SelectedIndex==0?"AirPlay":row.Type.SelectedIndex==1?"Android":"Windows");
                item.SetAttribute("capture",row.Method.SelectedIndex==4?"scrcpy-network":row.Method.SelectedIndex==3?"scrcpy-usb":row.Method.SelectedIndex==2?"smartview":row.Method.SelectedIndex==1?"program":"wireless");
                item.SetAttribute("quality",row.Quality.SelectedIndex.ToString());
                item.SetAttribute("followAspect",row.Aspect.SelectedIndex==1?"true":"false");
                item.SetAttribute("fps",row.Rate.SelectedIndex==0?"30":row.Rate.SelectedIndex==1?"60":"auto");
                item.SetAttribute("previewQuality",row.PreviewQuality.SelectedIndex.ToString());
                item.SetAttribute("audioEnabled",row.AudioEnabled.Checked?"true":"false"); item.SetAttribute("muted",row.Muted.Checked?"true":"false"); item.SetAttribute("volume",row.Volume.Value.ToString());
                item.SetAttribute("passwordEnabled",row.UsePassword.Checked?"true":"false"); settings.AppendChild(item);
            }
            using(var writer=XmlWriter.Create(PreferencesPath+".tmp",new XmlWriterSettings{Encoding=new UTF8Encoding(false),Indent=true})) doc.Save(writer);
            if(File.Exists(PreferencesPath)) File.Replace(PreferencesPath+".tmp",PreferencesPath,null); else File.Move(PreferencesPath+".tmp",PreferencesPath);
        } catch(IOException) { status.Text="無法儲存設定，請確認資料夾可寫入。"; }
        catch(UnauthorizedAccessException) { status.Text="無法儲存設定，請確認資料夾可寫入。"; }
    }
    [STAThread] static int Main() {
        Application.EnableVisualStyles(); bool created;
        using(var mutex=new Mutex(true,"Local\\WirelessScreenToOMT",out created)) {
            if(!created) { MessageBox.Show("請先關閉原本的接收工具，再開啟新版。"); return 1; }
            using(var app=new ScreenToOmt()) Application.Run(app);
        }
        return 0;
    }
}
