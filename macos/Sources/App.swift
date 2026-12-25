import SwiftUI
import AppKit

@MainActor struct NetworkPairView: View {
    @ObservedObject var input: InputModel
    @Environment(\.dismiss) private var dismiss
    @State private var pairAddress=""
    @State private var pairCode=""
    @State private var connectAddress=""
    @State private var message=""
    @State private var busy=false
    private let client=AndroidClient(paths:RuntimePaths())
    var body: some View {
        VStack(alignment:.leading,spacing:14) {
            Text("Android 網路配對").font(.title2)
            Text("手機與 Mac 連同一網路，開啟手機「開發人員選項 → 無線偵錯」。")
            GroupBox("首次配對") {
                VStack(alignment:.leading,spacing:10) {
                    Text("手機開啟「使用配對碼配對裝置」，填入該頁資料。")
                    TextField("配對 IP:連接埠",text:$pairAddress)
                    SecureField("6 位配對碼",text:$pairCode)
                    Button("配對") { Task {
                        busy=true
                        defer{pairCode="";busy=false}
                        do { try await client.pair(pairAddress,code:pairCode); message="已配對。請回到手機無線偵錯主頁，填入連線 IP:連接埠。" }
                        catch{message=error.localizedDescription}
                    }}
                }.padding(6)
            }
            GroupBox("連線") {
                VStack(alignment:.leading,spacing:10) {
                    Text("使用無線偵錯主頁的連線連接埠，通常與配對連接埠不同。")
                    TextField("連線 IP:連接埠",text:$connectAddress)
                    Button("連線") { Task {
                        busy=true
                        defer{busy=false}
                        do { try await client.connect(connectAddress); await input.refresh(); dismiss() }
                        catch{message=error.localizedDescription}
                    }}
                }.padding(6)
            }
            Text(message).foregroundColor(.secondary).frame(minHeight:40,alignment:.topLeading)
            HStack { Spacer(); Button("關閉"){dismiss()}.keyboardShortcut(.cancelAction) }
        }.padding(24).frame(width:530).disabled(busy).interactiveDismissDisabled(busy)
    }
}

@MainActor struct InputView: View {
    @ObservedObject var input: InputModel
    @ObservedObject var model: MainModel
    @State private var pairing=false
    @State private var expanded=false
    var body: some View {
        GroupBox("輸入 \(input.id+1)") {
            HStack(alignment:.top,spacing:20) {
                VStack(alignment:.leading,spacing:12) {
                    HStack {
                        Text("名稱"); TextField("OMT 來源名稱",text:$input.name)
                        Picker("",selection:$input.network) { Text("USB").tag(false); Text("網路").tag(true) }.pickerStyle(.segmented).frame(width:170)
                    }.disabled(input.isBusy || input.isRunning || model.allBusy)
                    HStack {
                        Picker("設備",selection:$input.serial) {
                            Text("請選擇設備").tag("")
                            ForEach(input.devices) { Text($0.label).tag($0.serial) }
                        }
                        Button(input.isRefreshing ? "更新中…" : "更新清單"){Task{await input.refresh()}}.disabled(input.isRefreshing)
                        if input.network { Button("網路配對"){pairing=true} }
                    }.disabled(input.isBusy || input.isRunning || model.allBusy)
                    Text(input.network ? "手機需開啟無線偵錯；首次先配對再連線。" : "手機需開啟 USB 偵錯，連線後在手機允許授權。").font(.caption).foregroundColor(.secondary)
                    HStack {
                        Picker("畫質",selection:$input.quality) { Text("540p").tag(0);Text("720p").tag(1);Text("1080p").tag(2) }
                        Picker("幀率",selection:$input.fps) { Text("30 fps").tag(30);Text("60 fps").tag(60);Text("最大（依來源）").tag(0) }
                    }.disabled(input.isBusy || input.isRunning || model.allBusy)
                    HStack {
                        Toggle("傳送聲音",isOn:$input.audioEnabled).disabled(input.isBusy || input.isRunning || model.allBusy)
                        Toggle("靜音",isOn:$input.muted).disabled(!input.audioEnabled)
                        Slider(value:$input.volume,in:0...100,step:1).disabled(!input.audioEnabled).accessibilityLabel("此裝置的 OMT 音量")
                        Text("\(Int(input.volume))%").frame(width:45)
                    }
                    Text("FreeShow 的 OMT 目前只收影像；聲音需支援音訊的 OMT 接收器。").font(.caption).foregroundColor(.secondary)
                    Text(input.audioStatus).font(.caption).foregroundColor(.secondary)
                    HStack {
                        Button("開始"){Task{_=await model.start(input)}}.disabled(input.isBusy || input.isRunning || input.serial.isEmpty || model.allBusy)
                        Button("停止"){Task{await input.stop()}}.disabled((!input.isRunning && !input.isBusy) || input.isStopping || model.allBusy)
                        Button("放大預覽"){expanded=true}
                        if input.isBusy { ProgressView().controlSize(.small) }
                    }
                    Text(input.status).font(.caption).foregroundColor(.secondary).frame(maxWidth:.infinity,alignment:.leading)
                }.frame(maxWidth:.infinity)
                preview.frame(width:320,height:180)
            }.padding(10)
        }
        .sheet(isPresented:$pairing){NetworkPairView(input:input)}
        .sheet(isPresented:$expanded){VStack {
            preview.frame(minWidth:800,minHeight:450)
            HStack {
                Toggle("監聽聲音",isOn:$input.previewMonitoring)
                Text(input.previewMonitorError ?? (input.audioEnabled ? "跟隨此路音量／靜音，關閉檢視即停止監聽。" : "請先停止此路，勾選「傳送聲音」後重新開始。")).font(.caption).foregroundColor(.secondary)
                Spacer(); Button("關閉"){expanded=false}.keyboardShortcut(.cancelAction)
            }
        }.padding().frame(minWidth:840,minHeight:530).onAppear{input.previewMonitoring=true}.onDisappear{input.previewMonitoring=false}}
        .onChange(of:input.network){_ in Task{await input.refresh()}}
        .task{await input.refresh()}
    }
    private var preview: some View {
        ZStack {
            Color.black
            if let image=input.preview { Image(nsImage:image).resizable().interpolation(.medium).scaledToFit() }
        }.clipped()
    }
}

