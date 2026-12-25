import Foundation
import Darwin

enum InputFailure: LocalizedError {
    case message(String)
    var errorDescription: String? { if case .message(let text)=self { return text }; return nil }
}

enum InputValidation {
    static func serial(_ value: String) throws -> String {
        guard value.range(of: #"\A[A-Za-z0-9_.:\[\]%-]{1,200}\z"#, options: .regularExpression) != nil,
              !value.hasPrefix("-") else { throw InputFailure.message("設備識別碼無效，請更新清單。") }
        return value
    }
    static func name(_ value: String) throws -> String {
        let text=value.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty, text.count<=40, !text.unicodeScalars.contains(where: { CharacterSet.controlCharacters.contains($0) }) else {
            throw InputFailure.message("輸入名稱需為 1–40 個字，不能包含控制字元。")
        }
        return text
    }
    static func endpoint(_ value: String) throws -> String {
        let text=value.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let url=URLComponents(string: "tcp://"+text), let rawHost=url.host, let port=url.port,
              (1...65535).contains(port), url.user==nil, url.password==nil, url.query==nil, url.fragment==nil,
              url.path.isEmpty || url.path=="/", !text.hasSuffix("/") else {
            throw InputFailure.message("請輸入手機顯示的 IP:連接埠。")
        }
        let host=rawHost.trimmingCharacters(in: CharacterSet(charactersIn: "[]"))
        var v4=in_addr(),v6=in6_addr()
        if host.withCString({inet_pton(AF_INET,$0,&v4)})==1 { return "\(host):\(port)" }
        if host.withCString({inet_pton(AF_INET6,$0,&v6)})==1 { return "[\(host)]:\(port)" }
        throw InputFailure.message("請使用 IP 位址及連接埠，不使用主機名稱。")
    }
    static func pairCode(_ value: String) throws -> String {
        guard value.range(of: #"\A[0-9]{6}\z"#,options:.regularExpression) != nil else {
            throw InputFailure.message("配對碼需為 6 位數字。")
        }
        return value
    }
}

struct AndroidDevice: Identifiable, Equatable {
    let serial: String
    let state: String
    let model: String
    var id: String { serial }
    var network: Bool { serial.contains(":") || serial.hasSuffix("._tcp") }
    var label: String { "\(model.replacingOccurrences(of: "_",with: " ")) — \(serial)"+(state=="device" ? "" : "（\(state)）") }
    static func parse(_ text: String) -> [AndroidDevice] {
        text.split(whereSeparator: \.isNewline).compactMap { line in
            let fields=line.split(whereSeparator: \.isWhitespace).map(String.init)
            guard fields.count>=2, ["device","offline","unauthorized"].contains(fields[1]),
                  (try? InputValidation.serial(fields[0])) != nil else { return nil }
            return AndroidDevice(serial:fields[0],state:fields[1],model:fields.first(where:{$0.hasPrefix("model:")}).map{String($0.dropFirst(6))} ?? "Android")
        }
    }
}

final class OutputBuffer: @unchecked Sendable {
    private let lock=NSLock()
    private var bytes=Data()
    func read(_ handle: FileHandle) {
        while true {
            let chunk=handle.readData(ofLength:4096)
            if chunk.isEmpty { return }
            lock.lock(); if bytes.count<16384 { bytes.append(chunk.prefix(16384-bytes.count)) }; lock.unlock()
        }
    }
    var text: String { lock.lock(); defer{lock.unlock()}; return String(decoding:bytes,as:UTF8.self) }
}

enum CommandRunner {
    static func run(_ executable: URL,_ arguments: [String],input: String?=nil,timeout: TimeInterval=15) async throws -> String {
        try await withCheckedThrowingContinuation { continuation in
            DispatchQueue.global(qos:.userInitiated).async {
                let process=Process(),output=Pipe(),error=Pipe(),stdin=Pipe()
                process.executableURL=executable; process.arguments=arguments
                process.standardOutput=output; process.standardError=error; process.standardInput=stdin
                do {
                    try process.run()
                    let out=OutputBuffer(),err=OutputBuffer(),readers=DispatchGroup()
                    readers.enter(); DispatchQueue.global().async { out.read(output.fileHandleForReading); readers.leave() }
                    readers.enter(); DispatchQueue.global().async { err.read(error.fileHandleForReading); readers.leave() }
                    if let input=input { stdin.fileHandleForWriting.write(Data((input+"\n").utf8)) }
                    try? stdin.fileHandleForWriting.close()
                    let deadline=Date().addingTimeInterval(timeout)
                    while process.isRunning && Date()<deadline { Thread.sleep(forTimeInterval:0.02) }
                    if process.isRunning {
                        process.terminate(); Thread.sleep(forTimeInterval:0.2)
                        if process.isRunning { kill(process.processIdentifier,SIGKILL) }
                        process.waitUntilExit(); readers.wait()
                        throw InputFailure.message("連線逾時，請確認手機的授權／配對提示。")
                    }
                    process.waitUntilExit(); readers.wait()
                    guard process.terminationStatus==0 else { throw InputFailure.message("ADB 操作失敗，請確認手機授權及連接埠。") }
                    continuation.resume(returning:out.text)
                } catch { continuation.resume(throwing:error) }
            }
        }
    }
}

struct RuntimePaths {
    let root: URL
    init(root: URL=Bundle.main.resourceURL!.appendingPathComponent("Runtime")) { self.root=root }
    var architecture: String {
        #if arch(arm64)
        return "arm64"
        #else
        return "x86_64"
        #endif
    }
    var directory: URL { root.appendingPathComponent(architecture) }
    var adb: URL { directory.appendingPathComponent("adb") }
    var scrcpy: URL { directory.appendingPathComponent("scrcpy") }
    var server: URL { directory.appendingPathComponent("scrcpy-server") }
}

struct AndroidClient {
    let paths: RuntimePaths
    func devices() async throws -> [AndroidDevice] { AndroidDevice.parse(try await CommandRunner.run(paths.adb,["devices","-l"])) }
    func pair(_ endpoint: String,code: String) async throws {
        let address=try InputValidation.endpoint(endpoint),secret=try InputValidation.pairCode(code)
        let result=try await CommandRunner.run(paths.adb,["pair",address],input:secret,timeout:20)
        guard result.localizedCaseInsensitiveContains("Successfully paired") else { throw InputFailure.message("配對未成功，請重新取得手機配對碼與配對連接埠。") }
    }
    func connect(_ endpoint: String) async throws {
        let result=try await CommandRunner.run(paths.adb,["connect",try InputValidation.endpoint(endpoint)])
        guard result.localizedCaseInsensitiveContains("connected to") else { throw InputFailure.message("連線未成功，請使用無線偵錯主頁的連線連接埠。") }
    }
}

func scrcpyArguments(serial: String,title: String,width: Int,height: Int,fps: Int,followAspect: Bool=false) throws -> [String] {
    let device=try InputValidation.serial(serial)
    guard [(960,540),(1280,720),(1920,1080)].contains(where:{$0.0==width && $0.1==height}),[0,30,60].contains(fps) else {
        throw InputFailure.message("不支援的畫質／幀率設定。")
    }
    var args=["--serial=\(device)","--window-title=\(title)","--window-borderless","--window-width=\(width)","--window-height=\(height)","--max-size=\(width)","--video-codec=h264","--video-bit-rate=12M","--no-audio","--no-control"]
    if followAspect { args.removeAll { $0.hasPrefix("--window-width=") || $0.hasPrefix("--window-height=") } }
    if fps>0 { args.append("--max-fps=\(fps)") }
    return args
}
