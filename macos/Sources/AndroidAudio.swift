import Foundation
import Darwin

@MainActor final class AndroidAudioSession {
    private let paths=RuntimePaths()
    private let serial: String
    private let remote="/data/local/tmp/sto-audio-"+UUID().uuidString.replacingOccurrences(of:"-",with:"")+".jar"
    private var port=0
    private var stopping=false
    private var process: Process?
    private var socket: Int32 = -1
    private var reader: DispatchGroup?
    init(serial: String) { self.serial=serial }
    func start(deliver: @escaping (Data)->Void,ended: @escaping ()->Void) async throws {
        _=try InputValidation.serial(serial)
        _=try await CommandRunner.run(paths.adb,["-s",serial,"push",paths.server.path,remote])
        guard !stopping else { throw CancellationError() }
        let scid=String(format:"%08x",UInt32.random(in:0...0x7fffffff))
        let text=try await CommandRunner.run(paths.adb,["-s",serial,"forward","tcp:0","localabstract:scrcpy_"+scid])
        guard let assigned=Int(text.trimmingCharacters(in:.whitespacesAndNewlines)),(1...65535).contains(assigned) else { throw InputFailure.message("無法建立 Android 音訊通道。") }
        port=assigned
        guard !stopping else { throw CancellationError() }
        let child=Process(); process=child; child.executableURL=paths.adb
        child.arguments=["-s",serial,"shell","CLASSPATH="+remote,"app_process","/","com.genymobile.scrcpy.Server","5.0.1","scid="+scid,
            "video=false","audio=true","control=false","audio_codec=raw","audio_source=output","tunnel_forward=true","send_device_meta=false","send_dummy_byte=true","send_stream_meta=true","send_frame_meta=true","cleanup=false"]
        child.standardOutput=FileHandle.nullDevice; child.standardError=FileHandle.nullDevice; try child.run()
        let fd: Int32 = await withCheckedContinuation { continuation in
            DispatchQueue.global(qos:.userInitiated).async { continuation.resume(returning:sto_audio_connect(Int32(assigned))) }
        }
        guard fd>=0 else { throw InputFailure.message("音訊無法連線；需 Android 11+，請解鎖手機後重啟此路。") }
        guard !stopping else { sto_audio_shutdown(fd); sto_audio_close(fd); throw CancellationError() }
        socket=fd
        let group=DispatchGroup(); reader=group; group.enter()
        DispatchQueue.global(qos:.userInitiated).async {
            defer{group.leave()}
            var bytes=[UInt8](repeating:0,count:4096)
            while true {
                let count=sto_audio_read(fd,&bytes)
                if count<=0 { break }
                deliver(Data(bytes.prefix(Int(count))))
            }
            ended()
        }
    }
    func stop() async {
        stopping=true
        let fd=socket; socket = -1
        if fd>=0 { sto_audio_shutdown(fd) }
        if let group=reader {
            await withCheckedContinuation { continuation in group.notify(queue:.global()) { continuation.resume() } }
            reader=nil
        }
        if fd>=0 { sto_audio_close(fd) }
        if let child=process,child.isRunning { child.terminate() }
        process=nil
        if port>0 { _=try? await CommandRunner.run(paths.adb,["-s",serial,"forward","--remove","tcp:\(port)"],timeout:3); port=0 }
        _=try? await CommandRunner.run(paths.adb,["-s",serial,"shell","rm","-f",remote],timeout:3)
    }
}
