Screen to OMT 1.2.0 Beta 1 — 每路音訊

- 新增每路「傳送聲音」，與畫面使用同一個 OMT 來源名稱。
- 新增即時獨立靜音、取消靜音及 0–100% 音量，偏好設定會保留；聲音預設關閉。
- Android USB／網路直接傳送手機音訊，需 Android 11 以上。部分 App 或受保護內容可能禁止擷取。
- Windows AirPlay 接入接收器解碼音訊。Windows 視窗／Smart View 的獨立程序音訊需要較新系統，一般使用者需 Windows 11；舊 Windows 10 會提示限制並保留畫面。
- 停止來源前送出靜音及黑畫面，避免殘留。
- 靜音／音量控制的是 OMT 輸出；視窗來源本身的播放聲音不受影響。Smart View 直接模式開啟音訊時會在接收元件本機播放。

**FreeShow 相容性：**已確認本機 FreeShow 1.6.7 及上游 2026-12-12 的 OMT 接收只讀影像，尚不播放 OMT 音訊。工具能傳送聲音，不代表 FreeShow 已能播放；聲音需要支援 OMT 音訊的接收器。詳見儲存庫 `docs/AUDIO.md`。

Windows 下載完整 Windows ZIP，停止並退出舊版後解壓到新資料夾；可從該電腦舊版複製 state 保留設定，不要只替換 EXE。

Mac 下載 Universal ZIP，Apple 晶片／Intel 均使用同一份，需 macOS 13 以上。Mac 仍為 ad-hoc 簽章、尚未經 Apple 公證的測試版；首次開啟需依系統提示允許。Mac 本版支援 Android USB／網路，尚未提供 AirPlay／Smart View 接收。

已加入原生 OMT 音訊收發、左右聲道、獨立音量／靜音、停止靜音及 PCM 封包驗證。實體手機／iPad、Mac 畫面權限、Windows 程序音訊與端到端影音延遲仍需實機測試。
