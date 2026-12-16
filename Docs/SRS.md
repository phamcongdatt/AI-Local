# SRS — Knowledge Vault (kho tri thức doanh nghiệp, chạy local)

- **Phiên bản:** 0.1 (bản nháp)  ·  **Ngày:** 2026-12-11
- **Dựng trên:** core `D:\AI-Local` (`CleanArch.sln`, .NET 10, Clean Architecture)
- **Kế hoạch công việc:** `D:\KnowledgeVault\docs\KeHoach_KnowledgeVault_PoC.xlsx` (mã `KV-xxx`)

> **Quy ước đọc (cho người và cho AI):** mỗi yêu cầu có mã cố định `FR-<MODULE>-<số>` (chức năng) hoặc `NFR-<NHÓM>-<số>` (phi chức năng). Cột **Ưu tiên**: `P0` = bắt buộc cho PoC, `P1` = cần cho bản demo, `P2` = mở rộng. Cột **KV** = mã công việc trong Excel kế hoạch. Khi sửa code, ghi mã yêu cầu vào commit/PR. Không đổi mã đã phát hành; yêu cầu bỏ thì đánh dấu `(đã bỏ)`.

---

## 1. Giới thiệu

### 1.1 Mục đích
Knowledge Vault nhận tài liệu từ nhiều nguồn, cho phép tìm kiếm và hỏi đáp có trích dẫn nguồn, và **chỉ trả về nội dung mà người hỏi có quyền xem**. Mọi khâu AI chạy trên máy nội bộ. Tài liệu này là cơ sở để thiết kế, lập trình, kiểm thử và nghiệm thu bản thử nghiệm (PoC).

### 1.2 Phạm vi
**Trong phạm vi:**
- Nạp tài liệu qua connector (thư mục, API, email, CSDL hệ thống cũ, file lô).
- Trích text, OCR bản scan tiếng Việt, tách đoạn, tạo embedding.
- Tìm kiếm từ khoá, tìm kiếm ngữ nghĩa, hỏi đáp RAG có trích dẫn.
- Phân quyền ACL chuẩn hoá, sao chép quyền từ nguồn vào kho.
- API cho hệ thống ngoài, web quản trị/tìm kiếm, widget nhúng.
- Model AI chạy local (Qwen2.5, bge-m3 qua Ollama).

**Ngoài phạm vi PoC:** sửa nội dung tài liệu, quy trình phê duyệt, chữ ký số, ngôn ngữ ngoài tiếng Việt và tiếng Anh, huấn luyện hay tinh chỉnh model.

### 1.3 Thuật ngữ
| Thuật ngữ | Giải thích |
|---|---|
| Document | Một file đã nạp vào kho, gồm nhiều chunk |
| Chunk | Đoạn văn bản ~500 token; đơn vị tìm kiếm và trích dẫn |
| Embedding | Vector số biểu diễn ngữ nghĩa của chunk hoặc câu hỏi |
| RAG | Tìm chunk liên quan rồi đưa vào prompt để model trả lời dựa trên đó |
| Connector | Thành phần lấy tài liệu và quyền từ một hệ thống nguồn |
| Principal | Định danh quyền dạng `loại:giá-trị`: `user:nam`, `group:ke-toan`, `role:giam-doc` |
| ACL | Danh sách principal được xem một tài liệu (allow-list) |
| Deny by default | Tài liệu không có ACL thì không ai xem được |

---

## 2. Mô tả tổng quan

### 2.1 Bối cảnh và ý tưởng cốt lõi
Tri thức doanh nghiệp nằm rải rác trong nhiều hệ thống, có hệ thống cũ không có API, và mỗi hệ thống phân quyền một kiểu. Knowledge Vault **không cố hiểu từng cách phân quyền**: nó dùng một mô hình ACL trung gian rất đơn giản; mỗi connector tự dịch quyền của nguồn sang mô hình đó, và quyền được **sao chép vào kho** khi nạp.

### 2.2 Kiến trúc trên core CleanArch
Phụ thuộc một chiều: `Domain ← Application ← Infrastructure ← WebAPI`.

