# Android USB 與網路輸入

兩種方式皆使用 scrcpy，電腦不需要 Windows 開發人員模式。手機需要開啟 Android「開發人員選項」及對應的偵錯授權，不需要另外安裝手機 App。

## USB

1. 手機開啟「開發人員選項 → USB 偵錯」，用可傳輸資料的 USB 線連到電腦。
2. 解鎖手機，允許此電腦的 USB 偵錯。若未出現設備，先檢查線材及手機廠商的 Windows USB 驅動。
3. 本工具選「Android → scrcpy USB」，更新清單並選取設備，再按該路開始。

## 網路

1. 手機及電腦使用同一個可互通的網路。Android 11 以上開啟「開發人員選項 → 無線偵錯」。
2. 本工具選「Android → scrcpy 網路 → 網路配對」。
3. 手機開啟「使用配對碼配對裝置」。將該頁的 IP:連接埠及 6 位配對碼填入工具，按配對。
4. 回到手機無線偵錯主頁，將主頁的 IP:連接埠填到工具的連線欄位，按連線。配對與連線連接埠通常不同。
5. 更新設備清單，選取網路設備，設定畫質／幀率並開始。已配對時可只做連線步驟；手機連接埠變更時需重新輸入。

本工具不會儲存配對碼或網路位址。ADB 配對信任由 Android／ADB 自行保存；可以在手機的無線偵錯設定忘記已配對的電腦。不使用時可關閉手機偵錯。

## 輸出與停止

- 每路選定一個設備，可與其他路同時使用；同一個設備識別碼不能重複選用。
- 工具自動開啟該路的 scrcpy 視窗並擷取至 OMT，FreeShow 選取該路名稱。請勿最小化 scrcpy 視窗，否則 Windows 可能暫停提供畫面；可由其他視窗遮住它。
- 停止單路會關閉該路的 scrcpy 與擷取程序，不會終止其他路或全域 ADB 服務。來源斷線會清成黑畫面。
- 支援 30／60 fps 或最大模式；最大模式不設定 scrcpy 幀率上限，實際依手機、編碼器、網路與視窗擷取效能而定。靜止畫面不會產生固定幀率。
- 初次建議 720p／60 fps，確認順暢後再提高畫質。這條路徑經過視窗擷取，並非直接解碼到 OMT，端到端延遲仍需實測。

## 元件與測試

執行 `tools/install-scrcpy.ps1` 取得固定版本 scrcpy 5.0.1 Windows x64，下載後檢查官方 SHA-256，再放到 vendor/scrcpy。已包含元件的可攜包不需重做。

裝置清單／授權狀態／參數驗證由 tests/ScrcpyChecks.cs 檢查。tests/ScrcpyLifecycleChecks.cs 以兩個測試視窗確認自動抓取、傳入 OMT 的影像幀及各路獨立停止；這不代表已完成真實手機 USB／Wi-Fi 配對或 60fps 效能測試。

上游：[scrcpy](https://github.com/Genymobile/scrcpy)、[USB／網路連線](https://github.com/Genymobile/scrcpy/blob/master/doc/connection.md)。
