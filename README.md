# 紙本公文追蹤系統 PoV

## 免費額度線上展示

[開啟 Cloudflare 展示網站](https://papertrail-demo.jjohn194341.workers.dev)。收發帳號 `101 / 101`、承辦帳號 `201 / 201`、管理員 `000 / 000`，不強制改密碼。可用一般／無痕視窗模擬兩人交接，筆電關閉後網站仍可存取。

線上版位於 `cloudflare`，使用 Workers 與獨立 D1；詳細開發、測試和部署步驟見 `cloudflare/README.md`。只使用全新假資料，不連接本機公文資料庫或捷運系統。原有 .NET 版及資料仍保留，兩版各自獨立。

依「計畫2｜紙本公文追蹤系統 PoV 架構」建立的 ASP.NET Core MVC 網站。以假資料驗證建檔、列印 QR、送件、簽收、拒收、撤回、結案與流向查詢。設計規模為 30–50 人，尚待兩支實體手機與印表機驗收。

## 在這台電腦啟動

1. 雙擊根目錄的 `啟動系統.cmd`，保持視窗開啟。
2. 用電腦瀏覽器開啟 <http://127.0.0.1:5080>。
3. 預設帳號就是密碼，例如 `101 / 101`、`201 / 201`、`000 / 000`。
4. 登入後直接開始操作，不必更改密碼。
5. 手機測試時，另外雙擊 `啟動手機連線.cmd`，在手機開啟該視窗顯示的 HTTPS 網址。電腦和兩個視窗都要保持開啟。

Cloudflare 的暫時網址重開會更換。QR 只包含公文編號，因此標籤不必因網址變更重印。手機原生相機通常只顯示編號；請先登入網站，再按「掃碼查詢」。

## 測試帳號

| 員工編號 | 姓名 | 單位 | 角色 |
| --- | --- | --- | --- |
| 000 | 管理員 | 系統管理 | 管理員 |
| 101 | A | 收發室，501 | 收發人員 |
| 201、202 | B、C | 第一承辦組，502 | 一般同仁 |
| 301 | D（課長） | 課長室，503 | 一般同仁 |
| 401、402 | E、F | 第二承辦組，504 | 一般同仁 |
| 601 | G（主任） | 主任室，505 | 一般同仁 |
| 701 | H（處長） | 處長室，506 | 一般同仁 |

所有展示帳號的預設密碼皆與員工編號相同，不需要強制改密碼；新增帳號及管理員重設密碼也採相同規則。可以自行選擇改密碼，沒有最短字數要求。`000` 可以重設其他帳號密碼；重設會撤銷既有工作階段。密碼以 BCrypt 雜湊儲存。連續錯誤 5 次鎖定 15 分鐘，登入維持 8 小時。帳號停用後，下一次請求即使仍帶有 Cookie 也不能使用。

需要把既有帳號恢復成「帳號即密碼」時，先停止網站再執行 `scripts/reset-demo-passwords.ps1`，完成後重新啟動網站。公文、交接紀錄與帳號啟停狀態保留。

## 已實作

- 六張資料表：Units、Users、Documents、Handoffs、DocumentEvents、DocNoSequence。
- 每年重新起算的 `DOC-YYYY-0001` 編號；年度以臺北時間判定。
- 各單位的一般同仁與收發人員皆可主動建立公文、列印 90 × 50 mm QR 標籤並送件；補印留紀錄，主旨取前 20 個文字元素。
- 發起人及發起單位由登入帳號帶入並保存於建檔紀錄。一般同仁只能列印自己有查閱權限的公文。
- 手機相機掃碼、編號手動輸入、USB 掃描槍輸入搜尋框。
- 持有中、待簽收、已結案三種狀態及完整交接流程。
- 送件至簽收前持有人不變；拒收或撤回會回到持有中。
- 僅指定收件人可簽收或拒收，拒收須填原因；僅送件人可撤回。
- 一般同仁只查經手過的公文及目前送給自己的公文；收發與管理員可查全部。
- 交接時間、在途時間、分段辦理時間及操作者當時的姓名、單位快照。
- 管理員建立、編輯、停用帳號，重設密碼與維護單位；不提供自行註冊或刪帳號。
- 管理員更正持有人須填原因，既有待簽收交接一併撤回並留紀錄。
- 資料庫交易、程式管理的 RowVersion，以及「每份公文最多一筆待簽收」唯一索引。
- POST 防偽驗證、伺服器權限檢查、停用帳號即時失效、本機保存登入金鑰。
- 收發／管理員可看全系統待簽收數與最早建檔未結案公文；清單最多顯示 100 筆，提供搜尋。

「列印完成」代表系統已建立列印請求紀錄，不代表印表機確認出紙。同一份公文再次由列印按鈕開啟時記為補印；列印預覽的瀏覽器重印無法確認實際張數。

## 驗證

```powershell
./scripts/test.ps1
```

自動測試涵蓋流程與權限、拒收理由、過期版本、同時簽收／撤回、資料庫唯一限制、年度流水號、歷史單位、補印、SQLite 原生版本、真實 HTTP 表單、防偽驗證、帳號即密碼、直接登入、選用短密碼、登入鎖定與停用工作階段。

另有 Chrome 瀏覽器驗證：

```powershell
./scripts/test-browser.ps1
```

需要既有 Chrome、Node.js、Playwright；目前使用本機 Codex 隨附的 Playwright。測試在 5081 啟動獨立資料庫，不更改 5080 的展示帳號或公文；截圖、測試密碼與資料庫僅存於忽略的 `tmp/qa-*`。涵蓋桌面、390px 手機畫面、真實表單交接、標籤尺寸與 QR 解碼、模擬相機啟停。實體相機、USB 掃描槍、實際印表機仍須人工測試。

## 換電腦建置

安裝 Git 與 PowerShell，執行 `scripts/setup.ps1`。腳本從 Microsoft 官方下載 .NET 10 SDK 至 `.tools/dotnet`，從 NuGet 還原固定版本套件至 `.packages`。再執行 `scripts/start.ps1`。

掃碼套件 html5-qrcode 2.3.8 已存於 `wwwroot/lib`，保留 Apache-2.0 授權，瀏覽器執行時不依賴 CDN。QR 由伺服器 QRCoder 產生。SQLite 原生程式庫另釘選至 3.53.3，避免舊版相依套件的已知弱點。

## 保留 .NET 的常駐部署

執行 `scripts/publish.ps1` 產生 Release 部署 ZIP，輸出至 `output/deploy`。套件包含網站程式與靜態資源，排除本機資料庫、帳密清單與登入金鑰。完整步驟見 `docs/NET部署說明.md`。實際上線仍須提供可執行 .NET 10 且具永久磁碟的主機，以及固定網址和 HTTPS 設定。

## 重要檔案與部署邊界

- 主要程式：`src/PaperTrail`；測試：`tests/PaperTrail.Tests`。
- 展示資料庫：`src/PaperTrail/App_Data/papertrail.db`。使用 SQLite WAL，備份請先停止網站，或使用 SQLite 線上備份 API，勿在執行中僅複製主檔。
- 本機登入金鑰：`src/PaperTrail/App_Data/keys`。金鑰與資料庫均不入版控。
- 不要把真實公文、個資或正式密碼輸入此 PoV。
- 本機為 HTTP loopback，手機經 Cloudflare HTTPS 存取。僅信任預設的 loopback 反向代理，不信任任意外部 Forwarded Headers。
- 本機以 Production 錯誤頁執行；除錯時可加 `scripts/start.ps1 -Development`。
- `Demo:Enabled` 控制假帳號初始化。正式環境必須關閉；正式的首位管理員建立流程尚須另外規劃。
- 目前以 `EnsureCreated` 初始化新資料庫；尚未導入正式 EF migrations。既有資料庫不能靠重啟自動套用未來欄位變更。
- 搬到 SQL Server 時，需要新增該 provider、調整 provider 選擇、產生並驗證 migrations，再處理資料移轉。不能保證僅改連線字串即可完成。
- 代理人、附件、逾期通知、完整報表、AD／SSO、正式內網 IIS、正式備份排程均未納入本次 PoV。

## 下一步人工驗收

依 `docs/操作說明.html` 進行雙手機交接及印表機驗收。文件提到的「辦公室例子 8 步」沒有附上逐步內容，因此目前提供 A 至 H 的建議路徑供排練，需與同事的實際情境核對。

程式碼與版本紀錄已推送至 [GitHub：forever01260407/PoV_doc](https://github.com/forever01260407/PoV_doc)。SDK、套件快取、初始密碼、資料庫、登入金鑰與測試資料不會被提交。Cloudflare 網站目前以 Wrangler 部署，尚未設定 GitHub 推送後自動部署。

參考：[EF Core SQLite 限制](https://learn.microsoft.com/ef/core/providers/sqlite/limitations)、[並行衝突處理](https://learn.microsoft.com/ef/core/modeling/concurrency)、[Cloudflare Quick Tunnels](https://developers.cloudflare.com/tunnel/get-started/quick-tunnels/)。
