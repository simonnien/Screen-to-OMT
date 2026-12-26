# 執行元件

第三方執行元件不納入 Git。建置程式本身只需要 Windows x64 的 .NET Framework 編譯器，但接收及測試需要以下資料夾：

```text
vendor/
  uxplay/uxplay-windows.exe
  omt/Libraries/Winx64/libomt.dll
  omt/Libraries/Winx64/libvmx.dll
  omt/Libraries/Winx64/libomtnet.dll
  capture-python/python.exe
  capture-python/Lib/site-packages/
```

## AirPlay 與 GStreamer

使用 [uxplay-windows](https://github.com/leapbtw/uxplay-windows) 的 Windows x64 發行版。已使用的相容版本為 `2.0.0.1736`。
將完整程式與 GStreamer／Qt 相依檔放入 `vendor/uxplay`，不要只放 EXE。
Apple 接收需要 Bonjour 服務；首次設定依上游程式的安裝流程完成。

「跟隨裝置」模式會使用 GStreamer GDP 將來源尺寸與每幀畫面一起傳到本機管線，旋轉時不會猜測黑邊。固定 16:9 仍沿用原本的原始影像管線。完整 Windows 發行包包含 `vendor/uxplay/lib/gstreamer-1.0/libgstgdp.dll`。

自行準備執行元件時，既有 GStreamer 為 **1.28.1**，請執行 `vendor\capture-python\python.exe tools\install_gdp.py` 安裝相同版本的 GDP 外掛。腳本只從 [MSYS2 官方封存](https://repo.msys2.org/mingw/ucrt64/mingw-w64-ucrt-x86_64-gst-plugins-bad-1.28.1-1-any.pkg.tar.zst) 擷取單一 DLL，檢查封存與 DLL 的 SHA-256，不會修改系統安裝。封存 SHA-256：`026cf734ebc3b4bef6b61e9dddc11bbbc30f7b839417fb2ec10e4ea6ff713453`；DLL：`b78488c674375368cbd78e5367eee6c72df12e7ce809087964cae49076c5397c`。上游原始碼與授權見 [GStreamer GDP](https://gitlab.freedesktop.org/gstreamer/gstreamer/-/tree/1.28.1/subprojects/gst-plugins-bad/gst/gdp)，本專案保留 LGPL 授權文本。

本工具暫時使用上游的使用者參數檔並在正常停止時還原。使用期間不要另開一份獨立接收器修改參數。

## FreeShow 本機 MP3 音訊串流

完整 Windows 包包含 `vendor/uxplay/libmp3lame-0.dll`，不需安裝系統編碼器或音效驅動。自行建置時執行 `vendor\capture-python\python.exe tools\install_mp3.py`，會校驗下載並放入可攜元件及對應原始碼封存。

採用 MSYS2 UCRT64 LAME 3.100-3：[二進位](https://mirror.msys2.org/mingw/ucrt64/mingw-w64-ucrt-x86_64-lame-3.100-3-any.pkg.tar.zst) SHA-256 `6bc4bf7d2f39a941a695b228818a8c846a53c43c20117e0707e08977b0dd0da9`；DLL `7ae709bf841478222fc468d6aa08cdb47a683feb40ff13fe9fb36359333d4559`。[來源及建置補丁](https://mirror.msys2.org/mingw/sources/mingw-w64-lame-3.100-3.src.tar.zst) SHA-256 `dfd51143ea25aa0b67f5d355127b8a89a27379b1b128f0b2f9eed7c3327656ab`。授權見 [LAME-LICENSE.txt](LAME-LICENSE.txt)。

## OMT

從 [Open Media Transport](https://github.com/openmediatransport) 取得 Windows x64 原生程式庫，將相依 DLL 放入上述資料夾，保留其授權文件。

## 視窗擷取

使用 Python `3.12.10` Windows x64 embedded distribution，以及 `windows-capture==2.0.1`、`numpy`、`opencv-python`。
將套件與其相依檔安裝至此 embedded Python 的 `Lib/site-packages`。`python312._pth` 應包含：

```text
python312.zip
.
Lib\site-packages
```

套件需符合 Python 3.12／Windows x64。不要把另一台電腦的虛擬環境直接搬入。

Python 可從 [python.org](https://www.python.org/downloads/windows/) 取得；各套件可從 [PyPI](https://pypi.org/) 取得。

`src/capture_smartview.py` 是執行時必需檔案，需與 EXE 一起更新。

## Android scrcpy

執行 `tools/install-scrcpy.ps1`，或從官方 scrcpy 5.0.1 Windows x64 發行包將全部檔案放入 `vendor/scrcpy`。包含 scrcpy.exe、scrcpy-server、adb.exe、相依 DLL 及 LICENSE.txt。不要只複製 EXE。

scrcpy USB／網路輸入也使用上述 Python 視窗擷取元件；`src/capture_timing.py` 需與 `src/capture_smartview.py` 一起更新。手機授權及配對見 [Android 使用說明](ANDROID_SCRCPY.md)。
