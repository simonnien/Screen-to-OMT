# Screen to OMT

**螢幕輸入轉 OMT**：將手機螢幕及程式視窗轉成可供 FreeShow 等 OMT 接收端使用的獨立影像／音訊來源。

Windows 版提供 AirPlay、Smart View 及 scrcpy USB／網路輸入；[Mac 測試版](docs/MACOS.md)先提供 Android USB／網路與 OMT 輸出，支援 Apple 晶片及 Intel（macOS 13 以上）。兩個平台使用不同安裝包。

## 直接下載

### 網頁／YouTube → OMT：Windows 外接工具

[下載完整 Windows 可攜包](https://github.com/simonnien/Screen-to-OMT/releases/download/web-player-v0.1.0-beta.5/Web-YouTube-to-OMT-Windows.zip) · [操作、搬移與登入說明](player/README.md)

使用原本的 FreeShow，透過 OMT 接收 32:9 網頁或左右兩個 16:9 YouTube 畫面。工具獨立管理背景音樂淡入淡出、影片暫停／跳轉及本機 YouTube 登入環境；聲音由工具直接播放到 Windows 喇叭。此版 OMT 只有影像，FreeShow 1.6.7 不播放 OMT 聲音。

**Beta 5 已完成 Windows 隔離環境整合測試，[查看實測範圍](docs/TEST_WEB_PLAYER_BETA_5.md)。** 在目前使用的 Windows 本機下載、完整解壓縮即可，不需要另一份修改版 FreeShow。登入由使用者自行完成，Google 可能限制內嵌瀏覽器登入或影片權限。

[下載獨立診斷包（定位點擊與音樂播放器建立問題）](https://github.com/simonnien/Screen-to-OMT/releases/download/web-player-v0.1.0-diagnostic.1/Web-YouTube-to-OMT-Diagnostics-Windows.zip) · [診斷步驟](docs/WEB_PLAYER_DIAGNOSTICS.md)

### 手機／視窗 → OMT：Windows 與 Mac 接收工具

Windows **1.3.1 Beta 1** 分成以下兩版；Mac 維持 **1.3.0 Beta 1**。完整執行元件已包含在壓縮包內，下載後請先全部解壓縮。

| 電腦系統 | 下載程式 | 開啟方式 |
| --- | --- | --- |
| Windows 10／11 x64：標準版（不含網址音訊） | [下載標準版 ZIP](https://github.com/simonnien/Screen-to-OMT/releases/download/v1.3.1-beta.1/Screen-to-OMT-1.3.1-beta.1-Windows-Standard.zip) | 解壓後執行 `Screen-to-OMT.exe` |
| Windows 10／11 x64：網址音訊版（含 FreeShow 音訊串流） | [下載網址音訊版 ZIP](https://github.com/simonnien/Screen-to-OMT/releases/download/v1.3.1-beta.1/Screen-to-OMT-1.3.1-beta.1-Windows-URL-Audio.zip) | 解壓後執行 `Screen-to-OMT.exe` |
| macOS 13 以上，Apple 晶片／Intel：1.3.0 標準版（無網址音訊） | [下載 Mac Universal ZIP](https://github.com/simonnien/Screen-to-OMT/releases/download/v1.3.0-beta.1/Screen-to-OMT-macOS-universal-test.zip) | 解壓後將 `Screen to OMT.app` 拖入「應用程式」 |

**怎麼選？** 需要把聲音透過網址送入 FreeShow 內建「音訊串流」，請下載「網址音訊版」。不需要這項功能就下載「標準版」；標準版仍保留 OMT 聲音、各路音量／靜音與放大預覽監聽。兩版均有灰綠色圖示，且都不需要安裝虛擬音效驅動。詳見[兩版差異與更新方式](docs/BUILD_VARIANTS.md)。

[查看所有版本與更新說明](https://github.com/simonnien/Screen-to-OMT/releases) · [Windows 使用／更新方法](docs/USER_GUIDE.md) · [Mac 安裝與權限](docs/MACOS.md)

Mac 測試版尚未經 Apple 公證；實際手機連線及影音同步仍需實測。已確認的 FreeShow 1.6.8 OMT 接收僅支援影像，不會播放 OMT 聲音，詳見 [聲音與相容性說明](docs/AUDIO.md)。

## 功能

- 1～4 路輸入，各自命名、開始、停止，也可全部開始或停止。
- Apple AirPlay 接收，各路可選擇是否設定密碼；啟動前檢查連接埠，自動避開系統保留或已被占用的 TCP／UDP 連接埠。
- Android／Windows 可擷取 Windows 無線顯示器接收視窗，或手動選取其他程式視窗。
- Android 提供 [scrcpy USB／網路輸入](docs/ANDROID_SCRCPY.md)，可選設備及網路配對，自動擷取該路 scrcpy 畫面至 OMT；需要手機偵錯授權。
- Android 另提供 [Samsung Smart View 直接接收測試版](docs/SMART_VIEW.md)，使用桌面 Miracast 元件，不需要手機 App、開發人員模式或應用程式註冊。
- 各路獨立發布 OMT 來源，預設名稱為 `Screen Input 1` 等。
- 540p、720p、1080p；30 fps、60 fps 或最大模式。
- 每路可選[固定 16:9 或跟隨裝置比例](docs/ASPECT_RATIO.md)，預覽及 OMT 會一起調整，支援來源橫直切換。
- Windows「網址音訊版」提供[FreeShow 音訊串流](docs/FREESHOW_AUDIO_STREAM.md)，全部裝置混成一路 HTTP MP3，使用 FreeShow 內建音訊串流收音，免裝音效驅動。
- 各路可選傳送聲音，並即時獨立靜音及調整 0–100% 音量；預設關閉，需自行勾選。
- 小預覽與放大預覽，預覽畫質可即時切換；開啟放大檢視時可監聽該路聲音，關閉即停止監聽；支援全螢幕按鈕、F11 切換與 Esc 退出全螢幕。
- 預覽以約 60Hz 排程，背景轉換只保留最新畫面；實際更新率依來源與電腦效能而定。
- 偵測到來源斷線時送出黑畫面，停止來源前也會先送出黑畫面。

## 環境與啟動

Windows 10／11 x64，使用 Windows 內建 .NET Framework C# 編譯器。
原始碼庫不包含第三方執行元件。請依 [執行元件說明](docs/DEPENDENCIES.md) 準備 `vendor` 後建置：

```powershell
.\build.ps1 -Variant Standard
.\Screen-to-OMT.exe
```

建置網址音訊版改用 `.\build.ps1 -Variant UrlAudio`；未指定 `-Variant` 時預設為 `UrlAudio`。可用 `-OutputName` 指定不同 EXE 檔名。標準版在編譯時排除 HTTP 音訊伺服器與混音器。

執行程式後選擇輸入數量、名稱、裝置類型及來源，按下各路「開始」。
在 FreeShow 的 OMT 清單選取該路名稱即可；本工具不建立多路合併來源。
完整步驟見 [使用說明](docs/USER_GUIDE.md)。

## 限制

- 音訊支援及 FreeShow 相容性見 [聲音設定](docs/AUDIO.md)。本機 FreeShow 1.6.7 及目前上游的 OMT 接收只讀影像，不會播放本工具送出的 OMT 聲音。
- Windows 內建無線顯示器一次接收一台裝置；其他路可以擷取不同程式視窗。
- 來源視窗可以被其他視窗遮住，但請勿最小化。
- 最大模式不保證 120 fps。Windows 擷取會處理系統提供的每張畫面；Apple 的最高幀率請求仍由來源裝置決定是否採用。
- 預覽以約 60Hz 排程，與 OMT 影像傳送頻率分開；實際更新率依來源及電腦效能而定。
- 斷線以來源管線關閉或來源程序結束判斷；不以靜止畫面的閒置時間判斷。
- AirPlay 密碼及 Windows 配對 PIN 不會替 OMT 來源加密。

## 測試

備妥執行元件後執行：

```powershell
.\tests\run-tests.ps1
.\tests\run-audio-checks.ps1
```

測試涵蓋三種解析度、來源斷線黑畫面、重連、停止前黑畫面、靜止畫面、其他輸入不受影響，以及模擬 120 fps 的最大模式。
實體裝置、網路及接收端的持續效能仍需實測。

## 本機資料與公開原始碼

`state` 包含本機輸入設定、裝置識別、快取及日誌，不應加入版本控制；密碼內容不會寫入偏好設定。接收器運作時所需的暫存密碼設定會在正常停止時移除。

此資料夾使用獨立 Git 儲存庫。公開原始碼僅包含程式、建置腳本、測試和文件，忽略本機狀態、執行元件、編譯檔、封存與日誌。

第三方專案與授權資訊請見 [THIRD_PARTY.md](THIRD_PARTY.md)。
