using System;

static class ScrcpyChecks {
    static void Check(bool condition,string message) { if(!condition) throw new Exception(message); }
    static void Invalid(Action action) { try { action(); } catch(ArgumentException) { return; } throw new Exception("Unsafe value accepted"); }
    static int Main() {
        try {
            var devices=AdbClient.ParseDevices("List of devices attached\r\nUSB001 device product:test model:Galaxy_Test transport_id:1\n192.168.1.20:37123 device model:Android\nadb-test-token._adb-tls-connect._tcp device model:Phone\nUSB002 unauthorized\nUSB003 offline\n* daemon started successfully\n");
            Check(devices.Count==5,"Device list parser lost authorization states");
            Check(!devices[0].Network && devices[1].Network && devices[2].Network,"USB/network selection mixed");
            Check(devices[3].State=="unauthorized" && devices[4].State=="offline","Authorization state ignored");
            Check(AdbClient.ValidateEndpoint("192.168.1.20:37123")=="192.168.1.20:37123","IPv4 endpoint rejected");
            Check(AdbClient.ValidateEndpoint("[fe80::1]:37123")=="[fe80::1]:37123","IPv6 endpoint rejected");
            foreach(string text in new[]{"127.0.0.1","127.0.0.1:0","127.0.0.1:65536","127.0.0.1:5555/path","user@127.0.0.1:5555","example.com:5555","127.0.0.1:5555 --x"})
                Invalid(()=>AdbClient.ValidateEndpoint(text));
            foreach(string serial in new[]{"--select-usb","USB001 --other","USB\"001","USB\n001"}) Invalid(()=>AdbClient.ValidateSerial(serial));
            string title="WSO-"+new string('a',32);
            string usb=ScrcpySession.Arguments("USB001",title,1920,1080,60);
            string automatic=ScrcpySession.Arguments("USB001",title,1280,720,60,true);
            Check(!automatic.Contains("--window-width") && !automatic.Contains("--window-height") && automatic.Contains("--max-size=1280"),"Auto aspect forced a 16:9 source window");
            Check(usb.Contains("--serial=USB001") && usb.Contains("--max-fps=60") && usb.Contains("--no-control"),"Explicit selection or display-only mode lost");
            string network=ScrcpySession.Arguments("192.168.1.20:37123",title,1280,720,0);
            Check(network.Contains("--serial=192.168.1.20:37123") && !network.Contains("--max-fps"),"Unlimited source rate was capped");
            Invalid(()=>ScrcpySession.Arguments("USB001",title,1920,720,60));
            Console.WriteLine("PASS: USB/network device isolation, authorization states, endpoint/argument validation and maximum FPS arguments");
            return 0;
        } catch(Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
}
