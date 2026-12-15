# Cloudflare 免費額度展示版

展示網址：https://papertrail-demo.jjohn194341.workers.dev

網站使用 Workers 與獨立 D1 資料庫，無需筆電持續開機。原有 .NET 專案仍保留在 `../src/PaperTrail`；此版本不依賴本機 SQLite，不會自動上傳原有公文。

展示帳號預設帳號就是密碼：101／101（收發）、201／201（承辦）、000／000（管理員）。不強制修改密碼。先以假資料完整展示建檔、QR、送件、簽收、拒收、撤回、結案及歷史紀錄。

各單位一般同仁與收發人員都可以主動「建立公文」，由自己持有、列印標籤後送給指定收件人。發起人與發起單位由登入帳號自動帶入並保存快照。管理員維護帳號與處理例外，不參與一般寄件；一般同仁不可查閱或列印自己未經手的公文。現在仍由指定同仁簽收，尚無「送給辦公室後由該單位任一人簽收」的共用收件匣。

## 開發與發布

```text
npm ci
npm run seed
npx wrangler d1 execute papertrail-demo --local --file schema.sql
npx wrangler d1 execute papertrail-demo --local --file seed.sql
npm run dev
```

```text
npm test
npx wrangler d1 execute papertrail-demo --remote --file schema.sql
npx wrangler d1 execute papertrail-demo --remote --file seed.sql
npm run deploy
```

`seed.sql` 為產生的假資料檔，包含有鹽的 PBKDF2 密碼雜湊，不提交至 Git。初始化指令不覆寫既有帳號或公文。重新部署程式不會清空 D1。

`wrangler.jsonc` 的資料庫只用於本專案，不得替換為捷運系統的 D1 ID。`public` 只包含網站 CSS、JS 與固定版本掃碼元件，不包含資料庫、金鑰或本機公文。

## 驗證

`npm test` 使用打包後的 Worker 與 Miniflare/D1 驗證交易、權限、同時簽收／撤回、版本衝突、補印與 HTTP 表單防偽。

`scripts/browser-qa.cjs` 使用既有 Chrome 與 Playwright，預設對本機 8787 測試桌面、390px 手機畫面、完整交接、QR 解碼及模擬相機。`PAPERTRAIL_BASE_URL` 可以指定正式網址；這項測試會在目標網站新增一份明確標示的假公文並結案，不會刪除資料。

## 平台與使用範圍

不使用 Containers，不購買網域，不升級 Workers 方案。使用平台提供的 workers.dev HTTPS 網址。在 Workers／D1 免費額度內使用；超過免費額度時平台可能停止服務，並非保證無限制免費。帳號原有方案不由本專案變更。

這是公開的假資料展示環境，請勿輸入真實公文、個資或正式密碼。首次上線將提供兩筆可操作的範例公文。正式內網仍可沿用 .NET 版；兩版資料目前各自獨立。

此版本使用 Workers Web Crypto PBKDF2 而非 .NET 版 BCrypt，未做原資料庫的密碼匯入。所有交接寫入均以 D1 batch 交易及 RowVersion 條件保護；公文最多只有一筆待簽收交接。歷史姓名與單位保存當時快照。
