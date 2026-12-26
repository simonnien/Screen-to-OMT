Screen to OMT 1.3.0 Beta 1 — 灰綠色圖示與 FreeShow 音訊串流

- Windows EXE、主視窗、放大預覽與 Mac App 套用新的灰綠色圖示。
- Windows 新增「FreeShow 音訊」輸出，把全部裝置聲音混成一路本機 HTTP MP3，使用 FreeShow 內建「音訊 → 音訊串流」接收，不需虛擬麥克風或音效驅動，也不修改 FreeShow。
- 提供複製網址、獨立開始／停止與連線數；混音跟隨各路音量／靜音，停止／中斷清空該路等待的聲音，無聲時持續輸出靜音。
- 只監聽 127.0.0.1，供同台電腦使用；不需開放防火牆。完整 Windows 包已包含 MP3 編碼元件與對應原始碼。
- 保留自動比例、全螢幕隱藏控制列、OMT 影像與原有音訊／監聽功能。

用法：本程式勾選各路「傳送聲音」並開始 → 按「開始音訊串流」及「複製網址」→ FreeShow「音訊 → 音訊串流 → 新增」，貼上網址並播放。一般網址為 http://127.0.0.1:19765/audio.mp3，如連接埠占用請以程式顯示為準。

已驗證 MP3 編碼／解碼、雙來源混音、清空來源後解碼為靜音、HTTP 多連線及停止釋放，以及原有 OMT／預覽音訊回歸。FreeShow 1.6.8 已確認內建直接 HTTP 音訊來源，但實際手機收音、FreeShow 喇叭播放與影音同步仍需使用者驗收。串流有播放器緩衝，音訊可能比 OMT 畫面慢，未宣稱完全同步。詳見[設定說明](https://github.com/simonnien/Screen-to-OMT/blob/main/docs/FREESHOW_AUDIO_STREAM.md)。

此串流輸出先提供 Windows。Mac 本次套用圖示並保留原有 OMT 音訊與監聽，為 macOS 13 以上 Apple 晶片／Intel Universal 測試版，仍未經 Apple 公證。