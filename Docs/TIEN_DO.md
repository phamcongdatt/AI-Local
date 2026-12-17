# Tiến độ — Knowledge Vault

Cập nhật: 16/12/2026 (lần 9). Đối chiếu theo mã yêu cầu trong [SRS.md](SRS.md).

**Quy ước trạng thái:** ✅ đã làm và có test · 🟡 làm một phần · ⬜ chưa làm.
"Đã làm" nghĩa là có code và test đơn vị đạt (357/357); **chưa nghiệm thu** theo mục 8 SRS (AC-01…AC-08) vì chưa chạy với tài liệu mẫu, model Ollama và SQL Server thật.

## Tổng quan

| Giai đoạn | Nội dung | Trạng thái |
|---|---|---|
| 1–3 | Nạp, xử lý nội dung, tìm kiếm, hỏi đáp, ACL, audit | ✅ code xong, chưa nghiệm thu |
| 4 | Connector: khung `IConnector`, watch folder, REST + API key + webhook | ✅ |
| 5 | API quản trị connector (FR-CON-008) | ✅ log lần chạy, sửa/xoá, audit; **cần áp dụng migration `AddConnectorRuns`** |
| 6 | Giao diện web Angular + WebAPI phục vụ bản build | 🟡 xong phần quản trị và làm lại giao diện; còn SSO/OIDC, nối build vào publish |
| 7 | Trợ lý biết giao tiếp xã giao (chào hỏi, hỏi về trợ lý) ngoài tra cứu tài liệu | 🟡 xem mục ASK; từ lần 6 **bỏ bước phân loại riêng**, model tự phân biệt trong cùng lần gọi; câu xã giao khi kho đã có tài liệu còn trả sai "không tìm thấy" |
| 8 | Giao diện chat kiểu ChatGPT, lưu phiên và lịch sử trên server (ngoài SRS) | ✅ code xong; **cần áp dụng migration `AddChatSessions`**, chưa chạy thử thật |
| 9 | Nhớ ngữ cảnh hội thoại trong phiên (viết lại câu hỏi nối tiếp) (ngoài SRS) | ✅ code xong, chưa chạy thử với Ollama; chưa có tóm tắt phiên dài, chưa nhớ giữa các phiên |
| 10 | Đa tenant: cách ly dữ liệu theo hệ thống khách, cây phân quyền (phòng cha thấy phòng con), cây tài liệu, màn quản lý tenant, cổng đẩy cây bằng connector (ngoài SRS) | ✅ đã deploy dev; xem `TICH_HOP_HE_THONG_NGOAI.md`. Chưa làm: JWT của IdP ngoài, secret theo tenant trong DB |
| 11 | Widget nhúng (iframe `/embed` + `embed.js` + `POST /api/embed/token`, token ngắn hạn giới hạn phạm vi, origin nhúng theo tenant; ngăn Lịch sử và Tài liệu trong widget; ngoài SRS, FR-UI-008) | ✅ code xong, **cần áp dụng migration `AddTenantEmbedOrigins`**; chưa thử với hệ thống khách thật |
| 12 | Tìm tài liệu liên quan bằng file (`POST /api/search/by-file`, ghi vào lịch sử chat, lọc lạc đề theo ngưỡng từ khoá), API tự kiểm tra `GET /api/integration/check`, script `check_integration.py`, tài liệu `HUONG_DAN_TICH_HOP_CHO_DOI_TAC.md` (ngoài SRS) | ✅ đã deploy dev, thử với tenant `timesheet` |
| 13 | Thùng rác có duyệt, phiên bản v2 theo tên file/`externalId`, ưu tiên tài liệu mới khi trùng nội dung (ngoài SRS) | ✅ code xong, 357/357 test đạt, **đã deploy dev (16/12) và migration `AddDocumentTrash` đã áp dụng**; **chưa thử luồng thật** (yêu cầu → duyệt bằng người thứ hai → khôi phục, quá 30 ngày, giao diện tab Thùng rác); commit `f42cbde`, chưa có pull request `master` → `main` |
| 14 | Đối tác tự quản lý tenant: cổng đổi chữ ký HMAC lấy JWT quản trị (`POST /api/auth/admin-token`, mặc định tắt theo `AdminExchangeKeys`, cần ký kèm `role:vault-admin` hoặc `role:doc-approver`), đăng nhập giao diện bằng `/login#token=`, connector đề nghị xoá (`POST /api/connectors/{id}/trash-requests`), thêm test cách ly tenant cho màn quản trị (ngoài SRS) | ✅ code xong, 386/386 test đạt; **chưa deploy, chưa thử HTTP thật** với chữ ký HMAC và chuyển hướng `/login#token=`; chưa bật cho khoá nào |
| 15 | API quản lý tenant bằng HMAC (`/api/external/*`: tài liệu, thùng rác, cây phân quyền, nhật ký; mặc định tắt theo `TenantApiKeys`; duyệt/khôi phục đòi `role:doc-approver`, không có xoá vĩnh viễn; nhật ký `api:{keyId}`); 8 test mới. Chưa deploy, chưa thử HMAC thật trên dev | Hoàn thành (code + test) |