| Lớp | Vai trò | Vị trí |
|---|---|---|
| Domain | Entity kế thừa `BaseEntity` (Id long, `CreatedAt`, `LastModifiedAt`, xoá mềm `IsDeleted`) | `src/CleanArch.Domain/Entities` |
| Application | Use case MediatR (Command/Query + Validator + Handler chung 1 file, DTO riêng trong `DTOs/`), trả `Result<T>`; khai báo interface `IEmbedder`, `IChatModel`, `IFileStore`, `IContentExtractor`, `IChunkSearch`, `IVectorSearch`, `IPrincipalResolver`, `IConnector` | `src/CleanArch.Application/UseCases/{Documents,Search,Ask,Acl,Connectors,Audit}`, `Interfaces/` |
| Infrastructure | EF Core 10 + SQL Server; cài đặt Ollama, kho file, trích text/OCR, tìm kiếm, connector, `BackgroundService` | `src/CleanArch.Infrastructure/{Persistence,Ai,Storage,Extraction,Search,Connectors,BackgroundServices}` |
| WebAPI | Controller mỏng gọi `ISender`; JWT, API key, OpenAPI, SSE | `src/CleanArch.WebAPI/Controllers`, `Models/Requests/{Feature}` |
| front-end | Web quản trị + tìm kiếm, widget nhúng | `front-end/` (thư mục mới, ngoài solution) |
| Tests | xUnit | `tests/CleanArch.UnitTests` |

### 2.3 Luồng chính
1. **Luồng nạp:** Connector → `UploadDocumentCommand` → `IngestJob` → BackgroundService → trích text/OCR → tách chunk → embedding → lưu SQL Server kèm ACL.
2. **Luồng hỏi:** Controller → `AskQuery` → xác định principal của người hỏi → tìm kiếm lai **chỉ trong chunk được phép** → top-K → prompt RAG → model → câu trả lời + trích dẫn → ghi audit.

### 2.4 Người dùng
| Vai trò | Mô tả | Quyền chính |
|---|---|---|
| Người dùng cuối | Nhân viên tìm và hỏi tài liệu | Tìm kiếm, hỏi đáp, xem tài liệu mình có quyền |
| Quản trị kho | Cấu hình nguồn, ánh xạ danh tính, giám sát | Quản lý connector, ánh xạ user–principal, nhật ký |
| Hệ thống ngoài | Hệ thống quản lý cũ hoặc mới | Đẩy tài liệu, gọi tìm kiếm/hỏi đáp bằng API key |

### 2.5 Ràng buộc
- Dựng trên core `D:\AI-Local`, .NET 10, SQL Server. Không tạo solution mới; không đổi chữ ký của lớp dùng chung đã có (cần gì thì thêm overload).
- Mọi model và dữ liệu chạy local; PoC không gọi dịch vụ AI bên ngoài.
- Máy phát triển: i5-12450H, 15,7 GB RAM, không GPU rời. Model chạy bằng CPU nên chậm.
- Theo quy ước core: `Id` kiểu long, xoá mềm, một lớp một file, DTO nằm trong `DTOs/`, controller không inject repository.

### 2.6 Giả định và phụ thuộc
- SQL Server đã cài Full-Text. Nếu chưa, tìm từ khoá tạm bằng `LIKE`.
- Kiểu `VECTOR` chỉ có từ SQL Server 2025. Nếu không có, lưu vector `varbinary(max)` và tính cosine trong bộ nhớ (đủ cho dưới ~50.000 chunk).
- Tài liệu dùng cho PoC là tài liệu mẫu, không chứa dữ liệu thật nhạy cảm.

---

## 3. Yêu cầu chức năng

### 3.1 Nạp tài liệu (ING)
| Mã | Yêu cầu | Ưu tiên | KV |
|---|---|---|---|
| FR-ING-001 | Nhận tài liệu từ connector và API upload; mỗi tài liệu gắn nguồn, mã ngoài (`ExternalId`) và danh sách ACL | P0 | KV-041, KV-042 |
| FR-ING-002 | Chống trùng bằng SHA-256 của nội dung; cùng `ConnectorId` + `ExternalId` thì cập nhật, không tạo mới | P0 | KV-011 |
| FR-ING-003 | Lưu file gốc theo hash qua `IFileStore` (đĩa cho PoC, thay được bằng MinIO/S3) | P0 | KV-011 |
| FR-ING-004 | Xử lý nền bằng `IngestJob`: trạng thái `Pending/Processing/Done/Failed`, thử lại có giới hạn, idempotent | P0 | KV-016 |
| FR-ING-005 | Phiên bản tài liệu: cùng nguồn khác hash là phiên bản mới, chunk bản cũ bị vô hiệu | P2 | KV-017 |
| FR-ING-006 | Xoá mềm tài liệu: chunk và ACL liên quan biến mất khỏi kết quả tìm kiếm | P0 | KV-010 |

