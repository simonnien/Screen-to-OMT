import AppKit
import ScreenCaptureKit
import CoreMedia
import CoreVideo
import CoreImage

// Video state is confined to queue; callbacks are configured before start.
final class WindowCapture: NSObject, SCStreamOutput, SCStreamDelegate, @unchecked Sendable {
    private let queue=DispatchQueue(label:"ScreenToOMT.capture",qos:.userInitiated)
    private let previewQueue=DispatchQueue(label:"ScreenToOMT.preview",qos:.userInitiated)
    private let previewSlot=DispatchSemaphore(value:1)
    private let context=CIContext(options:[.cacheIntermediates:false])
    private let background=CGColor(gray:0,alpha:1)
    private var sender: UnsafeMutableRawPointer?
    private var stream: SCStream?
    private var heartbeat: DispatchSourceTimer?
    private var latest: CVPixelBuffer?
    private var active=false
    private var audioEnabled=false,audioMuted=false
    private var audioVolume: Int32=100
    private let monitor=AudioPreview()
    var monitorError: String? { monitor.error }
    func setPreviewMonitoring(_ value: Bool) { monitor.setEnabled(value) }
    private var lastAudio = -100.0
    private let silentAudio=Data(repeating:0,count:19200)
    private var lastFrame=0.0,lastPreview=0.0,rateStart=0.0
    private var frameCount=0,measuredRate=60
    private var width: Int,height: Int
    private let maximumEdge: Int,requestedRate: Int,followAspect: Bool
    private var geometryTask: Task<Void,Never>?
    var onPreview: ((CGImage)->Void)?
    var onRate: ((Double)->Void)?
    var onFailure: ((String)->Void)?

