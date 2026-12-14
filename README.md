# Knowledge Vault

Kho tri thức doanh nghiệp chạy **hoàn toàn cục bộ**: nạp tài liệu từ nhiều nguồn, tìm kiếm và hỏi đáp bằng tiếng Việt có **trích dẫn nguồn**, và **chỉ trả về nội dung mà người hỏi được phép xem** (phân quyền ACL). Model AI chạy qua [Ollama](https://ollama.com), dữ liệu không rời khỏi máy.

![CI](https://github.com/phamcongdatt/AI-Local/actions/workflows/ci.yml/badge.svg)

## Tính năng

- **Nạp tài liệu:** upload thủ công, connector thư mục (watch folder), connector REST (API key + webhook). Chống trùng bằng SHA-256, quản lý phiên bản, xoá mềm.
- **Xử lý nội dung:** trích text từ PDF, Word, Excel, txt, ảnh; OCR tiếng Việt bằng Tesseract; tách đoạn; tạo embedding.
- **Tìm kiếm lai:** từ khoá (không phân biệt hoa/thường và dấu, khớp cả tên tài liệu) kết hợp tìm ngữ nghĩa, gộp bằng Reciprocal Rank Fusion.
- **Hỏi đáp RAG:** trả lời dựa trên đoạn trích, kèm chỉ số nguồn `[n]`; không đủ căn cứ thì trả "Không tìm thấy". Hỗ trợ streaming (SSE), phiên trò chuyện có lưu lịch sử, nhớ ngữ cảnh câu hỏi nối tiếp, và trò chuyện xã giao.
- **Phân quyền ACL:** mọi truy vấn được lọc quyền ngay tại database (deny by default); xác thực bằng JWT hoặc danh tính ký HMAC của hệ thống ngoài; ghi nhật ký audit.
- **Giao diện web:** Angular + PrimeNG (hỏi đáp kiểu chat, tìm kiếm, quản trị tài liệu/connector/audit).

## Kiến trúc

Clean Architecture, .NET 10, CQRS với MediatR.

```
src/
  CleanArch.Domain          Entity, interface repository, UnitOfWork
  CleanArch.Application     Use case (Ask, Search, Documents, Connectors, Chats, Acl, Audit), prompt RAG, chính sách tìm kiếm
  CleanArch.Infrastructure  EF Core (SQL Server), tìm kiếm, Ollama, trích xuất nội dung, OCR, connector, background worker
  CleanArch.WebAPI          Controller, xác thực, middleware; phục vụ luôn bản build Angular (wwwroot)
tests/CleanArch.UnitTests   xUnit (SQLite in-memory cho phần truy vấn)
web/                        Angular
Docs/                       SRS.md (yêu cầu), TIEN_DO.md (tiến độ)
```

## Yêu cầu

| Thành phần | Phiên bản |
|---|---|
| .NET SDK | 10.0 (xem `global.json`) |
| SQL Server | bản bất kỳ hỗ trợ collation `Latin1_General_CI_AI` (LocalDB/Express đều được) |
| Ollama | có model chat và model embedding |
| Node.js | 24 (cho giao diện web) |
| Tesseract `vie.traineddata` | tuỳ chọn, chỉ cần khi bật OCR |

## Chạy thử

1. **Model AI**
   ```bash
   ollama pull qwen2.5:3b
   ollama pull bge-m3
   ```
2. **Cấu hình:** sao chép `.env.example` thành `.env` rồi sửa (không commit file này). Tối thiểu cần `ConnectionStrings__DefaultConnection` và `Auth__Jwt__Key` (chuỗi bí mật đủ dài). Ý nghĩa từng biến có ghi chú ngay trong `.env.example`.
3. **API** (tự áp dụng migration khi khởi động):
   ```bash
   dotnet run --project src/CleanArch.WebAPI --launch-profile http   # http://localhost:5194
   ```
4. **Giao diện web** (proxy `/api` sang cổng 5194):
   ```bash
   cd web
   npm ci
   npm start                                                          # http://localhost:4200
   ```

Ở môi trường Development có `POST /api/auth/dev-token` để cấp JWT thử cho một người dùng bất kỳ (kèm nhóm, cờ admin). Ngoài Development endpoint này trả 404; bản thật dùng SSO/OIDC.

## Các endpoint chính

| Endpoint | Mô tả |
|---|---|
| `POST /api/ask`, `POST /api/ask/stream` | Hỏi đáp (một lần / streaming SSE) |
| `POST /api/search` | Tìm kiếm lai, phân trang, lọc nguồn/loại file/ngày |
| `GET/PUT/DELETE /api/chats` | Phiên trò chuyện của người dùng |
| `GET/POST/DELETE /api/documents` | Quản trị tài liệu (admin); `GET /api/documents/{id}/file` mở file gốc theo ACL |
| `POST /api/connectors/{id}/documents` | Hệ thống ngoài đẩy tài liệu bằng API key |
| `GET/PUT /api/acl/user-principals` | Gán nhóm/vai trò thủ công cho người dùng (admin) |
| `GET /api/audit` | Nhật ký truy cập (admin) |
| `GET /health` | Kiểm tra sức khoẻ (có kiểm tra Ollama) |

## Kiểm thử

```bash
dotnet test
```

## CI/CD (GitHub Actions)

- [`ci.yml`](.github/workflows/ci.yml): chạy khi push vào `main` và trên mọi pull request. Job **Backend** restore, build Release và chạy toàn bộ test; job **Frontend** `npm ci` và build Angular.
- [`release.yml`](.github/workflows/release.yml): khi đẩy tag dạng `vX.Y.Z`, chạy test, build web, publish WebAPI (kèm `wwwroot`) và tạo GitHub Release đính kèm file `KnowledgeVault-vX.Y.Z-win.zip`.

```bash
git tag v0.1.0
git push origin v0.1.0
```

Gói release chỉ chứa ứng dụng; cần tự cấu hình biến môi trường (`.env` hoặc biến hệ thống), SQL Server và Ollama trên máy chạy.

### Triển khai môi trường dev (Docker + SSH)

[`deploy-dev.yml`](.github/workflows/deploy-dev.yml) chạy sau khi CI trên `main` xanh: build image từ [`Dockerfile`](Dockerfile) (API + giao diện), đẩy lên GHCR (`ghcr.io/<owner>/ai-local`), SSH vào máy chủ dev rồi chạy [`docker-compose.yml`](docker-compose.yml) gồm API, SQL Server và Ollama (tự tải model).

Thiết lập một lần:

1. **Máy chủ dev:** cài Docker + Docker Compose, tạo thư mục triển khai (ví dụ `/opt/knowledgevault`) và file `.env` trong đó theo `.env.example` (cần `MSSQL_SA_PASSWORD`, `Auth__Jwt__Key`, `Cors__AllowedOrigins__0` là địa chỉ truy cập thật của web).
2. **GitHub, Settings > Secrets and variables > Actions:**
   - Secrets: `DEV_SSH_HOST`, `DEV_SSH_USER`, `DEV_SSH_KEY` (khoá riêng), tuỳ chọn `DEV_SSH_PORT`.
   - Variables: `DEV_DEPLOY_PATH` (thư mục ở bước 1), `DEV_URL` (địa chỉ web dev), và `DEV_DEPLOY_ENABLED=true` để bật workflow.
3. Đẩy commit vào `main`, hoặc chạy tay workflow **Deploy Dev**.

> Chưa có SSO/OIDC nên môi trường dev chạy `ASPNETCORE_ENVIRONMENT=Development` để dùng `POST /api/auth/dev-token`. Endpoint này cấp được token admin cho bất kỳ ai gọi tới, chỉ nên đặt máy chủ dev trong mạng nội bộ.

## Tài liệu

- [Docs/SRS.md](Docs/SRS.md): đặc tả yêu cầu (mã `FR-*`, `NFR-*`).
- [Docs/TIEN_DO.md](Docs/TIEN_DO.md): tiến độ theo từng yêu cầu.
