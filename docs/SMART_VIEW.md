# Samsung Smart View 直接接收（測試版）

手機端不需安裝 App。Windows 使用桌面 Miracast 接收 API，將解碼後的影像直接傳到 OMT，不擷取「連線」視窗。
其他品牌需本身支援 Miracast；Google Cast 並不是相同協定，不能保證所有 Android 都能連線。

## 準備

- Windows 10 2004（19041）或更新版本，x64，硬體及驅動需支援 Wi-Fi Direct／Miracast。
- 安裝 Windows「無線顯示器」選用功能，並保持 Wi-Fi 開啟。
- 先關閉 Windows「連線／無線顯示器」及其他 Miracast 接收器。
- 將 Windows 設定 → 系統 → 投影到此電腦的第一個選單設為「永遠關閉」。僅關閉「連線」視窗不足以釋放系統接收器；內建投影啟用時，Windows 會拒絕工具修改接收設定。使用本工具期間由工具負責接收，日後要回到內建接收時再改回原設定。
- 將 SmartViewReceiver.exe 放到 vendor/smartview/。開發時也會尋找 dist/SmartViewReceiver/。
- 不需要開發人員模式、應用程式註冊、信任憑證或手機 App。

## 使用

1. 開啟新版主程式，該路裝置選 Android，接收方式選 Smart View 直接接收。
2. 設定來源名稱及畫質，按開始，等待狀態顯示可從 Smart View 選取該路名稱。
3. 手機開啟 Smart View，選取該路名稱，依電腦狀態欄顯示的 PIN 配對。
4. FreeShow 選取對應名稱的 OMT 來源。
5. 手機斷線後會送黑畫面並等待重連；按停止會結束接收元件並還原暫時修改的名稱與授權設定。

目前一次提供一個直接接收來源，其他路仍可用 Apple 或程式視窗擷取。若接收程序被強制終止而未還原，請到 Windows 投影設定確認名稱與配對設定。

## 建置與測試

receiver/build-receiver.ps1 需要 Visual Studio C++ x64 Build Tools 與 Windows SDK，或從 GitHub Actions 下載原生接收器 artifact。

主程式、管線權限、三種解析度、斷線黑畫面及模擬 120fps 以 tests/run-tests.ps1 驗證；原生色彩轉換及接收器編譯由 CI 驗證。
Samsung 實機測試已確認可接收畫面；1080p／最大幀率在啟用即時播放後，連續輸出約 30fps。這是該次測試的解碼端幀率，不是所有裝置的上限或效能保證；延遲及其他電腦仍需實測。

「最大」會送出實際取得的畫面，並不補幀。Windows 公開的 MiracastReceiverVideoStreamSettings 只提供尺寸及位元率，沒有要求傳送端使用特定幀率的欄位。調整本工具輸出尺寸，也不等於改變手機的傳輸設定。

接收器使用 MediaPlayer.RealTimePlayback=true 處理即時串流。未啟用時，測試曾只有約 4fps，儘管後續格式轉換及傳送每幀僅需約 11ms。

測試版將幀率及處理耗時寫入本機 state/smartview-performance-輸入索引.log，不含手機影像或 PIN。持續滑動畫面時可用 tests/CheckSmartViewRate.ps1 -Since 指定測試起始時間檢查峰值；靜止畫面不能用來判定最大幀率。

若啟動時出現「Cannot configure Miracast receiver」，先確認內建投影已設為「永遠關閉」。這是 Windows 接收器占用衝突，不代表需要註冊套件或提高系統管理員權限。

## 舊測試元件

早期測試使用名為 WirelessScreenToOMT.MiracastReceiver 的註冊套件。新版不再使用它，可以從 Windows 的已安裝應用程式解除安裝。若開發人員模式原本只為測試該元件而開啟，也可以關閉。