    init(width: Int,height: Int,fps: Int,followAspect: Bool=false) {
        self.width=width; self.height=height; maximumEdge=width; requestedRate=fps; self.followAspect=followAspect
    }
    private func dimensions(_ rect: CGRect) -> (Int,Int) {
        guard rect.width.isFinite,rect.height.isFinite,rect.width>0,rect.height>0 else { return (maximumEdge,maximumEdge*9/16) }
        let scale=Double(maximumEdge)/max(rect.width,rect.height)
        return (max(2,Int(rect.width*scale)/2*2),max(2,Int(rect.height*scale)))
    }
    func setAudio(enabled: Bool,muted: Bool,volume: Int) {
        queue.async {
            if self.audioMuted != muted || volume==0 { self.monitor.reset() }
            self.audioEnabled=enabled; self.audioMuted=muted; self.audioVolume=Int32(max(0,min(100,volume)))
        }
    }
    func receiveAudio(_ pcm: Data) {
        // Backpressure bounds audio: the reader waits instead of growing a queue.
        queue.sync {
            guard active,audioEnabled,let sender=sender else { return }
            lastAudio=ProcessInfo.processInfo.systemUptime
            monitor.enqueue(pcm,volume:Int(audioVolume),muted:audioMuted)
            pcm.withUnsafeBytes { bytes in
                _=sto_send_pcm16(sender,bytes.bindMemory(to:UInt8.self).baseAddress,Int32(pcm.count),audioVolume,audioMuted ? 1 : 0,Int64(lastAudio*10_000_000))
            }
        }
    }
    private func sendSilence(_ time: Double) {
        guard audioEnabled,let sender=sender else { return }
        silentAudio.withUnsafeBytes { bytes in _=sto_send_pcm16(sender,bytes.bindMemory(to:UInt8.self).baseAddress,Int32(silentAudio.count),0,1,Int64(time*10_000_000)) }
    }
    func start(window: SCWindow,name: String) async throws {
        guard let created=name.withCString({sto_create($0)}) else { throw InputFailure.message("無法建立 OMT 輸出。") }
        let initial=followAspect ? dimensions(window.frame) : (width,height)
        queue.sync {
            width=initial.0; height=initial.1
            sender=created; active=true; rateStart=ProcessInfo.processInfo.systemUptime
            measuredRate=requestedRate==0 ? 60 : requestedRate
            let timer=DispatchSource.makeTimerSource(queue:queue)
            timer.schedule(deadline:.now(),repeating:0.1)
            timer.setEventHandler { [weak self] in self?.keepAlive() }
            heartbeat=timer; timer.resume()
        }
        let config=SCStreamConfiguration()
        config.width=initial.0; config.height=initial.1
        config.minimumFrameInterval=CMTime(value:1,timescale:Int32(requestedRate==0 ? 240 : requestedRate))
        config.pixelFormat=kCVPixelFormatType_32BGRA; config.queueDepth=3
        config.showsCursor=false; config.capturesAudio=false; config.scalesToFit=true
        config.backgroundColor=background
        config.colorSpaceName=CGColorSpace.sRGB
        let capture=SCStream(filter:SCContentFilter(desktopIndependentWindow:window),configuration:config,delegate:self)
        try capture.addStreamOutput(self,type:.screen,sampleHandlerQueue:queue)
        stream=capture
        try await capture.startCapture()
        if followAspect {
            geometryTask=Task { [weak self,weak capture] in
                var configured=initial
                while !Task.isCancelled {
                    do {
                        try await Task.sleep(nanoseconds:500_000_000)
                        guard let self=self,let capture=capture else { return }
                        let content=try await SCShareableContent.excludingDesktopWindows(true,onScreenWindowsOnly:false)
                        guard !Task.isCancelled,let current=content.windows.first(where:{$0.windowID==window.windowID && $0.owningApplication?.processID==window.owningApplication?.processID}) else { continue }
                        let size=self.dimensions(current.frame)
                        let changed=configured.0 != size.0 || configured.1 != size.1
                        if changed {
                            config.width=size.0; config.height=size.1
                            try await capture.updateConfiguration(config)
                            configured=size
                        }
                    } catch is CancellationError { return }
                      catch { /* Transient source enumeration failure: keep last valid size. */ }
                }
            }
        }
    }
    func stream(_ stream: SCStream,didOutputSampleBuffer sampleBuffer: CMSampleBuffer,of type: SCStreamOutputType) {
        guard active,type == .screen,sampleBuffer.isValid,
              let attachments=CMSampleBufferGetSampleAttachmentsArray(sampleBuffer,createIfNecessary:false) as? [[SCStreamFrameInfo:Any]],
              let status=attachments.first?[.status] as? Int,SCFrameStatus(rawValue:status) == .complete,
              let pixels=CMSampleBufferGetImageBuffer(sampleBuffer) else { return }
        let now=ProcessInfo.processInfo.systemUptime
        latest=pixels; width=CVPixelBufferGetWidth(pixels); height=CVPixelBufferGetHeight(pixels); lastFrame=now; frameCount+=1
        if now-rateStart>=0.5 {
            let rate=Double(frameCount)/(now-rateStart); measuredRate=max(1,min(1000,Int(rate.rounded())))
            onRate?(rate); frameCount=0; rateStart=now
        }
        send(pixels,at:now)
        if now-lastPreview>=1.0/60 && previewSlot.wait(timeout:.now()) == .success {
            lastPreview=now
            previewQueue.async { [weak self] in
                guard let self=self else { return }
                defer{self.previewSlot.signal()}
                let image=CIImage(cvPixelBuffer:pixels)
                let scale=min(1,640/max(image.extent.width,image.extent.height))
                let thumbnail=image.transformed(by:CGAffineTransform(scaleX:scale,y:scale))
                if let rendered=self.context.createCGImage(thumbnail,from:thumbnail.extent) { self.onPreview?(rendered) }
            }
        }
    }
    private func send(_ pixels: CVPixelBuffer,at time: Double) {
        guard let sender=sender,CVPixelBufferGetPixelFormatType(pixels)==kCVPixelFormatType_32BGRA else { return }
        CVPixelBufferLockBaseAddress(pixels,.readOnly)
        defer{CVPixelBufferUnlockBaseAddress(pixels,.readOnly)}
        guard let pointer=CVPixelBufferGetBaseAddress(pixels)?.assumingMemoryBound(to:UInt8.self) else { return }
        _=sto_send_bgra(sender,pointer,Int32(CVPixelBufferGetWidth(pixels)),Int32(CVPixelBufferGetHeight(pixels)),Int32(CVPixelBufferGetBytesPerRow(pixels)),Int32(requestedRate==0 ? measuredRate : requestedRate),Int64(time*10_000_000))
    }
    private func keepAlive() {
        guard active,let sender=sender else { return }
        let now=ProcessInfo.processInfo.systemUptime
        if now-lastAudio>0.15 { sendSilence(now) }
        if let latest=latest {
            // Preserve a static screen and allow receivers that connect after its last update.
            if now-lastFrame>0.15 { send(latest,at:now) }
        } else { sto_send_black(sender,Int32(width),Int32(height),Int32(measuredRate),Int64(now*10_000_000)) }
    }
    func stream(_ stream: SCStream,didStopWithError error: Error) { onFailure?("視窗擷取已停止，請重新開始此輸入。") }
    func stop() async {
        monitor.setEnabled(false)
        geometryTask?.cancel(); await geometryTask?.value; geometryTask=nil
        let capture=stream; stream=nil
        try? await capture?.stopCapture()
        await withCheckedContinuation { continuation in
            queue.async {
                self.active=false; self.heartbeat?.cancel(); self.heartbeat=nil; self.latest=nil
                if let sender=self.sender {
                    for _ in 0..<6 {
                        self.sendSilence(ProcessInfo.processInfo.systemUptime)
                        sto_send_black(sender,Int32(self.width),Int32(self.height),Int32(self.measuredRate),Int64(ProcessInfo.processInfo.systemUptime*10_000_000))
                        Thread.sleep(forTimeInterval:0.04)
                    }
                    sto_destroy(sender); self.sender=nil
                }
                continuation.resume()
            }
        }
    }
}

@MainActor
func findScrcpyWindow(process: Process,title: String,isCurrent: ()->Bool) async throws -> SCWindow {
    for _ in 0..<75 {
        guard isCurrent() else { throw CancellationError() }
        guard process.isRunning else { throw InputFailure.message("scrcpy 已結束，請確認手機已授權且保持解鎖。") }
        let content=try await SCShareableContent.excludingDesktopWindows(true,onScreenWindowsOnly:false)
        if let window=content.windows.first(where:{$0.owningApplication?.processID==process.processIdentifier && $0.title==title}) { return window }
        try await Task.sleep(nanoseconds:200_000_000)
    }
    throw InputFailure.message("等待手機畫面逾時，請確認偵錯授權後重新開始。")
}
