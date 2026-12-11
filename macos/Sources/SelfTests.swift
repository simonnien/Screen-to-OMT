import Foundation

func runSelfTests() throws {
    func check(_ condition: Bool,_ message: String) throws { if !condition { throw InputFailure.message(message) } }
    func rejects(_ value: String) throws {
        do { _=try InputValidation.endpoint(value) } catch { return }
        throw InputFailure.message("Unsafe endpoint accepted")
    }
    let devices=AndroidDevice.parse("List of devices attached\nUSB001 device model:Galaxy_Test\n192.168.1.20:37123 device model:Phone\nadb-test._adb-tls-connect._tcp device\nUSB002 unauthorized\nUSB003 offline\n")
    try check(devices.count==5,"Device parser lost authorization states")
    try check(!devices[0].network && devices[1].network && devices[2].network,"USB/network filters overlap")
    try check(devices[3].state=="unauthorized" && devices[4].state=="offline","Authorization state lost")
    try check(try InputValidation.endpoint("192.168.1.20:37123")=="192.168.1.20:37123","IPv4 rejected")
    try check(try InputValidation.endpoint("[::1]:37123")=="[::1]:37123","IPv6 rejected")
    for value in ["127.0.0.1","127.0.0.1:0","127.0.0.1:65536","127.0.0.1:5555/path","user@127.0.0.1:5555","example.com:5555","127.0.0.1:5555 --x"] { try rejects(value) }
    let usb=try scrcpyArguments(serial:"USB001",title:"test",width:1920,height:1080,fps:60)
    try check(usb.contains("--serial=USB001") && usb.contains("--max-fps=60") && usb.contains("--no-control"),"Explicit device/rate selection lost")
    let unlimited=try scrcpyArguments(serial:"192.168.1.20:37123",title:"test",width:1280,height:720,fps:0)
    try check(!unlimited.contains(where:{$0.hasPrefix("--max-fps")}),"Maximum mode was capped")
    let paths=RuntimePaths()
    try check(FileManager.default.isExecutableFile(atPath:paths.adb.path) && FileManager.default.isExecutableFile(atPath:paths.scrcpy.path),"Bundled Android runtimes missing")
    for (tool,args) in [(paths.adb,["version"]),(paths.scrcpy,["--version"])] {
        let process=Process(); process.executableURL=tool; process.arguments=args
        process.standardOutput=FileHandle.nullDevice; process.standardError=FileHandle.nullDevice
        try process.run(); process.waitUntilExit(); try check(process.terminationStatus==0,"Bundled runtime cannot execute on this architecture")
    }
    try check(sto_self_test()==0,"Native OMT video/audio/gain/mute and framed PCM checks failed")
}
