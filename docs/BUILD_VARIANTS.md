# Windows 下載版本

1.3.1 Beta 1 提供兩個獨立完整 ZIP，執行時視窗標題會標示版本種類。

| 功能 | 標準版（Standard） | 網址音訊版（URL Audio） |
| --- | --- | --- |
| AirPlay、Android USB／網路、視窗擷取 | 有 | 有 |
| 各路獨立 OMT 影像與聲音、音量／靜音 | 有 | 有 |
| 放大預覽監聽、全螢幕、裝置比例 | 有 | 有 |
| 灰綠色圖示 | 有 | 有 |
| 混合各路聲音為本機 HTTP MP3 網址 | 無 | 有 |
| FreeShow 內建「音訊串流」接收 | 無 | 有 |
| HTTP 音訊伺服器與混音器程式碼 | 不編入 EXE | 編入 EXE |
| LAME MP3 執行元件與對應原始碼 | 不附 | 隨包提供 |

標準版的 OMT 聲音需要接收端支援；已確認的 FreeShow 1.6.8 OMT 接收只讀影像。若要讓原版 FreeShow 播聲音，選擇「網址音訊版」，依 [FreeShow 音訊串流設定](FREESHOW_AUDIO_STREAM.md) 操作。FreeShow 實際喇叭播放與影音同步仍需使用者測試。

## 更新與切換

1. 停止輸入及音訊串流，關閉舊版工具。
2. 下載需要的版本，完整解壓到新的資料夾，保留原資料夾作備份。不要把兩個 ZIP 解壓到同一資料夾。
3. 需要保留輸入設定時，在程式關閉期間將舊資料夾的 `state` 複製到新資料夾；設定含本機裝置資訊，不要公開。
4. 開啟新資料夾的 `Screen-to-OMT.exe`。兩個版本不要同時接收相同裝置。
5. 切換至標準版前，在 FreeShow 停止舊音訊網址；標準版不會開啟網址服務。

Mac 目前維持 1.3.0 Universal 標準版，支援 Android USB／網路與 OMT 輸出，尚無 HTTP 音訊串流。此 Windows 版本拆分不代表新增 Mac 音訊功能。

## 從原始碼建置

```powershell
.\build.ps1 -Variant Standard -OutputName Screen-to-OMT-Standard.exe
.\build.ps1 -Variant UrlAudio -OutputName Screen-to-OMT-URL-Audio.exe
.\tests\run-variant-checks.ps1
```

共用輸入仍需要原有的 `vendor` 執行元件。只有網址音訊版需要 `tools/install_mp3.py` 準備的 LAME；請保留其授權與對應原始碼。完整來源可以同時包含兩版檔案，標準版 EXE 只編入所需檔案。
