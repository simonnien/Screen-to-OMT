import AppKit
import SwiftUI
import Combine
import Darwin

@MainActor
final class InputModel: ObservableObject, Identifiable {
    let id: Int
    private let paths=RuntimePaths()
    @Published var name: String { didSet{save()} }
    @Published var network: Bool { didSet{serial=""; devices=[]; save()} }
    @Published var followAspect: Bool { didSet{save()} }
    @Published var quality: Int { didSet{save()} }
    @Published var fps: Int { didSet{save()} }
    @Published var audioEnabled: Bool { didSet{save()} }
    @Published var muted: Bool { didSet{updateAudio();save()} }
    @Published var volume: Double { didSet{updateAudio();save()} }
    @Published var audioStatus="聲音已關閉"
    @Published var previewMonitoring=false { didSet{previewMonitorError=nil; capture?.setPreviewMonitoring(previewMonitoring && audioEnabled)} }
    @Published var previewMonitorError: String?
    @Published var serial=""
    @Published var devices=[AndroidDevice]()
    @Published var status="更新清單並選取手機。"
    @Published var preview: NSImage?
    @Published var isBusy=false
    @Published var isRunning=false
    @Published var isRefreshing=false
    @Published private(set) var isStopping=false
    private(set) var activeSerial: String?
    private var generation: UUID?
    private var refreshGeneration=UUID()
    private var process: Process?
    private var capture: WindowCapture?
    private var audio: AndroidAudioSession?

    init(index: Int) {
        id=index; let defaults=UserDefaults.standard,prefix="input.\(index)."
        name=defaults.string(forKey:prefix+"name") ?? "Screen Input \(index+1)"
        network=defaults.bool(forKey:prefix+"network")
        followAspect=defaults.bool(forKey:prefix+"followAspect")
        let storedQuality=defaults.object(forKey:prefix+"quality") as? Int ?? 1
        quality=(0...2).contains(storedQuality) ? storedQuality : 1
        let storedFPS=defaults.object(forKey:prefix+"fps") as? Int ?? 60
        fps=[0,30,60].contains(storedFPS) ? storedFPS : 60
        audioEnabled=defaults.bool(forKey:prefix+"audioEnabled"); muted=defaults.bool(forKey:prefix+"muted")
        let storedVolume=defaults.object(forKey:prefix+"volume") as? Double ?? 100
        volume=storedVolume.isFinite ? max(0,min(100,storedVolume)) : 100
    }
    private func save() {
        let prefix="input.\(id).",defaults=UserDefaults.standard
        defaults.set(name,forKey:prefix+"name"); defaults.set(network,forKey:prefix+"network")
        defaults.set(followAspect,forKey:prefix+"followAspect"); defaults.set(quality,forKey:prefix+"quality"); defaults.set(fps,forKey:prefix+"fps")
        defaults.set(audioEnabled,forKey:prefix+"audioEnabled"); defaults.set(muted,forKey:prefix+"muted"); defaults.set(volume,forKey:prefix+"volume")
    }
    private func updateAudio() {
        capture?.setAudio(enabled:audioEnabled,muted:muted,volume:Int(volume))
        capture?.setPreviewMonitoring(previewMonitoring && audioEnabled)
    }
    func refresh() async {
        let token=UUID(); refreshGeneration=token; isRefreshing=true
        defer{if refreshGeneration==token { isRefreshing=false }}
        do {
            let matches=try await AndroidClient(paths:paths).devices().filter{$0.network==network}
            guard refreshGeneration==token else { return }
            devices=matches
            if !devices.contains(where:{$0.serial==serial}) { serial=devices.count==1 ? devices[0].serial : "" }
            if !isRunning && !isBusy { status=devices.isEmpty ? "未找到設備，請檢查手機授權或先完成網路配對。" : "選擇設備後按開始。" }
        } catch { if refreshGeneration==token { status=error.localizedDescription } }
    }
    func start() async -> Bool {
        guard !isBusy,!isRunning else { return isRunning }
        let token=UUID(); generation=token; isBusy=true; activeSerial=serial
        do {
            let sourceName=try InputValidation.name(name)
            _=try InputValidation.serial(serial)
            let device=try await AndroidClient(paths:paths).devices().first(where:{$0.serial==serial && $0.network==network})
            guard generation==token else { return false }
            guard device?.state=="device" else { throw InputFailure.message("手機尚未授權或已離線，請確認偵錯提示後更新清單。") }
            guard CGPreflightScreenCaptureAccess() || CGRequestScreenCaptureAccess() else {
                throw InputFailure.message("請到系統設定 → 隱私權與安全性 → 螢幕錄製，允許 Screen to OMT，必要時重新開啟程式。")
            }
            let width=[960,1280,1920][quality],height=[540,720,1080][quality]
            let title="STO-"+UUID().uuidString
            let child=Process(); child.executableURL=paths.scrcpy
            child.arguments=try scrcpyArguments(serial:serial,title:title,width:width,height:height,fps:fps,followAspect:followAspect)
            var environment=ProcessInfo.processInfo.environment
            environment["ADB"]=paths.adb.path; environment["SCRCPY_SERVER_PATH"]=paths.server.path
            child.environment=environment; child.currentDirectoryURL=paths.directory
            child.standardOutput=FileHandle.nullDevice; child.standardError=FileHandle.nullDevice
            process=child; status="正在開啟手機畫面…"; try child.run()
            let window=try await findScrcpyWindow(process:child,title:title,isCurrent:{self.generation==token})
            guard generation==token else { return false }
            let receiver=WindowCapture(width:width,height:height,fps:fps,followAspect:followAspect); capture=receiver
            receiver.onPreview={ [weak self] image in Task { @MainActor in
                guard let self=self,self.generation==token else { return }
                self.preview=NSImage(cgImage:image,size:NSSize(width:image.width,height:image.height))
            }}
            receiver.onRate={ [weak self] rate in Task { @MainActor in
                guard let self=self,self.generation==token else { return }
                self.status="\(width)×\(height)｜\(String(format:"%.1f",rate)) fps"
            }}
            receiver.onFailure={ [weak self] message in Task { @MainActor in
                guard let self=self,self.generation==token else { return }
                await self.stop(); self.status=message
            }}
            try await receiver.start(window:window,name:sourceName)
            guard generation==token else { return false }
            updateAudio()
            if audioEnabled {
                audioStatus="音訊連線中…"
                let session=AndroidAudioSession(serial:serial); audio=session
                do {
                    try await session.start(deliver:{ [weak self] pcm in
                        receiver.receiveAudio(pcm)
                        Task { @MainActor in guard let self=self,self.generation==token else { return }; if self.audioStatus != "音訊傳送中" { self.audioStatus="音訊傳送中" }; self.previewMonitorError=self.capture?.monitorError }
                    },ended:{ [weak self] in Task { @MainActor in guard let self=self,self.generation==token else { return }; self.audioStatus="音訊已中斷，請重新開始此路。" } })
                    if generation != token { await session.stop() }
                } catch { await session.stop(); if generation==token { audioStatus=error.localizedDescription } }
            } else { audioStatus="聲音已關閉" }
            guard generation==token else { await audio?.stop(); audio=nil; return false }
            isRunning=true; isBusy=false; status="已開始，OMT 來源：\(sourceName)"
            child.terminationHandler={ [weak self] _ in Task { @MainActor in
                guard let self=self,self.generation==token else { return }
                await self.stop(); self.status="設備已斷線，畫面已清黑。請重新開始。"
            }}
            if !child.isRunning { await stop(); status="手機畫面已結束，請重新開始。"; return false }
            return true
        } catch {
            if generation==token { await stop(); status=error.localizedDescription }
            return false
        }
    }
    func stop() async {
        if isStopping { return }; isStopping=true
        defer{isStopping=false}
        generation=nil; isBusy=true; isRunning=false; preview=nil
        let sound=audio; audio=nil; await sound?.stop(); audioStatus="聲音已停止"
        let receiver=capture,child=process; capture=nil; process=nil; child?.terminationHandler=nil
        await receiver?.stop()
        if let child=child,child.isRunning {
            child.terminate()
            for _ in 0..<20 where child.isRunning { try? await Task.sleep(nanoseconds:100_000_000) }
            if child.isRunning { kill(child.processIdentifier,SIGKILL) }
        }
        activeSerial=nil; isBusy=false; status="已停止"
    }
}