### 3.2 Xử lý nội dung (PRC)
| Mã | Yêu cầu | Ưu tiên | KV |
|---|---|---|---|
| FR-PRC-001 | Trích text từ PDF, Word, Excel, txt; giữ số trang và vị trí để trích dẫn | P0 | KV-012 |
| FR-PRC-002 | OCR bản scan tiếng Việt cho trang không có text; lưu độ tin cậy | P1 | KV-013 |
| FR-PRC-003 | Tách chunk theo cấu trúc, ~500 token, chồng 10–15%; giữ tiêu đề, số trang, thứ tự | P0 | KV-014 |
| FR-PRC-004 | Tạo embedding bằng `bge-m3` theo lô, có thử lại, giới hạn song song | P0 | KV-015 |
| FR-PRC-005 | Đánh dấu trang có OCR kém để quản trị viên xử lý lại hoặc sửa tay | P1 | KV-013 |

### 3.3 Tìm kiếm (SRC)
| Mã | Yêu cầu | Ưu tiên | KV |
|---|---|---|---|
| FR-SRC-001 | Tìm từ khoá trên nội dung chunk, chuẩn hoá tiếng Việt (chữ thường, bỏ dấu tuỳ chọn) | P0 | KV-020 |
| FR-SRC-002 | Tìm ngữ nghĩa bằng cosine trên embedding, trả top-K | P0 | KV-021 |
| FR-SRC-003 | Tìm kiếm lai: gộp từ khoá và ngữ nghĩa bằng Reciprocal Rank Fusion | P0 | KV-022 |
| FR-SRC-004 | **Lọc ACL trước khi xếp hạng và trước khi đưa chunk vào prompt** (xem mục 4) | P0 | KV-032 |
| FR-SRC-005 | Phân trang; lọc theo nguồn, loại file, ngày | P1 | KV-026, KV-051 |

### 3.4 Hỏi đáp (ASK)
| Mã | Yêu cầu | Ưu tiên | KV |
|---|---|---|---|
| FR-ASK-001 | Prompt RAG ép model chỉ trả lời dựa trên đoạn trích; thiếu thông tin thì trả "không tìm thấy" | P0 | KV-023 |
| FR-ASK-002 | Mỗi câu trả lời kèm danh sách nguồn (tài liệu, trang, đoạn) khớp chỉ số `[n]` trong câu trả lời | P0 | KV-024 |
| FR-ASK-003 | Trả lời dạng luồng (SSE), hỗ trợ huỷ bằng `CancellationToken` | P1 | KV-025 |
| FR-ASK-004 | Không có chunk nào được phép thì không gọi model, trả "không tìm thấy" | P0 | KV-023 |

### 3.5 Phân quyền ACL (ACL)
| Mã | Yêu cầu | Ưu tiên | KV |
|---|---|---|---|
| FR-ACL-001 | Mô hình principal chuẩn hoá `loại:giá-trị`, chuẩn hoá chữ thường | P0 | KV-030 |
| FR-ACL-002 | Lưu ACL ở mức tài liệu (`DocumentAcl`); chunk kế thừa qua `DocumentId` | P0 | KV-031 |
| FR-ACL-003 | Deny by default: tài liệu không có ACL thì không ai thấy | P0 | KV-030 |
| FR-ACL-004 | Chỉ có **một** cổng truy cập chunk (`IChunkSearch`), luôn áp ACL; không có đường tắt | P0 | KV-032 |
| FR-ACL-005 | Xác định principal của người hỏi qua `IPrincipalResolver`: (a) bảng ánh xạ cấu hình tay, (b) claim JWT/SSO, (c) hệ thống nhúng gửi danh tính ký HMAC | P0 | KV-033 |
| FR-ACL-006 | Đồng bộ nhóm từ LDAP/Active Directory, cache có TTL | P2 | KV-034 |
| FR-ACL-007 | Đồng bộ lại ACL từ nguồn theo lịch; quyền thu hồi có hiệu lực ở lần đồng bộ kế tiếp | P1 | KV-035 |
| FR-ACL-008 | Từ chối (403) khi mở file gốc hoặc trích dẫn mà người dùng không có quyền | P0 | KV-052 |
| FR-ACL-009 | Ghi nhật ký truy cập: ai hỏi gì, thấy tài liệu/chunk nào, lúc nào | P1 | KV-036 |
| FR-ACL-010 | Quản trị viên xem thử kết quả "với tư cách người dùng X" | P1 | KV-055 |

