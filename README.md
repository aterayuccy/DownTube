# 拾字 Caption Notes

YouTube 字幕閱讀工具，提供原始字幕、時間軸跳轉、關鍵字搜尋與私人字幕收藏。以使用者名稱登入，不需要 AI 金鑰、Poe 帳號或點數。

## 使用方式

1. 登入或註冊，貼上 YouTube 網址並按「讀取字幕」。
2. 可切換影片本身提供的字幕語言（包含自動字幕）。
3. 搜尋關鍵字，符合的文字會標亮。
4. 點字幕旁的時間，在 YouTube 開啟對應片段。
5. 按「儲存字幕」保存至帳號的「我的收藏」。同影片、同語言重複儲存會更新既有收藏；重新開啟不必向 YouTube 再抓字幕。

無字幕、私人影片、YouTube 存取或流量限制仍可能導致讀取失敗。網站不產生或翻譯字幕。

## 本機開發

已安裝本專案 portable .NET、MySQL 與 frontend/node_modules 時，執行 `./start-dev.ps1`。
網站：http://127.0.0.1:5173/；API：http://127.0.0.1:5080/。
執行 `./stop-dev.ps1` 可停止本專案服務。

標準安裝需 .NET 10、Node.js、MySQL 8。
在後端本機設定或環境變數設定 `ConnectionStrings__Database`。勿提交資料庫密碼。
前端執行 `npm ci`、`npm run dev`；後端執行 `dotnet run --project backend` 並配置 API 為 5080 埠。
也可複製 `.env.example` 成 `.env`，設定資料庫密碼後執行 `docker compose up --build`，網站為 http://localhost:8080/。

## 驗證

- `npm --prefix frontend run build`
- `.tools/dotnet/dotnet.exe run --project tests/CaptionExtracter.Checks.csproj`
- `./tests/smoke.ps1`（後端啟動後）

AI 翻譯、分析、個人化及 Poe 連接已移除。新的字幕收藏 API 為 `/api/subtitles`，依登入帳號隔離。既有資料庫的歷史資料未刪除，新介面不再讀取或顯示舊 AI 分析資料。


字幕儲存使用一小時的伺服器暫存；超時需重新讀取。已儲存的收藏保存在 MySQL，不隨暫存到期消失。
整合測試：執行測試專案並傳入 --subtitles（需啟動本機服務），會測試保存內容、重複儲存及帳號隔離，並清除測試帳號。


## 收藏分類與操作

- 點 Logo 回字幕頁，點右上角頭像進入收藏。
- 收藏的分類區保留一個「新增分類」入口；用字幕卡片上的選單指定分類。
- 未指定分類的字幕保留在「全部收藏」，不另設「未分類」入口；分類可更名，刪除分類不會刪除字幕。
- 網址欄的叉鍵可清空輸入；「複製全部字幕」複製所有字幕純文字（以換行分隔，不受搜尋篩選影響）。


## Render 部署

`render.yaml` 使用單一 Docker Web Service，同一網域提供前端與 API。Docker 最後的 `render` 階段是預設部署目標，支援 Render 的 `PORT`。

1. 從 GitHub 倉庫建立 Render Blueprint。
2. 採用 Neon Free PostgreSQL。在 Neon 建立免費專案後，將連線 URL 放進 Render 秘密環境變數 `ConnectionStrings__Database`。Blueprint 已設定 `Database__Provider=Postgres`；支援 `postgresql://USER:PASSWORD@HOST/DATABASE?sslmode=require`，程式會驗證 TLS 憑證與主機名稱。不要提交真實連線 URL。
3. 正式環境啟動時初始化並驗證資料庫，設定失敗會停止啟動。Render 平時檢查 `/api/health`，避免定期喚醒 Neon；需要時可手動檢查 `/api/ready`。
4. 雲端帳號與收藏使用雲端資料庫；本機資料不會自動上傳。部署重啟後可能需要重新登入。

目前 Blueprint 的 Web Service 選用 Free，不會建立付費資料庫。Neon 請選 Free，不啟用付費升級；受免費儲存及運算配額限制。Render Free 閒置會休眠，第一次開啟可能較慢。不要使用 30 天到期的 Render Free Postgres 保存長期收藏。YouTube 可能限制雲端 IP 的字幕存取，上線後仍需以實際影片驗證。

本機預設仍用 MySQL。雲端 PostgreSQL 使用獨立資料庫，本機資料未自動搬移。GitHub Actions 使用暫存 PostgreSQL 驗證註冊、收藏、分類與帳號隔離。

