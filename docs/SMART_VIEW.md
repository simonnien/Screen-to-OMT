# Samsung Smart View 直接接收（測試版）

此功能讓 Android 手機的 Miracast 畫面經 Windows 接收 API 解碼後，透過本機具存取限制的管線傳給 OMT。
不需要安裝手機 App，也不擷取 Windows「連線」視窗。其他品牌需本身支援 Miracast；Google Cast 並不是相同協定。

## 必要條件

- Windows 10 2004（19041）或更新版本，x64。
- 可正常運作的 Wi-Fi Direct／Miracast 驅動及硬體，Wi-Fi 請保持開啟。
- 安裝 Windows「無線顯示器」選用功能。
- 先關閉 Windows「連線／無線顯示器」及其他 Miracast 接收器，避免同時占用。
- 本測試版一次提供一個直接接收來源；Apple 和其他程式視窗來源仍可同時使用。

## 接收元件與安裝

主程式是 WinForms，但 Miracast 接收 API 需要封裝的 CoreApplicationView，因此另外提供 `SmartViewReceiver` 接收元件。

1. 在有 Visual Studio C++ x64 Build Tools 和 Windows SDK 的電腦執行 `receiver/build-receiver.ps1`；或下載 GitHub Actions 的 `SmartViewReceiver-windows-x64-test` artifact。
2. 將完整 `SmartViewReceiver` 資料夾放到固定位置，內含 `AppxManifest.xml`、`SmartViewReceiver.exe`、`Assets` 和註冊腳本，註冊後不要移動它。
3. 這是未簽章的開發測試包，需要由使用者自行決定是否啟用 Windows「開發人員模式」。腳本不會開啟開發人員模式、不會安裝信任憑證、不會關閉防火牆。
4. 用 Windows PowerShell 執行該資料夾的 `Register-Receiver.ps1`，註冊給目前登入的 Windows 使用者。

正式對外安裝版本仍需另行完成簽章與安裝包流程。請勿把測試包描述為已完成簽章的正式安裝版。

## 連線

1. 開啟新版主程式，該路裝置選 **Android**，接收方式選 **Smart View 直接接收**。
2. 設定來源名稱與畫質後按「開始」。沒有接收視窗選單是正常情況。
3. 電腦會開啟專用接收元件，請保持它開啟。手機開啟 Smart View，選取該路名稱。
4. 配對 PIN 會顯示在主程式該路狀態，依手機提示輸入。
5. FreeShow 選取對應名稱的 OMT 來源。
6. 手機斷線時會輸出黑畫面並等待重連；按停止會關閉此接收工作階段。

接收器會暫時使用該路名稱並要求 PIN，正常停止時還原原本的 Miracast 名稱與授權設定。若程序被強制結束而未還原，請到 Windows 投影設定確認名稱及配對設定。

## 驗證範圍

來源管線、OMT 解析度、黑畫面與最大幀率可用 `tests/run-tests.ps1` 驗證。
原生接收器建置由 CI 驗證。Samsung 實體配對、PIN、連續畫面、重連與延遲仍需要實機測試；不要把「編譯成功」當作手機已連線成功。

## 回復

直接接收不相容時，先停止該路，改回「無線顯示器視窗」即可使用原有擷取流程。
接收元件可以在 Windows 的已安裝應用程式中解除安裝；解除安裝前先停止接收。