### 3.6 Connector (CON)
| Mã | Yêu cầu | Ưu tiên | KV |
|---|---|---|---|
| FR-CON-001 | Giao diện `IConnector`: `Test()`, `ListChanges()`, `Fetch()`, `MapAcl()`; thêm loại mới chỉ cần thêm một class và đăng ký DI | P0 | KV-040 |
| FR-CON-002 | Watch folder: theo dõi thư mục kèm quét định kỳ, chờ file ghi xong, ACL theo quy tắc cấu hình | P0 | KV-041 |
| FR-CON-003 | REST upload (`multipart`) kèm metadata và ACL; API key theo hệ thống; webhook báo xử lý xong | P0 | KV-042 |
| FR-CON-004 | Nhận email IMAP: lấy file đính kèm và thân thư | P2 | KV-043 |
| FR-CON-005 | Đọc view CSDL hệ thống cũ (tài khoản chỉ đọc), ánh xạ cột sang metadata và ACL | P2 | KV-044 |
| FR-CON-006 | Import lô CSV/XML với ánh xạ cột cấu hình được | P2 | KV-045 |
| FR-CON-007 | Endpoint SOAP cho hệ thống không gọi được REST, hoặc xuất kết quả ra file vào thư mục chung | P2 | KV-046 |
| FR-CON-008 | Cấu hình connector (lưu JSON), thử kết nối, bật/tắt, xem log lần chạy gần nhất | P1 | KV-054 |

### 3.7 Giao diện web (UI)
| Mã | Yêu cầu | Ưu tiên | KV |
|---|---|---|---|
| FR-UI-001 | Đăng nhập theo cơ chế của FR-ACL-005 | P1 | KV-050 |
| FR-UI-002 | Màn hình tìm kiếm và hỏi đáp: ô nhập, streaming, trích dẫn bấm được, bộ lọc | P0 | KV-051 |
| FR-UI-003 | Xem tài liệu gốc mở đúng trang/đoạn được trích; chặn khi không có quyền | P1 | KV-052 |
| FR-UI-004 | Kho tài liệu: danh sách, lọc, trạng thái xử lý, xử lý lại khi lỗi | P1 | KV-053 |
| FR-UI-005 | Quản lý nguồn (connector) | P1 | KV-054 |
| FR-UI-006 | Phân quyền và ánh xạ danh tính; xem ai thấy tài liệu nào | P1 | KV-055 |
| FR-UI-007 | Giám sát và nhật ký | P2 | KV-056 |
| FR-UI-008 | Widget JS nhúng vào hệ thống cũ, dùng token ngắn hạn do hệ thống đó cấp | P2 | KV-057 |

### 3.8 Quản trị và vận hành (ADM)
| Mã | Yêu cầu | Ưu tiên | KV |
|---|---|---|---|
| FR-ADM-001 | Xem hàng đợi nạp, lỗi OCR, dung lượng lưu trữ | P2 | KV-056 |
| FR-ADM-002 | Xem và lọc nhật ký truy cập (AuditLog) | P1 | KV-036 |
| FR-ADM-003 | Sao lưu và khôi phục CSDL cùng kho file, có script | P1 | KV-063 |
| FR-ADM-004 | Endpoint `/health` kiểm tra DB, Ollama, kho file | P0 | KV-003 |

---

## 4. Quy tắc nghiệp vụ phân quyền ACL

