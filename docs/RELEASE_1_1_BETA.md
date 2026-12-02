Screen to OMT｜螢幕輸入轉 OMT

本版由 Wireless Screen to OMT 更名，涵蓋 USB 與網路輸入。請依作業系統下載對應的完整壓縮包。

## macOS 測試版

- macOS 13 以上；Apple 晶片與 Intel 使用同一個 Universal App。
- 支援 Android scrcpy USB／網路配對與連線、1–4 路獨立 OMT 影像輸出、各路開始／停止及預覽。
- 已附兩種晶片對應的 scrcpy、ADB 和 OMT，不需自行安裝 Homebrew 或 .NET。
- 解壓後將 Screen to OMT.app 拖入「應用程式」。首次擷取需允許螢幕錄製；系統詢問區域網路時也需允許。
- 這是 ad-hoc 簽章、尚未經 Apple 公證的測試 App。若系統阻擋，確認來自本專案後，由使用者到「系統設定 → 隱私權與安全性 → 仍要打開」開啟，不需關閉 Gatekeeper。
- Mac 版尚不提供 AirPlay／Smart View 直接接收，也不包含音訊。

## Windows 新版

- Windows 10／11 x64，主程式改名為 Screen-to-OMT.exe。
- 包含 Android USB／網路輸入、Smart View、AirPlay、獨立 OMT 來源，以及改善後的背景預覽。
- 更新時先全部停止並退出舊程式，再將完整新版解壓到新資料夾。若要保留設定，複製該電腦舊資料夾的 state，並修改桌面捷徑。
- 不要只更新 EXE；src 與 vendor 元件也需要新版。

## 手機與 FreeShow

- USB：手機開啟 USB 偵錯並允許該電腦的授權。
- 網路：手機開啟無線偵錯，在工具完成配對與連線。配對連接埠和連線連接埠通常不同。
- FreeShow 選擇各路名稱的 OMT 來源。
- 最大模式依實際來源與電腦效能，不保證 60／120 fps；勿最小化 scrcpy 視窗。

## 驗證與限制

Mac 安裝包已在 GitHub 的 Apple 晶片及 Intel Mac 建置環境編譯與測試，並檢查原生元件的雙架構、最低 macOS 版本、簽章，以及 OMT 彩色影像／黑畫面收發。Windows 也有預覽更新、USB／網路選擇、獨立停止與黑畫面等測試。

目前沒有實體 Mac 與手機的完整測試結果；Mac 上的手機授權／配對、螢幕錄製提示、實際預覽、FreeShow 連接及端到端延遲仍需實機確認。本版為測試版，請先在測試環境使用。