## Chi tiết theo SRS

### Nạp tài liệu (ING)
| Mã | Trạng thái | Ghi chú |
|---|---|---|
| FR-ING-001 | ✅ | Upload admin, connector watch folder, REST bằng API key |
| FR-ING-002 | ✅ | Chống trùng SHA-256; cùng `ConnectorId`+`ExternalId` thì ra phiên bản mới |
| FR-ING-003 | ✅ | `IFileStore` + `LocalFileStore` lưu theo hash |
| FR-ING-004 | ✅ | `IngestJob`, `IngestWorker`, thử lại có giới hạn, phục hồi job kẹt |
| FR-ING-005 | ✅ | Phiên bản tài liệu, bản cũ `IsCurrent = false` |
| FR-ING-006 | ✅ | Không xoá thẳng: `POST /api/documents/{id}/trash-request` (quản trị, kèm lý do) → người có quyền duyệt (quản trị hoặc principal `role:doc-approver`, không tự duyệt yêu cầu của mình) gọi `trash-approve`/`trash-reject`. Duyệt thì cả chuỗi phiên bản vào thùng rác (cờ `IsDeleted`, giữ chunk), tự xoá vĩnh viễn sau 30 ngày bởi `TrashPurgeWorker` (6 giờ/lần) nếu không `POST /api/documents/{id}/restore`. `GET /api/documents/trash` chỉ người duyệt thấy. Audit `document.trash-*`, `document.restore`. Cần áp dụng migration `AddDocumentTrash` |

### Xử lý nội dung (PRC), Tìm kiếm (SRC), Hỏi đáp (ASK)
| Mã | Trạng thái | Ghi chú |
|---|---|---|
| FR-PRC-001…005 | ✅ | Extractor PDF/Word/Excel/txt/ảnh, OCR Tesseract, chunker, embedding có retry và giới hạn song song, cờ OCR kém |
| FR-SRC-001…004 | ✅ | Tìm lai bằng RRF, lọc ACL ở một cổng `IChunkSearch`. Từ khoá 2 ký tự vẫn được giữ nếu là số ("10") hoặc viết tắt in hoa ("IT"). **Còn hạn chế:** ứng viên từ khoá lấy 500 đoạn đầu theo `Id`, chưa theo độ liên quan (kho lớn có thể cắt mất đoạn đúng) |
| FR-SRC-005 | 🟡 | Phân trang, lọc nguồn/loại file, lọc theo ngày (giao diện chỉ áp dụng cho nút Tìm kiếm; API hỏi đáp chưa nhận tham số ngày) |
| FR-ASK-001…003 | ✅ | Prompt RAG, trích dẫn `[n]`, SSE. Mỗi nguồn kèm đoạn trích nguyên văn (tối đa 500 ký tự); chỉ trả nguồn thực sự được trích, model không trích số nào thì không có nguồn |
| FR-ASK-004 | 🟡 | **Đã đổi so với SRS:** câu xã giao nhận diện sẵn (danh sách) trả lời ngay, không tìm tài liệu. Câu khác: tìm lai trước; không có đoạn nào thì gọi model **một lần** với prompt gộp (xã giao / "không tìm thấy" / kiến thức chung, không kèm đoạn trích); có đoạn thì đi nhánh RAG, câu trả lời không có trích dẫn được coi là xã giao và không kèm nguồn. Đã bỏ lần gọi phân loại CHAT/DOCS. Cần cập nhật lại SRS cho khớp |
| (mới) trò chuyện | 🟡 | Model 3B trên CPU vẫn trả "không tìm thấy" cho câu xã giao ngoài danh sách khi kho đã có tài liệu (đo trên dev: 18 đoạn). Câu xã giao nhận diện sẵn 2,5–6 giây; câu qua RAG 16–45 giây. Đã thử `qwen2.5:7b`: đáp xã giao đúng hơn nhưng chậm 30–110 giây, thi thoảng lẫn tiếng Hàn, không dùng được với 8 GB RAM của WSL |
| (mới) nhớ ngữ cảnh | ✅ | 6 tin gần nhất của phiên (bỏ `[n]`, không chứa đoạn trích tài liệu) → viết lại câu nối tiếp thành câu độc lập trước khi tìm; lỗi thì dùng câu gốc. Giao diện hiện "Đã hiểu câu hỏi là…". **Từ lần 8:** chỉ viết lại câu có vẻ nối tiếp (bắt đầu bằng "còn", "vậy", "thế", "thì", "nó", "đó"… hoặc ≤ 3 từ), và bỏ kết quả nếu model trả lời giải thích thay vì in câu hỏi (xem "Vấn đề đã biết"). **Chưa có:** tóm tắt phiên dài, bộ nhớ giữa các phiên |

