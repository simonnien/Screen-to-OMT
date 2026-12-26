Screen to OMT 1.2.4 Beta 1 — 跟隨裝置比例

- 每路新增「比例」選單，可選固定 16:9 或跟隨裝置；預覽與 OMT 一起調整，並記住設定。
- 支援 4:3、直式與橫式，切換時維持同一個 OMT 來源名稱。自動模式依所選長邊上限等比例縮放。
- 放大預覽的一般視窗隨來源比例調整；全螢幕完整置入畫面、保留黑邊，不拉伸、不裁切。
- Windows 全螢幕預覽隱藏下方整條控制列，聲音監聽繼續；按 Esc／F11 退出後恢復控制列。
- 來源斷線與停止時送出最後尺寸的黑畫面；靜止畫面持續保活，讓接收器在尺寸切換後也能取得畫面。
- Windows 完整包包含新版 Smart View 元件與 GDP 外掛；更新時必須完整解壓整包，不能只替換 EXE。保留既有音量／靜音及預覽聲音監聽。

Windows 已驗證實際 GStreamer GDP 管線、同一個 OMT 接收器連續橫直切換、超大來源等比縮小、UYVY 行填充、斷線／停止黑畫面，以及測試視窗經 Windows Graphics Capture 與 Python 管線旋轉的整合路徑。預覽全螢幕／視窗還原、聲音、獨立裝置啟停與既有幀率檢查皆通過。

其他程式視窗擷取以視窗比例為準，無法自動移除接收程式預先加入的黑邊。FreeShow 的畫布與填滿／裁切設定仍由 FreeShow 管理；實際手機投放、FreeShow 最終顯示與 Mac 實機操作需使用者驗收。Mac 為 macOS 13 以上 Universal 測試版，尚未經 Apple 公證。

使用方式：先停止該路 → 比例選「跟隨裝置（預覽與 OMT）」→ 開始。詳見 [比例設定](https://github.com/simonnien/Screen-to-OMT/blob/main/docs/ASPECT_RATIO.md)。
