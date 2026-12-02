using System;
using System.Drawing;
using System.Windows.Forms;

sealed class AndroidNetworkDialog : Form {
    readonly TextBox pairAddress=new TextBox {Left=145,Top=95,Width=270,MaxLength=100};
    readonly TextBox pairCode=new TextBox {Left=145,Top=133,Width=140,MaxLength=6,UseSystemPasswordChar=true};
    readonly TextBox connectAddress=new TextBox {Left=145,Top=233,Width=270,MaxLength=100};
    readonly Label status=new Label {Left=20,Top=320,Width=480,Height=65};
    readonly Button pair=new Button {Left=300,Top=130,Width=115,Text="配對",Height=30};
    readonly Button connect=new Button {Left=300,Top=275,Width=115,Text="連線",Height=30};
    bool busy;
    public AndroidNetworkDialog(string root) {
        Text="Android 網路配對"; ClientSize=new Size(525,395); Font=new Font("Microsoft JhengHei UI",10); FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false; MinimizeBox=false; StartPosition=FormStartPosition.CenterParent;
        Controls.AddRange(new Control[]{
            new Label {Left=20,Top=15,Width=485,Height=70,Text="手機與電腦連同一網路。手機：開發人員選項 → 無線偵錯。\n首次使用先開啟「使用配對碼配對裝置」，輸入該頁的 IP:連接埠及配對碼。"},
            new Label {Left=20,Top=98,Width=125,Text="配對 IP:連接埠"},pairAddress,
            new Label {Left=20,Top=136,Width=115,Text="6 位配對碼"},pairCode,pair,
            new Label {Left=20,Top=180,Width=485,Height=48,Text="完成配對後，回到手機「無線偵錯」主頁。\n使用主頁的連線 IP:連接埠，通常與配對連接埠不同。"},
            new Label {Left=20,Top=236,Width=125,Text="連線 IP:連接埠"},connectAddress,connect,status});
        var adb=new AdbClient(root);
        pair.Click+=async delegate {
            SetBusy(true); status.Text="正在配對…";
            try { await adb.Pair(pairAddress.Text,pairCode.Text); status.Text="已配對。請輸入無線偵錯主頁的連線 IP:連接埠，再按連線。"; }
            catch(Exception error) { status.Text=error.Message; }
            finally { pairCode.Clear(); SetBusy(false); }
        };
        connect.Click+=async delegate {
            SetBusy(true); status.Text="正在連線…";
            try { await adb.Connect(connectAddress.Text); SetBusy(false); DialogResult=DialogResult.OK; Close(); }
            catch(Exception error) { status.Text=error.Message; }
            finally { if(!IsDisposed) SetBusy(false); }
        };
        FormClosing+=delegate(object sender,FormClosingEventArgs args) { if(busy) args.Cancel=true; };
    }
    void SetBusy(bool value) { busy=value; pair.Enabled=connect.Enabled=pairAddress.Enabled=pairCode.Enabled=connectAddress.Enabled=!value; }
}