### Phiên trò chuyện (chat) — ngoài SRS
| Hạng mục | Trạng thái | Ghi chú |
|---|---|---|
| Lưu phiên và tin nhắn | ✅ | Bảng `ChatSessions`, `ChatMessages` (migration `AddChatSessions`, chỉ thêm bảng mới). Lưu cả khi bấm Dừng. Mỗi câu trả lời chỉ lưu nguồn được trích, đoạn trích cắt còn 300 ký tự |
| API | ✅ | `GET /api/chats`, `GET/PUT/DELETE /api/chats/{id}`; `POST /api/ask/stream` nhận `sessionId` tuỳ chọn, tự tạo phiên khi để trống (sự kiện SSE `session`) |
| Phân quyền | ✅ | Chỉ chủ phiên (`UserKey` từ `IPrincipalResolver`) xem, đổi tên, xoá được; người khác nhận 404. Xoá là xoá mềm |
| Chưa làm | ⬜ | Đổi tên/xoá đang dùng `prompt`/`confirm` của trình duyệt; chưa phân trang tin nhắn (tối đa 500) và danh sách phiên (tối đa 200); admin chưa xem được phiên người khác |

### Phân quyền (ACL)
| Mã | Trạng thái | Ghi chú |
|---|---|---|
| FR-ACL-001…005 | ✅ | Principal chuẩn hoá, deny by default, resolver (bảng ánh xạ tay, JWT, HMAC) |
| FR-ACL-006 | ⬜ | LDAP/AD (P2) |
| FR-ACL-007 | 🟡 | `SyncConnectorAclCommand` + watch folder đồng bộ ACL **khi file đổi**; đổi quy tắc ACL mà file không đổi thì chưa cập nhật |
| FR-ACL-008, 009 | ✅ | 403 khi mở file không quyền; `AuditLog` |
| FR-ACL-010 | ⬜ | Xem thử "với tư cách người dùng X" |

### Connector (CON)
| Mã | Trạng thái | Ghi chú |
|---|---|---|
| FR-CON-001 | ✅ | `IConnector`: `TestAsync`, `ListChangesAsync`, `FetchAsync`, `MapAcl` |
| FR-CON-002 | ✅ | Watch folder: quét định kỳ (30 giây), chờ file ghi xong, ACL theo quy tắc cấu hình. **Chưa dùng `FileSystemWatcher`** |
| FR-CON-003 | 🟡 | REST upload bằng API key, webhook mặc định tắt. Webhook gửi một lần, **không thử lại, không ký HMAC** |
| FR-CON-004…007 | ⬜ | IMAP, view CSDL, CSV/XML, SOAP (P2) |
| FR-CON-008 | ✅ | Tạo/sửa/xoá mềm/bật tắt/thử kết nối/quét ngay/cấp lại key; bảng `ConnectorRuns` + `GET /api/connectors/{id}/runs`; audit `connector.*`. Cần áp dụng migration |

