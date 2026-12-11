# Screen to OMT — Mac 測試版

支援目標為 macOS 13 以上，Apple 晶片及 Intel 使用同一個 Universal App。這版先提供 Android USB、Android 網路配對／連線、1–4 路獨立 OMT 影像輸出及預覽；尚未提供 Mac AirPlay 或 Smart View 直接接收，Android USB／網路現在可傳送音訊，並各路獨立靜音及調整音量，詳見 [聲音設定](AUDIO.md)。

## 安裝

1. 下載 `Screen-to-OMT-macOS-universal-test.zip`，在 Mac 上解壓縮。
2. 將 `Screen to OMT.app` 拖進「應用程式」。App 內已附上兩種晶片對應的 scrcpy、ADB 和 OMT 元件，不需安裝 Homebrew、.NET 或 Windows 元件。
3. 這是尚未經 Apple 公證的測試包，使用 ad-hoc 簽章。若 macOS 阻擋開啟，先確認來自本專案的正式 GitHub 發布頁，再由使用者到「系統設定 → 隱私權與安全性 → 仍要打開」完成開啟。不需關閉 Gatekeeper。
4. 首次開始擷取時，允許 Screen to OMT 的螢幕錄製權限。若未授權，可按工具右上方「螢幕錄製權限」前往設定，授權後依 macOS 提示重新開啟 App。
5. 若 macOS 詢問區域網路存取，也需允許，才能連接網路手機及讓其他 OMT 接收端找到來源。

## Android USB

1. 手機開啟「開發人員選項 → USB 偵錯」。
2. 使用資料線連上 Mac，解鎖手機並允許偵錯授權。
3. 工具選 USB，更新清單並選取設備，設定來源名稱、畫質及幀率，按開始。
4. FreeShow 的 OMT 清單選擇同一路名稱。每路可以獨立開始、停止及放大預覽。

## Android 網路

1. 手機及 Mac 使用同一個可互通的網路。Android 11 以上開啟「開發人員選項 → 無線偵錯」。
2. 工具選網路 → 網路配對。
3. 手機開啟「使用配對碼配對裝置」，在工具填入該頁的配對 IP:連接埠與 6 位配對碼，按配對。
4. 回到手機無線偵錯主頁，填入主頁的連線 IP:連接埠並按連線；兩個連接埠通常不同。
5. 選取網路設備後開始輸入。已配對設備可直接做連線步驟。配對信任由 Android／ADB 保存，本工具不保存配對碼、設備序號或 IP 位址。

## 使用限制與更新

- 不要最小化 scrcpy 手機視窗；可以由其他視窗遮住。ScreenCaptureKit 僅擷取該路自有的 scrcpy 視窗，不錄製整個桌面。
- 最大模式不設定 scrcpy 幀率上限；視窗擷取排程上限為 240，實際取決於手機、顯示系統及電腦效能，不保證 60／120 fps。
- 靜止畫面保留最後一幀，並低頻重送以支援稍後連入的 OMT 接收端。來源結束／停止會先送黑畫面，再移除 OMT 來源。
- 初次建議 720p／60 fps。這是經由 scrcpy 視窗擷取的路徑，端到端延遲需實測。
- Mac 設定由系統 UserDefaults 保存在目前使用者的 App 設定中；不要從 Windows 搬入 state 資料夾。Mac 更新前先全部停止並退出 App，再替換「應用程式」內的舊 App。
- Windows 與 Mac 不能共用執行檔。Windows 新版改名為 `Screen-to-OMT.exe`，更新時需調整捷徑；既有 Windows state 設定格式保留相容。

## 建置及驗證

在有 Xcode Command Line Tools 的 Mac 執行 `bash macos/build.sh`。腳本下載固定版本元件、檢查 SHA-256、分別編譯 arm64／x86_64 後合併、驗證雙架構及程式簽章，再執行 `--self-test`，輸出位於 dist。

GitHub Actions 分別在 Apple 晶片與 Intel Mac 執行此建置，檢查兩邊的 ADB／scrcpy 可啟動，並以原生 OMT 發送／接收測試驗證 BGRA 彩色影像、黑畫面、立體聲音訊、音量及靜音。這些自動測試不代表已驗證實體 Android 配對、螢幕錄製授權視窗、實際預覽或 FreeShow 端到端延遲；這些仍需 Mac 實機測試。
