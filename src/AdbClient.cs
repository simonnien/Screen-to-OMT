using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

sealed class AndroidDevice {
    public string Serial,State,Model;
    public bool Network { get { return Serial.Contains(":") || Serial.EndsWith("._tcp",StringComparison.OrdinalIgnoreCase); } }
    public override string ToString() { return (string.IsNullOrEmpty(Model)?"Android":Model.Replace('_',' '))+" — "+Serial+(State=="device"?"":"（"+State+"）"); }
}

sealed class AdbClient {
    readonly string executable;
    public AdbClient(string root) { executable=Path.Combine(root,"vendor","scrcpy","adb.exe"); }
    public static void ValidateSerial(string serial) {
        if(string.IsNullOrEmpty(serial) || serial.StartsWith("-") || !Regex.IsMatch(serial,@"\A[A-Za-z0-9_.:\[\]%-]{1,200}\z"))
            throw new ArgumentException("裝置識別碼無效，請更新裝置清單。");
    }
    public static string ValidateEndpoint(string endpoint) {
        string value=(endpoint??"").Trim(); Uri uri; IPAddress address; int port;
        if(!Uri.TryCreate("tcp://"+value,UriKind.Absolute,out uri) || !IPAddress.TryParse(uri.Host.Trim('[',']'),out address) ||
            uri.AbsolutePath!="/" || uri.UserInfo.Length!=0 || uri.Query.Length!=0 || uri.Fragment.Length!=0 ||
            !int.TryParse(value.Substring(value.LastIndexOf(':')+1),out port) || port<1 || port>65535 || uri.Port!=port)
            throw new ArgumentException("請輸入手機顯示的 IP:連接埠，例如 192.168.1.20:37123。");
        return address.AddressFamily==System.Net.Sockets.AddressFamily.InterNetworkV6?"["+address+"]:"+port:address+":"+port;
    }
    public static List<AndroidDevice> ParseDevices(string text) {
        var devices=new List<AndroidDevice>();
        foreach(string line in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)) {
            var fields=Regex.Split(line.Trim(),@"\s+");
            if(fields.Length<2 || (fields[1]!="device" && fields[1]!="unauthorized" && fields[1]!="offline")) continue;
            try { ValidateSerial(fields[0]); } catch(ArgumentException) { continue; }
            var item=new AndroidDevice {Serial=fields[0],State=fields[1]};
            foreach(var field in fields) if(field.StartsWith("model:",StringComparison.Ordinal)) item.Model=field.Substring(6);
            devices.Add(item);
        }
        return devices;
    }
    public async Task<List<AndroidDevice>> Devices() { return ParseDevices(await Run("devices -l",null,12000)); }
    public async Task Pair(string endpoint,string code) {
        endpoint=ValidateEndpoint(endpoint);
        if(!Regex.IsMatch(code??"",@"\A[0-9]{6}\z")) throw new ArgumentException("配對碼需為手機顯示的 6 位數字。");
        string response=await Run("pair "+endpoint,code,20000);
        if(response.IndexOf("Successfully paired",StringComparison.OrdinalIgnoreCase)<0) throw new IOException("配對未成功。請重新開啟手機的配對碼頁面，確認配對連接埠及配對碼。");
    }
    public async Task Connect(string endpoint) {
        endpoint=ValidateEndpoint(endpoint);
        string response=await Run("connect "+endpoint,null,15000);
        if(response.IndexOf("connected to",StringComparison.OrdinalIgnoreCase)<0) throw new IOException("連線未成功。請確認同一網路、手機無線偵錯已開啟，並使用連線連接埠。");
    }
    internal async Task<string> Run(string arguments,string input,int timeout) {
        if(!File.Exists(executable)) throw new FileNotFoundException("缺少 scrcpy／ADB 元件，請放入 vendor/scrcpy。",executable);
        using(var process=new Process { StartInfo=new ProcessStartInfo(executable,arguments) {
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(executable),
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true } }) {
            process.Start();
            var output=process.StandardOutput.ReadToEndAsync(); var error=process.StandardError.ReadToEndAsync();
            if(input!=null) await process.StandardInput.WriteLineAsync(input);
            process.StandardInput.Close();
            bool exited=await Task.Run(()=>process.WaitForExit(timeout));
            if(!exited) { try { process.Kill(); } catch(InvalidOperationException) {} await Task.WhenAll(output,error); throw new IOException("裝置連線逾時，請檢查手機上的授權或配對提示。"); }
            await Task.WhenAll(output,error);
            // ADB responses may contain serials or pairing details. Keep them out of logs and UI errors.
            if(process.ExitCode!=0) throw new IOException("ADB 操作失敗，請確認手機授權、網路及連接埠。");
            return output.Result;
        }
    }
}