### Giao diện web (UI) — `web/`, Angular 22 + PrimeNG
| Mã | Trạng thái | Ghi chú |
|---|---|---|
| FR-UI-001 | 🟡 | Chỉ đăng nhập dev-token (chỉ ở Development). SSO/OIDC chưa làm, chờ chốt câu hỏi mở số 4 |
| FR-UI-002 | ✅ | Giao diện chat kiểu ChatGPT: cột phiên bên trái (mới, đổi tên, xoá), hội thoại nối tiếp, tự cuộn, Enter gửi / Shift+Enter xuống dòng, nút Dừng; trích dẫn `[n]` bấm được kèm đoạn nguyên văn; bộ lọc thu gọn; "Tìm kiếm" vẫn trên cùng trang (kết quả không lưu); nhãn "trò chuyện", gợi ý khi thiếu quyền |
| FR-UI-003 | ✅ | Mở file gốc, PDF nhảy đúng trang, chặn khi không có quyền |
| FR-UI-004 | ✅ | Danh sách, lọc, trạng thái, chi tiết, nút Xử lý lại (khi lỗi) và Xoá |
| FR-UI-005 | ✅ | Quản lý nguồn: thêm, sửa, xoá, xem lịch sử chạy |
| FR-UI-006 | 🟡 | Ánh xạ người dùng → principal; chưa có màn "ai thấy tài liệu nào" |
| FR-UI-007 | 🟡 | Xem và lọc nhật ký; chưa có màn giám sát |
| FR-UI-008 | ⬜ | Widget nhúng (P2) |

**Giao diện (14/12/2026):** làm lại toàn bộ style: sidebar tối có icon, card/bảng/ô nhập/nút dùng chung trong `web/src/styles.scss`, trang đăng nhập mới, trang hỏi đáp có nhãn trích dẫn `[n]`. Đã **bỏ PrimeNG** (chỉ dùng cho nút và nhãn, và phát sinh nhãn đỏ "Invalid PrimeUI License"), thay bằng `.btn`, `.tag` tự viết; nếu dùng lại PrimeNG phải cấu hình license. Chưa chụp kiểm tra trang Phân quyền và Nhật ký.

**Giao diện chat (14/12/2026, lần 5):** viết lại `web/src/app/pages/ask/ask.ts` thành giao diện hội thoại có lịch sử; `ng build` thử vào thư mục tạm thành công nhưng **chưa build vào `wwwroot`** và chưa chụp kiểm tra bằng trình duyệt. `ng build` báo cảnh báo CSS của component `ask` vượt ngân sách 4 kB (4,29 kB).

Triển khai: `ng build` xuất vào `src/CleanArch.WebAPI/wwwroot`, WebAPI phục vụ trực tiếp. Chưa nối bước build vào `dotnet publish`.

### Quản trị và vận hành (ADM)
| Mã | Trạng thái | Ghi chú |
|---|---|---|
| FR-ADM-001 | ⬜ | Xem hàng đợi nạp, lỗi OCR, dung lượng |
| FR-ADM-002 | ✅ | Xem và lọc nhật ký (API + giao diện) |
| FR-ADM-003 | ⬜ | Script sao lưu/khôi phục |
| FR-ADM-004 | ✅ | `/health` kiểm tra DB và Ollama. Chưa kiểm tra kho file |

## Tiêu chí nghiệm thu (mục 8 SRS)

Chưa chạy bước nghiệm thu nào trên môi trường thật.

| Mã | Trạng thái | Ghi chú |
|---|---|---|
| AC-01 | ⬜ | Cần bộ 10–20 tài liệu mẫu (có bản scan) |
| AC-02 | 🟡 | Có test ACL tự động (`AclIsolationTests`); chưa đối chiếu đủ 12 ca T01–T12 |
| AC-03, 04 | ⬜ | Cần script đánh giá KV-070 và bộ 20 câu hỏi |
| AC-05 | 🟡 | Webhook mặc định tắt; chưa kiểm tra kết nối mạng thực tế |
| AC-06 | ⬜ | Thử prompt injection (KV-072) |
| AC-07 | 🟡 | Khung `IConnector` cho phép thêm connector không sửa lõi; chưa thêm connector CSV để chứng minh |
| AC-08 | ⬜ | Đo thời gian nạp, độ trễ hỏi đáp, RAM đỉnh (KV-071) |

