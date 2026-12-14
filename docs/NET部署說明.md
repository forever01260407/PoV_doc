# .NET 展示版部署

此部署沿用現有 ASP.NET Core MVC 與 SQLite。先在支援 .NET 的常駐主機上部署，固定網址與 HTTPS 依主機環境設定。Cloudflare 可用於網域及 HTTPS 入口；此部署包不適用於 Workers 的直接部署。

## 發布包

在開發電腦執行 `scripts/publish.ps1`，會產生 `output/deploy/PaperTrail-日期時間-識別碼.zip`。套件包含編譯後程式、網頁靜態資源、設定及 IIS 的 web.config，不包含開發電腦的資料庫、帳密清單或登入金鑰。

主機須有 .NET 10 ASP.NET Core Runtime。使用 Windows IIS 時安裝 .NET 10 Hosting Bundle，並將網站實體路徑設為解壓縮後的資料夾。不要將目錄設為僅下載靜態檔案的網站。

## 直接執行檢查

在解壓後的資料夾執行：

```text
dotnet PaperTrail.dll --urls http://127.0.0.1:5080
```

這個指令只用來檢查服務是否能執行，長期上線還需要 IIS 或作業系統服務管理，確保重開機後能啟動。

## 網址與 HTTPS

目前設定允許 localhost、127.0.0.1 與 trycloudflare.com。取得正式主機名稱後，把該名稱加入 `AllowedHosts`，或以主機環境變數覆寫。

例如網域為 docs.example.com 時：

```text
AllowedHosts=docs.example.com;localhost;127.0.0.1
```

由同一台主機的 IIS／本機反向代理接收 HTTPS，再轉到應用程式。若主機採用其他反向代理位置，需另外設定可信任代理 IP，不能直接信任任意來源的 Forwarded Headers。手機掃碼需使用可被手機信任的 HTTPS。

## 資料保存

首次啟動空白資料目錄時，展示模式會建立 9 個假帳號，預設帳號就是密碼，例如 101／101、201／201。不強制修改密碼。

網站執行身分必須能讀寫應用程式資料夾內的 `App_Data`，其中存放 SQLite 資料庫與登入金鑰。主機必須提供永久磁碟，不可放在會隨重新部署或重啟清空的暫存空間。

更新版本時，先停止服務、備份並保留既有 `App_Data`，再替換程式檔案；不要用空白資料夾覆蓋既有資料。SQLite 執行中不要只複製主資料庫檔作備份，應先停止服務，或使用 SQLite 線上備份 API。

本機既有公文不會自動包含在發布包。若需要移轉，取得目的地主機後另外安排受控備份及還原。

## 上線驗收

- HTTPS 可開啟登入頁，101／101 與 201／201 可登入。
- 建檔、QR 列印、送件、簽收、拒收、撤回、結案與時間軸可操作。
- 重啟服務後仍保留新建公文。
- 手機相機可開啟並辨識 QR。
- 重開主機後服務會自動恢復。

目前準備的是假資料展示版。正式內網的帳號政策、備份排程與資料庫遷移另行設定。

參考：[Microsoft 部署說明](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/)、[IIS 部署說明](https://learn.microsoft.com/en-us/aspnet/core/tutorials/publish-to-iis)。
