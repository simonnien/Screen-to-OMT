import AppKit
import SwiftUI
import Combine

private final class PreviewNSWindow: NSWindow {
    var onToggleFullscreen: (()->Void)?
    override func sendEvent(_ event: NSEvent) {
        let plain=event.modifierFlags.intersection([.command,.control,.option,.shift]).isEmpty
        if event.type == .keyDown,plain,
           event.keyCode==103 || (event.keyCode==53 && styleMask.contains(.fullScreen)) {
            onToggleFullscreen?(); return
        }
        super.sendEvent(event)
    }
}

@MainActor final class PreviewWindowController: NSWindowController,NSWindowDelegate,ObservableObject {
    let input: InputModel
    @Published var isFullscreen=false
    @Published var transitioning=false
    var onClose: (()->Void)?
    private var presented=false
    init(input: InputModel) {
        self.input=input
        let preview=PreviewNSWindow(contentRect:NSRect(x:0,y:0,width:960,height:600),styleMask:[.titled,.closable,.miniaturizable,.resizable],backing:.buffered,defer:false)
        preview.title=input.name+"｜預覽"; preview.minSize=NSSize(width:840,height:530)
        preview.isReleasedWhenClosed=false; preview.collectionBehavior.insert(.fullScreenPrimary)
        super.init(window:preview)
        preview.delegate=self
        preview.onToggleFullscreen={ [weak self] in self?.toggleFullscreen() }
        preview.contentView=NSHostingView(rootView:ExpandedPreviewContent(input:input,controller:self))
        preview.center()
    }
    required init?(coder: NSCoder) { fatalError("Not supported") }
    func present() {
        showWindow(nil); window?.makeKeyAndOrderFront(nil)
        if !presented { presented=true; input.previewMonitoring=true }
    }
    func toggleFullscreen() { guard !transitioning else { return }; window?.toggleFullScreen(nil) }
    func windowWillEnterFullScreen(_ notification: Notification) { transitioning=true }
    func windowDidEnterFullScreen(_ notification: Notification) { transitioning=false; isFullscreen=true }
    func windowWillExitFullScreen(_ notification: Notification) { transitioning=true }
    func windowDidExitFullScreen(_ notification: Notification) { transitioning=false; isFullscreen=false }
    func windowDidFailToEnterFullScreen(_ window: NSWindow) { transitioning=false; isFullscreen=false }
    func windowDidFailToExitFullScreen(_ window: NSWindow) { transitioning=false; isFullscreen=true }
    func windowWillClose(_ notification: Notification) {
        input.previewMonitoring=false
        (window as? PreviewNSWindow)?.onToggleFullscreen=nil
        window?.contentView=nil; window?.delegate=nil
        onClose?(); onClose=nil
    }
}

@MainActor private struct ExpandedPreviewContent: View {
    @ObservedObject var input: InputModel
    @ObservedObject var controller: PreviewWindowController
    var body: some View {
        VStack(spacing:10) {
            ZStack {
                Color.black
                if let image=input.preview { Image(nsImage:image).resizable().interpolation(.medium).scaledToFit() }
            }.frame(maxWidth:.infinity,maxHeight:.infinity)
            HStack {
                Button(controller.isFullscreen ? "退出全螢幕（Esc）" : "全螢幕（F11）"){controller.toggleFullscreen()}
                    .keyboardShortcut("f",modifiers:[.control,.command]).disabled(controller.transitioning)
                Toggle("監聽聲音",isOn:$input.previewMonitoring)
                Text(input.previewMonitorError ?? (input.audioEnabled ? "跟隨此路音量／靜音。" : "請先啟用此路的傳送聲音。")).font(.caption).foregroundColor(.secondary)
                Spacer(); Button("關閉"){controller.close()}.keyboardShortcut(.cancelAction)
            }
        }.padding(10).frame(minWidth:800,minHeight:450)
    }
}