## Môi trường dev (máy Windows, Docker Compose)
- Chạy `.\scripts\deploy-dev.ps1` (build image `kv-test:local`, `docker compose up -d`, chờ `/health`); `-NoBuild` chỉ khởi động lại. Giao diện web nằm sẵn trong image, phục vụ tại `http://localhost:8080` và `http://<IP LAN>:8080` (đã mở firewall cổng 8080).
- Cấu hình trong `.env` (không commit): `MSSQL_SA_PASSWORD`, `API_IMAGE`, `Ai__ChatModel` (đang đặt `qwen2.5:7b`; đã xoá `qwen2.5:3b` khỏi Ollama để tiết kiệm dung lượng).
- **Model chat đang dùng `qwen2.5:7b`** (Ollama chỉ giữ trong RAM 5 phút sau lần hỏi cuối rồi tự giải phóng; câu đầu sau lúc rảnh phải nạp lại khoảng 30–60 giây). Giá trị mặc định trong `docker-compose.yml`, `AiOptions.cs`, `.env.example`, `README.md` đã đổi sang `qwen2.5:7b` (15/12/2026) cho khớp môi trường dev; máy mới không có `.env` sẽ tải 7B (~4,7 GB). **Lỗi đã biết:** 7B thi thoảng chèn chữ Hán/Hàn/Nhật giữa câu tiếng Việt (đo 15/12: 1/3 câu thử, chèn "忽略" rồi sinh tiếp một lượt hội thoại tiếng Trung). Nguyên nhân nằm ở model sinh văn bản (Qwen đa ngôn ngữ), không phải OCR; `OllamaChatModel` hiện không đặt `temperature` hay tuỳ chọn nào. Chưa sửa.
- Cả 3 container có `restart: unless-stopped`; Docker Desktop **chưa bật** tự khởi động cùng Windows nên sau khi mở máy phải mở Docker Desktop bằng tay.
- Truy cập từ máy khác qua `http://<IP LAN>:8080`: máy dev trả 200 đầy đủ (đo lúc 15/12); một máy khác báo "không tìm thấy trang", chưa rõ nguyên nhân (nghi chặn mạng/client isolation, khác mạng con hoặc trình duyệt ép https), chờ thông báo lỗi chính xác.
- Môi trường production và workflow `deploy-prod.yml` **chưa làm**; `deploy-dev.yml` (SSH tới server) chưa chạy lần nào vì chưa có server và secrets `DEV_SSH_*`.

## Vấn đề đã biết khi chạy thử
- **Hỏi "1 + 1 bằng mấy" trong phiên có lịch sử bị trả "câu hỏi không liên quan đến đoạn trích" (đã sửa 15/12, chờ chạy thử lại trên dev):** bước viết lại câu hỏi để model 7B trả lời giải thích ("Câu hỏi mới không phù hợp với hội thoại…:"), `Parse` lấy nguyên dòng đó làm câu hỏi nên model RAG không hề thấy câu gốc. Đã sửa: `NeedsRewrite` bỏ qua câu đã đầy đủ ý, `Parse` loại đầu ra giải thích, thêm quy tắc 4b trong prompt RAG (câu kiến thức chung → từ chối lịch sự, không nói "không tìm thấy"). Heuristic từ nối tiếp có thể bỏ sót câu nối tiếp dài không bắt đầu bằng từ trong danh sách (`FollowUpStarters`).
- **7B lẫn chữ Hán/Hàn/Nhật (đã giảm, chưa đo lại):** đã đặt `temperature = 0.2` trong `OllamaChatModel` và đổi prompt thành "luôn trả lời hoàn toàn bằng tiếng Việt". Cần thử lại vài câu trên dev (ví dụ "Viết 3 câu giới thiệu về công ty phần mềm tại Việt Nam"); nếu còn lẫn thì thêm lọc ký tự CJK rồi gọi lại model một lần. Không liên quan OCR.
- **Trang trắng khi mở cổng 8080 (đã sửa):** route fallback `MapFallbackToFile` khớp trước nên `UseStaticFiles` bị bỏ qua, file `main-*.js` nhận về `index.html`. Fallback giờ loại đường dẫn có dấu chấm.
- **Lỗi 401 khi chạy WebAPI bằng profile `https`:** proxy của Angular gọi `http://localhost:5194`, bị `UseHttpsRedirection` chuyển 307 sang `https://localhost:7169`; trình duyệt bỏ header `Authorization` khi chuyển hướng khác origin nên mọi request có xác thực trả 401 (đăng nhập dev-token vẫn thành công). Cách tránh: chạy `dotnet run --launch-profile http`. **Đã sửa:** `Program.cs` chỉ bật `UseHttpsRedirection()` khi không phải Development.
- **Phục vụ bản build mới:** WebAPI đang chạy từ trước khi build có thể trả `index.html` thay cho file JS mới (trang trắng); tắt và chạy lại bằng `dotnet run --launch-profile http`.
- Build WebAPI bị khoá file nếu tiến trình WebAPI đang chạy; tắt trước khi `dotnet build`. (Cách tránh khi chỉ cần kiểm tra biên dịch: `dotnet build -c Release`.)
- **WebAPI tự áp dụng mọi migration chưa chạy khi khởi động** (`MigrateDatabaseAsync`), nên lần chạy tới sẽ tạo luôn `ChatSessions`, `ChatMessages` và `ConnectorRuns` nếu chưa có.
- **Chưa kiểm chứng ngoài test đơn vị:** câu "hi" không còn trích dẫn tài liệu, câu "Lương tháng 10 của phòng IT" trả lời được, viết lại câu nối tiếp bằng model 3B. Nếu câu lương vẫn "không tìm thấy", dùng nút Tìm kiếm để xem đoạn nào được trả về, rồi kiểm tra tài liệu lương đã nạp xong, đủ quyền và cách chia đoạn.