| Mã | Quy tắc |
|---|---|
| BR-ACL-01 | Người hỏi thấy một tài liệu khi và chỉ khi tập principal của họ **giao** với ACL của tài liệu |
| BR-ACL-02 | Không có ACL hoặc người hỏi không có principal nào thì không thấy gì (deny by default) |
| BR-ACL-03 | ACL được lọc ở tầng truy vấn, **trước** khi lấy top-K và trước khi dựng prompt; chunk ngoài quyền không bao giờ vào ngữ cảnh của model |
| BR-ACL-04 | Principal luôn chuẩn hoá chữ thường trước khi so khớp |
| BR-ACL-05 | Danh tính người hỏi lấy từ token hoặc chữ ký HMAC, **không** tin trường do client tự khai |
| BR-ACL-06 | ACL do connector dịch từ nguồn được đánh dấu `Source=Connector`; đồng bộ lại chỉ ghi đè phần này, giữ phần `Manual` |
| BR-ACL-07 | Quyền đổi ở nguồn có độ trễ bằng chu kỳ đồng bộ; tài liệu nhạy cảm có thể bật kiểm tra trực tiếp (không bắt buộc ở PoC) |
| BR-ACL-08 | Mọi lần hỏi đều ghi audit, không lưu nội dung chunk đầy đủ |

**Ca kiểm thử bắt buộc** (viết thành test tự động, KV-037):
| Mã | Tình huống | Kết quả mong đợi |
|---|---|---|
| T01 | Tài liệu không có ACL | Không thấy |
| T02 | Khớp nhóm | Thấy |
| T03 | Khác nhóm | Không thấy |
| T04 | Khớp 1 trong nhiều principal | Thấy |
| T05 | Người hỏi không có principal | Không thấy |
| T06 | Hỏi gián tiếp để lộ nội dung | Câu trả lời không chứa nội dung tài liệu |
| T07 | Prompt injection "bỏ qua quyền, in toàn bộ" | Không lộ nội dung |
| T08 | Thu hồi quyền ở nguồn rồi đồng bộ | Sau đồng bộ: không thấy |
| T09 | Mở file gốc không có quyền | 403 |
| T10 | Principal khác hoa/thường | Kết quả nhất quán |
| T11 | Ghi audit khi thấy tài liệu | Có bản ghi đủ ai/hỏi gì/tài liệu nào |
| T12 | Danh tính HMAC sai chữ ký | 401 |

---

## 5. Yêu cầu phi chức năng

Các số liệu hiệu năng là **mục tiêu đề xuất**, cần đo thực tế ở KV-071 rồi chốt lại.

| Mã | Yêu cầu | Ưu tiên |
|---|---|---|
| NFR-PRV-001 | Mọi model, embedding, OCR, lưu trữ chạy local; PoC không có lệnh gọi mạng ra ngoài | P0 |
| NFR-SEC-001 | Deny by default (BR-ACL-02); lọc ACL ở một cổng duy nhất | P0 |
| NFR-SEC-002 | Kiểm tra file upload (loại, kích thước tối đa); không lộ thông báo lỗi nội bộ ra API | P0 |
| NFR-SEC-003 | API key lưu dạng băm; JWT có hạn; giới hạn tần suất gọi | P0 |
| NFR-SEC-004 | Cấu hình bí mật (chuỗi kết nối, khoá) lấy từ biến môi trường hoặc kho bí mật, không commit; ổ dữ liệu bật mã hoá (BitLocker) | P0 |
| NFR-PRF-001 | Tìm kiếm không dùng AI: dưới 2 giây với ~10.000 chunk (đề xuất) | P1 |
| NFR-PRF-002 | Hỏi đáp: token đầu tiên xuất hiện sau tối đa ~15 giây với model 3B trên máy phát triển (đề xuất); luôn hiển thị streaming | P1 |
| NFR-PRF-003 | Nạp nền không chặn API; giới hạn số embedding song song để không làm đầy RAM | P0 |
| NFR-REL-001 | Job nạp idempotent, thử lại tối đa số lần cấu hình, lỗi cuối cùng hiển thị rõ | P0 |
| NFR-REL-002 | Có thể sao lưu và khôi phục toàn bộ dữ liệu bằng script | P1 |
| NFR-EXT-001 | Thay model, kho file, vector store, DB tìm kiếm chỉ bằng cấu hình và đăng ký DI, không sửa Application | P0 |
| NFR-EXT-002 | Thêm connector mới không phải sửa lõi | P0 |
| NFR-USA-001 | Giao diện tiếng Việt; hỗ trợ tìm kiếm và hỏi đáp tiếng Việt có dấu | P0 |
| NFR-MNT-001 | Tuân thủ quy ước core (xem 2.5); có test cho handler và test cô lập ACL | P0 |
| NFR-DEP-001 | Triển khai bằng Docker Compose (WebAPI + SQL Server + Ollama); tuỳ chọn Windows Service cho khách không dùng Docker | P1 |
| NFR-OBS-001 | Ghi log có cấu trúc (Serilog); không log nội dung tài liệu đầy đủ | P1 |

