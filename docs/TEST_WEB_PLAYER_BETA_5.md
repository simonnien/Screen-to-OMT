# Web player Beta 5：2026-12-12 測試紀錄

在使用者授權後，對實際 Electron 應用程式做 Windows 隔離整合測試；不使用使用者登入資料、不調整系統音量。測試版本 Electron 45.7.0／Chromium 156，顯示縮放 125%。

## 已重現的原因與修正

1. 預覽套用固定 32:9 座標，實際擷取可能為其他比例：邊緣小按鈕計數 0。改依影像真實比例換算；並明確設定來源內容尺寸。
2. Electron 直接送輸入至主 widget 未路由到跨網域框架：本機跨網域測試在 100%／65% 網頁縮放均失敗。改用瀏覽器的輸入路由並處理頁面縮放，兩種條件及鍵盤／文字輸入均通過。
3. 指定影片的內嵌播放器實際回傳 150。改成一般 YouTube 頁面播放單一影片，再複製同一幀到左右。沒有更改存取權限或下載媒體。
4. 使用頁面自身播放與跳轉控制維持 YouTube 狀態一致，並保留真正的結束事件，避免片尾狀態被轉換時漏掉恢復音樂。

## 通過項目

- 預覽小按鈕、來源視窗縮放、高 DPI、OMT 開啟情況。
- 跨網域框架在 100%／65% 縮放的點擊，以及鍵盤與提交文字。
- 正常 YouTube 網頁影片：實際媒體時間前進、影片幀解碼、非靜音與單一音訊來源。
- 前景播放區為 960×540；完整輸出 1920×540，左右每個像素相同。
- 實際 OMT 接收器收到 8 個非黑畫面幀，1920×540，左右平均色彩誤差最大值 0.000。
- 影片暫停、恢復、跳轉；背景音樂音量、暫停／恢復、前景影片暫停音樂、手動停止影片後恢復音樂。
- 跳到片尾後自然播完，恢復背景音樂；換曲先關舊播放器，最多一個音樂 webview。
- BGRA 幀複製的列邊界與無效尺寸檢查；既有網址／格式／數值規則。

## 範圍與重現

使用本機測試伺服器模擬跨網域框架。原公開 Claude 網頁在反覆載入後要求 Cloudflare 安全驗證，沒有代填或繞過，因此沒有宣稱其網站端驗證流程已測過。沒有測試帳號登入、其他電腦或所有影片權限；沒有執行 FreeShow 的正式節目／現場投影操作。

測試指令（只連接開發者自己的隔離程式偵錯埠）：

`node player/tools/probe-pointer.cjs <port> --iframe --zoom=65 --typing`

`node player/tools/probe-video.cjs <port> <video-id> <test-observer-port>`

`node player/tools/probe-music.cjs <port> <video-id> <test-observer-port>`

`node player/tools/check-frame.cjs`、`node player/tools/check-rules.cjs`。

OMT 接收探針為 `player/tools/OmtReceiveProbe.cs`。執行檔與原生 DLL 只放開發者的忽略目錄，透過 `OMT_QA_RECEIVER` 供影片測試使用。整合測試不保留播放，成功或失敗皆停止媒體與 OMT。
