# YoutubeCaptionReader

YouTube 字幕閱讀器，提供字幕閱讀、時間軸跳轉、關鍵字搜尋、複製及檔案匯出。免登入即可使用閱讀功能；登入後可收藏字幕，並以自訂分類整理影片。

**[開啟線上網站](https://youtubecaptionreader.alwaysdata.net/)** · [中文使用說明](https://youtubecaptionreader.alwaysdata.net/guide/zh-TW/) · [English guide](https://youtubecaptionreader.alwaysdata.net/guide/en/)

## 功能

| 功能 | 說明 | 是否需要登入 |
| --- | --- | --- |
| 影片佇列 | 一次最多加入 10 部影片，依序讀取，顯示縮圖、標題與頻道名稱 | 否 |
| 字幕閱讀 | 讀取影片提供的字幕軌，包含可取得的自動字幕 | 否 |
| 時間軸 | 點擊字幕時間，在 YouTube 開啟對應片段 | 否 |
| 關鍵字搜尋 | 搜尋字幕內容並標亮符合文字 | 否 |
| 複製字幕 | 一鍵複製全部字幕文字，不受搜尋篩選影響 | 否 |
| 匯出檔案 | 匯出 TXT、SRT、JSON、CSV，保留完整字幕 | 否 |
| 收藏與分類 | 儲存字幕、建立分類、調整分類及取消儲存 | 是 |
| 帳號管理 | 修改使用者名稱、修改密碼及刪除帳號 | 是 |

介面提供 **English／繁體中文** 與 **淺色／深色**，預設英文及淺色。介面語言不會翻譯影片標題、字幕內容或自訂分類名稱。

## 使用流程

1. 貼上 YouTube 影片網址，按「加入佇列」，最多加入 10 部不同影片。
2. 按佇列底部的「讀取字幕」。每支影片獨立顯示進度與錯誤，單支失敗不會中斷其餘項目。
3. 點選完成的影片卡片，閱讀字幕、選擇影片提供的字幕語言，或搜尋關鍵字。
4. 使用時間軸開啟對應片段，按「複製全部字幕」，或在閱讀頁底部匯出檔案。
5. 如需收藏與分類，從右上角三條橫線選單選擇「註冊／登入」。登入後從頭像選單進入「我的收藏」。

停止讀取會保留已完成內容，再次讀取只處理尚未完成的項目。佇列及未儲存內容不會永久保存；收藏內容則儲存在資料庫，可於登入後重新開啟。

### 匯出格式

| 格式 | 內容與用途 |
| --- | --- |
| TXT | 每段字幕換行的純文字，適合閱讀及筆記 |
| SRT | 含編號、起訖時間與文字，適用於相容播放器及剪輯軟體；缺少有效時間資訊時無法匯出此格式 |
| JSON | 影片資訊、字幕語言、原始文字及時間資料，適合程式處理 |
| CSV | 序號、起訖秒數、持續時間與文字；使用 UTF-8 BOM，並防止字幕欄位被試算表視為公式 |

匯出檔案由瀏覽器產生。訪客與登入使用者皆可匯出，不需另外提供 API 金鑰。

### 收藏與帳號

- 使用不可重複的使用者名稱登入；不使用信箱登入。
- 同一影片、同一語言重複儲存會更新既有收藏，並保留原有分類。
- 尚未分類的影片顯示在「全部收藏」，不另設「未分類」入口。
- 刪除分類不會刪除字幕；取消儲存不影響其他帳號的收藏。
- 字幕讀取後的伺服器暫存有效期為一小時；儲存後的收藏不受暫存到期影響。
- 修改使用者名稱、密碼或刪除帳號均須驗證目前密碼。修改密碼會使舊登入失效；刪除帳號會一併刪除該帳號的收藏與分類。

## 技術架構

| 層級 | 技術 |
| --- | --- |
| 前端 | React 19、Vite、Lucide 圖示、自行託管字型 |
| 後端 | C#、ASP.NET Core／.NET 10、Cookie 驗證 |
| 字幕讀取 | YoutubeExplode |
| 本機資料庫 | MySQL 8.4、MySqlConnector |
| 線上資料庫 | Neon PostgreSQL、Npgsql |
| 線上部署 | alwaysdata，同一網域提供前端與 API |
| 版控與驗證 | GitHub、GitHub Actions、Docker Compose |

本機與線上資料庫相互獨立，帳號及收藏不會自動同步。專案資料夾與 GitHub 儲存庫名稱為 `YoutubeCaptionReader`；後端專案檔仍沿用 `backend/CaptionExtracter.csproj`。

```text
YoutubeCaptionReader/
├── backend/                 # API、帳號驗證、字幕服務與資料存取
├── frontend/                # React 介面及靜態中英文使用說明
├── tests/                   # 後端整合檢查與前端工具測試
├── .github/workflows/       # 自動建置與 PostgreSQL 整合驗證
├── compose.yaml             # 本機 MySQL、API、Nginx 容器
├── Dockerfile               # 前端、後端及單一服務部署建置階段
├── start-dev.ps1            # 使用已安裝的本機開發工具啟動服務
└── stop-dev.ps1             # 停止腳本管理的本機服務
```

## 本機啟動

先取得原始碼：

```powershell
git clone https://github.com/aterayuccy/YoutubeCaptionReader.git
cd YoutubeCaptionReader
```

### Docker Compose

需安裝支援 Docker Compose 的 Docker 環境。

```powershell
Copy-Item .env.example .env
# 編輯 .env，替換 MYSQL_PASSWORD 與 MYSQL_ROOT_PASSWORD，使用不同的強密碼。
docker compose up --build
```

網站位於 [http://localhost:8080/](http://localhost:8080/)。MySQL 資料及開發用登入金鑰使用具名 volume 保存；若要保留資料，停止時不要移除 volume。

### 分別執行前後端

需安裝 **.NET 10 SDK、Node.js 22 與 MySQL 8.4**，並建立本機 MySQL 資料庫及具備該資料庫權限的使用者。以下示範使用 `caption_notes` 資料庫與 `caption` 使用者，請依實際設定調整。

在第一個 PowerShell 終端設定後端環境變數並啟動：

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Database__Provider = 'MySql'
$env:ConnectionStrings__Database = 'Server=127.0.0.1;Port=3306;Database=caption_notes;User ID=caption;Password=YOUR_LOCAL_PASSWORD'
dotnet run --project backend --urls http://127.0.0.1:5080
```

在第二個終端回到專案根目錄，啟動前端：

```powershell
npm ci --prefix frontend
npm run dev --prefix frontend
```

- 前端：[http://127.0.0.1:5173/](http://127.0.0.1:5173/)
- API：[http://127.0.0.1:5080/api/health](http://127.0.0.1:5080/api/health)
- Vite 將 `/api` 請求代理到本機後端的 `5080` 埠。

若本機已備妥 `.tools/` 中的 portable .NET、MySQL、資料目錄、前端依賴及 `backend/appsettings.Development.json`，可使用 `./start-dev.ps1`，並以 `./stop-dev.ps1` 停止。這些個人開發工具、資料與秘密設定不包含在 Git 儲存庫中；首次取得專案請使用上述 Docker 或標準安裝方式。

## 建置與測試

在專案根目錄執行：

```powershell
npm run build --prefix frontend
node --test tests/*.test.mjs
dotnet build tests/CaptionExtracter.Checks.csproj
dotnet run --project tests/CaptionExtracter.Checks.csproj
```

啟動本機 API，並讓測試程序使用同一個本機資料庫設定後，可執行整合測試：

```powershell
./tests/smoke.ps1
dotnet run --project tests/CaptionExtracter.Checks.csproj -- --subtitles --account
```

整合測試會建立及清理臨時帳號，驗證收藏、分類、帳號隔離、使用者名稱唯一性及登入撤銷等行為。測試用資料庫應與正式環境分開。

`tests/discovery-security.test.mjs` 的 HTTP 檢查需以 `SECURITY_BASE_URL` 指定 localhost 測試 API，並將該 API 的 `--webroot` 設為已建置的 `frontend/dist`；未指定時會略過 HTTP 部分。此檢查會刻意耗盡測試限流額度，只允許對 localhost 執行。GitHub Actions 使用臨時 PostgreSQL 驗證前後端與安全邊界。

## 部署

目前線上站使用 **alwaysdata + Neon PostgreSQL**。正式環境至少需設定：

| 環境變數 | 用途 |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT=Production` | 啟用正式環境 Cookie 與安全標頭設定 |
| `Database__Provider=Postgres` | 使用 PostgreSQL |
| `ConnectionStrings__Database` | 私密資料庫連線字串，透過主機的環境變數保存 |

前端執行 `npm run build --prefix frontend` 後，將 `frontend/dist` 內容放到後端發佈目錄的 `wwwroot`。Linux 主機可使用 `dotnet publish backend/CaptionExtracter.csproj -c Release -r linux-x64 --self-contained true` 產生自包含部署版本。容器部署可使用 Dockerfile 的 `render` 建置階段，將前後端整合為單一服務；`render.yaml` 保留作為其他部署方式的設定範例。

- 正式站應使用 HTTPS，並持久保存登入保護金鑰；不要把金鑰放進公開的 `wwwroot`。
- `/api/health` 檢查程式是否回應，`/api/ready` 會進一步確認資料庫可連線。
- 更新前備份既有版本，部署後驗證就緒狀態與主要操作。
- SSH 私鑰、資料庫密碼、`.env`、本機設定與資料庫檔案不得提交到 GitHub。

## 安全與搜尋設定

- 密碼使用雜湊保存；正式登入 Cookie 使用 HttpOnly、Secure 與 SameSite。
- 收藏與分類由後端驗證資料擁有者，SQL 使用參數化查詢。
- 寫入 API 需要 CSRF 防護標頭，並設有請求大小、頻率、同時處理數量與逾時限制。
- 影片網址只接受指定 YouTube 網域及合法影片 ID，匯出檔名與 CSV 內容另有安全處理。
- 反向代理環境下，連線來源的限流額度可能由多位訪客共用；只有確認可信代理後，才應設定客戶端 IP 轉送。
- 首頁與中英文使用說明提供 canonical、搜尋摘要與網站地圖；收藏、影片閱讀頁及 API 不作為公開搜尋內容。
- 保留首頁的 `google-site-verification` 標記，避免後續更新使網站驗證失效。提交 sitemap 或申請索引不代表一定收錄或取得排名。

## 使用限制

本站讀取 **YouTube 原本提供的字幕**，不執行 AI 分析、語音辨識或字幕翻譯。沒有可用字幕、私人、下架或受限制的影片，可能無法讀取；自動字幕也可能包含錯字。

YouTube 可能暫時限制主機 IP 或要求機器人驗證。因此，即使影片能在使用者瀏覽器播放，網站主機仍可能讀取失敗。重複點擊不會解除上游限制，已儲存的字幕則可從資料庫重新閱讀。

匯出與使用字幕時，請確認具備所需權利並尊重創作者。本站與 YouTube、Google 無隸屬關係。