@MainActor
final class MainModel: ObservableObject {
    static let shared=MainModel()
    let inputs=(0..<4).map{InputModel(index:$0)}
    @Published var count: Int { didSet{UserDefaults.standard.set(count,forKey:"inputCount")} }
    @Published var allBusy=false
    private var subscriptions=[AnyCancellable]()
    var active: Bool { inputs.contains{$0.isBusy || $0.isRunning} }
    private init() {
        let saved=UserDefaults.standard.integer(forKey:"inputCount"); count=(1...4).contains(saved) ? saved : 1
        for input in inputs { input.objectWillChange.sink{ [weak self] in self?.objectWillChange.send() }.store(in:&subscriptions) }
    }
    func start(_ input: InputModel) async -> Bool {
        do {
            let name=try InputValidation.name(input.name)
            if inputs.prefix(count).contains(where:{$0.id != input.id && $0.name.trimmingCharacters(in:.whitespacesAndNewlines).localizedCaseInsensitiveCompare(name) == .orderedSame}) {
                throw InputFailure.message("各路輸入名稱不能重複。")
            }
            if inputs.contains(where:{$0.id != input.id && $0.activeSerial==input.serial && !input.serial.isEmpty}) {
                throw InputFailure.message("該設備已用於其他輸入。")
            }
            return await input.start()
        } catch { input.status=error.localizedDescription; return false }
    }
    func startAll() async {
        guard !allBusy else { return }; allBusy=true
        defer{allBusy=false}
        for input in inputs.prefix(count) where !input.isRunning { if !(await start(input)) { break } }
    }
    func stopAll() async {
        allBusy=true
        for input in inputs { await input.stop() }
        allBusy=false
    }
}