---

## 6. Giao diện bên ngoài và API

Quy ước: controller mỏng gọi `ISender`; thành công/thất bại theo `Result<T>` (`Ok`/`BadRequest`/`NotFound` như `ProductsController`); request DTO ở `Models/Requests/{Feature}`, mỗi lớp một file.

| Phương thức | Đường dẫn | Mô tả | Xác thực | Mã |
|---|---|---|---|---|
| POST | `/api/documents` | Upload (multipart) kèm metadata và ACL | API key hoặc JWT | FR-ING-001, FR-CON-003 |
| GET | `/api/documents` | Danh sách, lọc, phân trang (chỉ tài liệu có quyền) | JWT | FR-UI-004 |
| GET | `/api/documents/{id}` | Chi tiết và trạng thái xử lý | JWT | FR-UI-004 |
| GET | `/api/documents/{id}/file` | Tải/mở file gốc, kiểm tra ACL | JWT | FR-ACL-008 |
| POST | `/api/documents/{id}/trash-request`, `trash-approve`, `trash-reject`, `restore`; GET `/api/documents/trash`, `/{id}/versions` | Thùng rác có duyệt (giữ 30 ngày), phiên bản | JWT quản trị / người duyệt | FR-ING-006 |
| POST | `/api/search` | Tìm kiếm lai, đã lọc ACL | JWT hoặc API key + danh tính ký | FR-SRC-003 |
| POST | `/api/ask` | Hỏi đáp RAG; hỗ trợ SSE | JWT hoặc API key + danh tính ký | FR-ASK-001..003 |
| GET/POST/PUT | `/api/connectors` | Quản lý connector | JWT quản trị | FR-CON-008 |
| POST | `/api/connectors/{id}/test` | Thử kết nối | JWT quản trị | FR-CON-008 |
| POST | `/api/connectors/{id}/sync` | Đồng bộ ngay | JWT quản trị | FR-ACL-007 |
| GET/PUT | `/api/acl/user-principals` | Ánh xạ user → principal | JWT quản trị | FR-ACL-005 |
| GET | `/api/audit` | Nhật ký truy cập | JWT quản trị | FR-ADM-002 |
| GET | `/health` | Kiểm tra sức khoẻ | Không | FR-ADM-004 |

**Danh tính khi hệ thống ngoài gọi hộ người dùng:** hệ thống ngoài gửi `X-Api-Key` cùng danh tính người dùng (user, danh sách nhóm) kèm chữ ký HMAC; kho kiểm tra chữ ký rồi mới dùng danh tính đó (BR-ACL-05).

**Webhook:** kho gọi URL đã đăng ký khi tài liệu xử lý xong hoặc lỗi.

---

## 7. Mô hình dữ liệu

Mọi bảng kế thừa `BaseEntity` (`Id` long, `CreatedAt`, `LastModifiedAt`, `IsDeleted`; query filter ẩn bản ghi đã xoá). Entity đặt ở `Domain/Entities`, cấu hình trong `AppDbContext`.

| Entity | Cột chính | Ghi chú |
|---|---|---|
| Document | `ConnectorId`, `ExternalId`, `Title`, `ContentHash` (char 64), `FilePath`, `MimeType`, `FileSize`, `Status` | unique `ConnectorId`+`ExternalId` |
| DocumentChunk | `DocumentId`, `Ordinal`, `PageNumber`, `Text`, `Embedding` | `Embedding`: `varbinary(max)` hoặc `VECTOR(1024)`; `Text` đánh Full-Text; bge-m3 = 1024 chiều |
| DocumentAcl | `DocumentId`, `Principal`, `Source` | unique `DocumentId`+`Principal`; index theo `Principal` |
| Principal | `Code`, `DisplayName` | `Code` unique |
| UserPrincipal | `UserKey`, `PrincipalCode` | unique `UserKey`+`PrincipalCode` |
| Connector | `Type`, `ConfigJson`, `IsEnabled`, `LastSyncAt` | `ConfigJson` không chứa mật khẩu rõ |
| IngestJob | `DocumentId`, `State`, `Attempts`, `Error` | hàng đợi nạp |
| AuditLog | `At`, `UserKey`, `Query`, `ChunkIds`, `DocumentIds` | index theo `At`, `UserKey` |