@MainActor struct MainView: View {
    @ObservedObject var model=MainModel.shared
    var body: some View {
        VStack(alignment:.leading,spacing:14) {
            HStack {
                Stepper("輸入數量：\(model.count)",value:$model.count,in:1...4).frame(width:170).disabled(model.active || model.allBusy)
                Button("全部開始"){Task{await model.startAll()}}.disabled(model.allBusy)
                Button("全部停止"){Task{await model.stopAll()}}.disabled(model.allBusy)
                Spacer()
                Button("螢幕錄製權限") {
                    if let url=URL(string:"x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture") { NSWorkspace.shared.open(url) }
                }
            }
            Text("FreeShow：在 OMT 清單選取各路名稱。手機與 Mac 都不需要安裝 Windows 元件。").foregroundColor(.secondary)
            ScrollView { VStack(spacing:14) { ForEach(model.inputs.prefix(model.count)) { InputView(input:$0,model:model) } }.padding(2) }
            Text("請勿最小化 scrcpy 手機視窗；可以由其他視窗遮住。最大模式依實際來源，不會補幀。").font(.caption).foregroundColor(.secondary)
        }.padding(20).frame(minWidth:1000,minHeight:560)
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private var terminating=false
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication)->Bool { true }
    func applicationShouldTerminate(_ sender: NSApplication)->NSApplication.TerminateReply {
        if terminating { return .terminateLater }; terminating=true
        Task {
            await MainModel.shared.stopAll()
            while MainModel.shared.active { try? await Task.sleep(nanoseconds:100_000_000) }
            sender.reply(toApplicationShouldTerminate:true)
        }
        return .terminateLater
    }
}

@MainActor struct ScreenToOMTApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate
    var body: some Scene {
        WindowGroup("Screen to OMT｜螢幕輸入轉 OMT") { MainView() }
        .commands { CommandGroup(replacing:.newItem) {} }
    }
}

@main
enum Entrypoint {
    @MainActor static func main() {
        if CommandLine.arguments.contains("--self-test") {
            do { try runSelfTests(); print("PASS: Android validation, bundled tools and native OMT video/black frames"); exit(0) }
            catch { fputs("\(error.localizedDescription)\n",stderr); exit(1) }
        }
        ScreenToOMTApp.main()
    }
}
