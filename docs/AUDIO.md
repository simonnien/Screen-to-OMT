# 每路聲音傳送

1. 停止要設定的輸入，勾選該路「傳送聲音」，再開始。
2. 開始後可即時勾選「靜音」或調整 0–100% 音量，不影響其他路。
3. 聲音與畫面使用同一個 OMT 來源名稱。接收端需支援 OMT 音訊（FPA1），並啟用該來源聲音。
4. 關閉聲音傳送需先停止該路；停止時會送出靜音及黑畫面，再移除來源。

每路靜音與音量會套用至 OMT、該路預覽監聽與 HTTP 混音串流，不會修改手機、原程式或系統音量。Android 使用 scrcpy 的 output 音源時，手機本身通常不會同時播放。工具不錄音、不將聲音寫入檔案。Android scrcpy／AirPlay 平常不額外播放；開啟放大檢視並啟用「監聽聲音」時才在電腦播放，關閉檢視或取消勾選即停止監聽；視窗來源保留原程式本身的聲音。Smart View 直接模式在開啟音訊且系統支援時，會由接收元件播放聲音，再擷取該元件的程序音訊；因此本機也會聽見聲音。該路音量／靜音會控制送出的 OMT 與 HTTP 混音，不控制原接收程式自行播放的音量。

## 檢視時播放聲音

先勾選該路「傳送聲音」並開始，再按「放大預覽」。檢視視窗預設啟用「監聽聲音」，播放 Android scrcpy／AirPlay 該路的聲音，跟隨該路音量與靜音。取消監聽或關閉檢視即停止這份本機播放，OMT 輸出繼續。停止來源、斷線或關閉工具也會清掉監聽緩衝。

檢視視窗按「全螢幕」或 F11 可切換全螢幕，按 Esc 退出並回到原視窗。Windows 使用檢視視窗所在的螢幕，回復原大小、位置與最大化狀態；Mac 使用原生全螢幕，也可按 Control＋Command＋F 或左上綠色按鈕。Mac 的系統快捷鍵若攔截 F11，請使用按鈕或 Control＋Command＋F。切換全螢幕不會關閉監聽。

Windows 一般視窗／Smart View 本身已由原程式播放，檢視不再建立第二份播放，會顯示提示。原程式的播放聲音不受檢視開關控制，避免把原程式的本機聲音與新監聽重疊。

沒有聲音時先確認來源正在傳送、該路未靜音且音量大於 0，以及電腦原有輸出裝置／音量。監聽不會更改系統音量或靜音狀態；音效裝置不可用時會顯示提示，OMT 傳送仍會繼續。

## 各輸入方式

| 輸入 | Windows | macOS |
| --- | --- | --- |
| Android scrcpy USB／網路 | 手機直接 PCM 音訊，需 Android 11+ | 同左 |
| Apple AirPlay | 將接收器解碼後的聲音送入 OMT | 尚未提供 AirPlay 接收 |
| Smart View 直接接收／Windows 無線顯示器／其他視窗 | 只擷取該來源程序及其子程序的聲音，需支援 process loopback 的系統；一般使用者需 Windows 11 | 尚未提供 |

Windows 10 build 19045 等舊系統仍可使用 Android scrcpy 與 AirPlay 聲音。只有一般視窗／Smart View 程序音訊受到 Windows 限制；會顯示提示並繼續傳送畫面，不會退回擷取整台電腦的聲音。來源程式若把聲音交給另一個獨立程序或受保護的音訊路徑，程序擷取可能沒有聲音。

Android 11 開始擷取時請先解鎖手機。部分 App／受保護內容可能禁止聲音擷取；沒有聲音時先用一般、不受保護的本機音樂測試。音訊不可用不會停止畫面，狀態會提示重新開始或確認支援。

## FreeShow 的確認結果

新版 Windows 可改用 [FreeShow 內建音訊串流](FREESHOW_AUDIO_STREAM.md)接收本工具的 HTTP MP3 混音，不需要音效驅動。2026-12-26 再檢查本機 FreeShow 1.6.8：OMT 仍只取 Video，音訊串流則使用 HTML Audio 播放網址。本工具的 HTTP MP3 不等於 FreeShow 已支援 OMT 音訊；實際播放與影音同步仍需實測。

2026-12-12 檢查本機 FreeShow 1.6.7 安裝檔，以及上游提交 `e0364b8d88a73e7ff74f75314dcd5ff6783f62eb`：

- 本機安裝檔的 `build/electron/capture/streamReceiverProcess.js` 以 `FrameType.Video` 建立 OMT Receiver，並只呼叫 `receive(..., 2)`（Video）。
- [上游對應原始碼](https://github.com/ChurchApps/FreeShow/blob/e0364b8d88a73e7ff74f75314dcd5ff6783f62eb/src/electron/capture/streamReceiverProcess.ts) 同樣只訂閱及取出影像。
- 因此這兩個版本的 FreeShow 不會接收／播放 OMT 音訊。這是接收端的限制，調整本工具音量或 FreeShow 一般影片音量無法開啟未接收的音訊。

本工具端以獨立的原生 OMT 音訊接收器驗證發送格式、聲道、音量及靜音。這不代表 FreeShow 已支援聲音。需要使用支援 OMT 音訊的接收程式，或由 FreeShow 未來新增 OMT 音訊接收後使用；本次沒有修改使用者安裝的 FreeShow。

## 驗證範圍

Windows：`tests/run-audio-checks.ps1` 測試真實 libomt 收發、左右聲道、兩路互不影響、即時音量／靜音、停止靜音、AirPlay PCM 管線入口，以及模擬 ADB／scrcpy 的原始音訊握手、封包與清理。原有黑畫面、高幀率及預覽測試另行執行。

macOS：建置時 `--self-test` 在 Apple 晶片／Intel runner 執行原生 OMT 影像及音訊收發、音量／靜音與原始 PCM 封包檢查。

上述測試沒有代替實體 Android／iPad、Mac 權限、Windows 程序音訊、持續播放及端到端影音同步／延遲測試；發佈時依實際完成的建置結果列出。網路抖動及來源本身的影像處理仍可能造成影音時間差。
