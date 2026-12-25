import Foundation
import AVFoundation

protocol PreviewAudioSink: AnyObject {
    func play(_ pcm: Data,volume: Int,muted: Bool,done: @escaping ()->Void) throws
    func stop()
}

final class SystemPreviewAudio: PreviewAudioSink {
    private let engine=AVAudioEngine(),player=AVAudioPlayerNode()
    private let format=AVAudioFormat(standardFormatWithSampleRate:48000,channels:2)!
    init() throws {
        engine.attach(player); engine.connect(player,to:engine.mainMixerNode,format:format)
        try engine.start(); player.play()
    }
    func play(_ pcm: Data,volume: Int,muted: Bool,done: @escaping ()->Void) throws {
        guard !pcm.isEmpty,pcm.count%4==0,pcm.count<=19200,
              let buffer=AVAudioPCMBuffer(pcmFormat:format,frameCapacity:AVAudioFrameCount(pcm.count/4)),
              let planes=buffer.floatChannelData else { throw InputFailure.message("監聽聲音格式無效。") }
        buffer.frameLength=buffer.frameCapacity
        pcm.withUnsafeBytes { (raw: UnsafeRawBufferPointer) in
            for n in 0..<Int(buffer.frameLength) { for c in 0..<2 {
                let p=n*4+c*2
                planes[c][n]=Float(Int16(bitPattern:UInt16(raw[p]) | UInt16(raw[p+1])<<8))/32768
            }}
        }
        player.volume=muted ? 0 : Float(max(0,min(100,volume)))/100
        player.scheduleBuffer(buffer,completionCallbackType:.dataConsumed){_ in done()}
    }
    func stop() { player.stop(); engine.stop() }
}

// Scheduling is capped at four packets. Old completions cannot release a new session's slots.
final class AudioPreview: @unchecked Sendable {
    private let queue=DispatchQueue(label:"ScreenToOMT.previewAudio",qos:.userInitiated)
    private let lock=NSLock()
    private let factory: () throws -> PreviewAudioSink
    private var sink: PreviewAudioSink?
    private var enabled=false,failed=false
    private var generation=0,pending=0
    private var failure: String?
    var error: String? { lock.lock(); defer{lock.unlock()}; return failure }
    init(factory: @escaping () throws -> PreviewAudioSink = { try SystemPreviewAudio() }) { self.factory=factory }
    func setEnabled(_ value: Bool) {
        lock.lock()
        if enabled==value { lock.unlock(); return }
        enabled=value; generation+=1; pending=0; failed=false; failure=nil; lock.unlock()
        if !value { queue.async { self.sink?.stop(); self.sink=nil } }
    }
    func reset() {
        lock.lock(); generation+=1; pending=0; lock.unlock()
        queue.async { self.sink?.stop(); self.sink=nil }
    }
    func enqueue(_ pcm: Data,volume: Int,muted: Bool) {
        lock.lock()
        guard enabled,!failed,pending<4 else { lock.unlock(); return }
        let token=generation; pending+=1; lock.unlock()
        queue.async {
            self.lock.lock(); let current=self.enabled && self.generation==token; self.lock.unlock()
            guard current else { return }
            do {
                if self.sink==nil { self.sink=try self.factory() }
                try self.sink?.play(pcm,volume:volume,muted:muted,done:{ [weak self] in
                    guard let self=self else { return }
                    self.lock.lock(); if self.generation==token { self.pending=max(0,self.pending-1) }; self.lock.unlock()
                })
            } catch {
                self.lock.lock()
                if self.generation==token { self.failed=true; self.failure="無法播放監聽聲音；請檢查音效裝置後重新勾選監聽。" }
                self.lock.unlock(); self.sink?.stop(); self.sink=nil
            }
        }
    }
    func drain() { queue.sync{} }
}