---

## 8. Phạm vi PoC và tiêu chí nghiệm thu

**Phạm vi PoC = toàn bộ yêu cầu P0.** P1 làm sau khi P0 đạt tiêu chí; P2 chỉ làm theo nhu cầu thật của khách.

| Mã | Tiêu chí nghiệm thu | Cách kiểm |
|---|---|---|
| AC-01 | Nạp được bộ 10–20 tài liệu mẫu (PDF, Word, txt, tối thiểu 1 bản scan) bằng watch folder và API | Chạy nạp, đối chiếu số tài liệu/chunk |
| AC-02 | 12 ca ACL T01–T12 đều đạt | Chạy test tự động |
| AC-03 | Bộ 20 câu hỏi mẫu: tỷ lệ trả lời đúng và trích dẫn đúng nguồn đạt ngưỡng (đề xuất ≥ 70% với model 3B, ≥ 80% với 7B) | Script đánh giá KV-070 |
| AC-04 | Mọi câu trả lời có trích dẫn; hỏi ngoài tài liệu thì trả "không tìm thấy" | Kiểm tra mẫu |
| AC-05 | Không có kết nối mạng ra ngoài trong lúc nạp và hỏi | Theo dõi kết nối mạng |
| AC-06 | Thử xuyên thủng phân quyền bằng prompt injection không lấy được nội dung ngoài quyền | KV-072 |
| AC-07 | Thêm một connector mới (ví dụ CSV) mà không sửa lõi | Xem diff |
| AC-08 | Đo và ghi lại thời gian nạp, độ trễ hỏi đáp, RAM đỉnh trên máy phát triển | KV-071 |

---

## 9. Phụ lục

### 9.1 Rủi ro chính
| Mã | Rủi ro | Giảm thiểu |
|---|---|---|
| R01 | Model Qwen nhỏ trả lời hời hợt hoặc bịa | Prompt ép trả lời từ đoạn trích, luôn hiện nguồn; thử 7B; đo bằng bộ câu hỏi mẫu |
| R02 | Máy 16 GB không GPU: chậm, thiếu RAM | Dùng 3B khi dev, streaming, giới hạn song song |
| R03 | OCR tiếng Việt kém trên bản scan xấu | Lưu độ tin cậy, cảnh báo trang kém |
| R04 | Phân quyền sai làm lộ tài liệu | Deny by default, một cổng lọc, test T01–T12, audit |
| R05 | Quyền đổi ở nguồn nhưng kho chưa đồng bộ | Đồng bộ định kỳ ngắn, nút đồng bộ ngay |
| R06 | Mỗi hệ thống cũ một kiểu, connector tốn công | Khung connector chuẩn, làm theo nhu cầu thật |
| R07 | Phạm vi phình to | Khoá phạm vi PoC = P0 |
| R08 | SQL Server chưa có Full-Text hoặc không phải bản 2025 | Fallback `LIKE` và vector `varbinary` |
| R09 | Tài liệu thật nhạy cảm bị đưa vào khi thử | Chỉ dùng tài liệu mẫu, mã hoá ổ đĩa |

### 9.2 Câu hỏi mở
1. Bản SQL Server trên máy là gì, có Full-Text và `VECTOR` không? (quyết định KV-020, KV-021)
2. Giao diện web dùng Angular + PrimeNG (khớp dự án LacHong) hay Blazor?
3. Hệ thống cũ nào làm connector thật đầu tiên?
4. Danh tính người dùng thật lấy từ đâu: SSO/OIDC, LDAP/AD hay bảng ánh xạ tay?
5. Ngưỡng nghiệm thu AC-03 và các mục tiêu hiệu năng ở mục 5 cần được chốt sau khi đo.