## Sự cố CI đã xử lý
- Commit `71f2a82` làm `AskQuery.cs` hỏng cú pháp (dòng 43–48) nên CI báo CS1002/CS1001; đã sửa ở commit `567637f`, build Release và 244/244 test đạt cục bộ (254/254 sau lần 8). Chưa xác nhận CI xanh trên GitHub. Nhánh `master` mới được push lên `origin/master` (15/12); remote chỉ có `main` nên chưa có pull request `master` → `main`.

## Tích hợp đối tác timesheet (dev, 16/12)
- Tenant `timesheet` (Id 3), connector Rest Id 10004; `GET /api/integration/check` bằng khoá connector trả ok, 104 tài liệu, không có vấn đề cấu hình. Origin widget đã đăng ký mới chỉ có `http://localhost:4200`.
- Cấu hình phía họ còn thiếu `Secret` (trống): lấy từ `Auth__SignedIdentity__Secrets__timesheet-key` trong `.env` của Vault (secret thử nghiệm, production phải sinh mới), gửi qua kênh riêng. `Host` đang là `localhost:8080`, chỉ đúng khi chạy cùng máy; máy khác dùng IP LAN hoặc tên miền.
- Cần origin thật của trang timesheet để thêm vào tenant. API key connector đã xuất hiện trong chat nên nên xoay lại.
- Quyết định đã chốt: giao diện widget do Vault quyết định; đối tác chỉ chỉnh `data-mode`, `data-target`, `data-primary`, `data-theme`.
- Giới hạn thùng rác: gộp trùng nội dung chỉ so khớp chữ chính xác (đoạn ≥ 40 ký tự); tài liệu cũ chưa có mã nguồn chưa gom thành phiên bản; người yêu cầu không tự duyệt nên cần ít nhất hai tài khoản.

## Việc kế tiếp (đề xuất)
1. Tắt WebAPI, chạy `ng build` vào `wwwroot`, chạy lại để áp dụng migration `AddConnectorRuns` và `AddChatSessions`; thử chat thật (hỏi, tải lại trang, đổi phiên, câu nối tiếp) và nghiệm thu AC-01 với bộ tài liệu mẫu (kho hiện có 16 tài liệu).
2. Nối `ng build` vào `dotnet publish`.
3. Chọn ứng viên từ khoá theo độ liên quan thay vì 500 đoạn đầu theo `Id`; hiệu chỉnh `MinSemanticScore`, `AskContextChunks` bằng bộ câu hỏi mẫu.
4. Bộ câu hỏi mẫu, script đánh giá, test prompt injection, đo hiệu năng (AC-03, 04, 06, 08).
5. SSO/OIDC thay dev-token, sau khi chốt câu hỏi mở số 4 (SRS mục 9.2).
6. Cập nhật SRS (FR-ASK-004, AC-04) cho khớp hành vi trò chuyện không phân loại riêng; thêm yêu cầu phiên chat vào SRS.
7. Sửa câu xã giao trả sai "không tìm thấy": khi nhánh RAG ra "không tìm thấy" hoặc không có trích dẫn, gọi thêm một lần prompt xã giao ngắn không kèm đoạn trích (đã đề xuất, chờ duyệt). Thử `qwen2.5:7b` trên dev: đáp xã giao đúng hơn nhưng 30–110 giây mỗi câu trong 8 GB RAM của WSL; cần quyết định giữ 7B hay thêm RAM/GPU.
8. Tóm tắt phiên dài, bộ nhớ giữa các phiên; cân nhắc model 7B hoặc GPU để giảm độ trễ và tăng chất lượng viết lại câu hỏi.
9. Thử luồng thùng rác/phiên bản trên dev bằng hai tài khoản, tạo pull request `master` → `main`, xoá dữ liệu thử trên dev (connector 3 "ERP gia lap", tenant Id 2, tài liệu/phiên chat thử của `timesheet`, secret mẫu `erpgl`).
