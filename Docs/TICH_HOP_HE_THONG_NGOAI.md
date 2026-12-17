# Tích hợp hệ thống ngoài vào Knowledge Vault

Mỗi hệ thống khách là một **tenant**: có tài liệu, nguồn nạp, phân quyền và nhật ký riêng, không thấy dữ liệu của tenant khác.
Hệ thống khách **đẩy** danh tính + quyền của người dùng sang Vault ở mỗi lần gọi; Vault không tự gọi ngược về hệ thống khách.

## 1. Cấp tenant (superadmin)

1. Đăng nhập bằng tài khoản `superadmin` → menu **Hệ thống khách** → **Tạo tenant** (mã chữ thường, ví dụ `erp-a`). Hoặc `POST /api/tenants { "code": "erp-a", "name": "ERP A" }`.
2. Cấp cho hệ thống khách một cặp `keyId` + `secret` và gắn với tenant bằng biến môi trường (xoay secret = đổi giá trị rồi khởi động lại):

```
Auth__SignedIdentity__Secrets__erp-a-key = <chuỗi bí mật dài, ngẫu nhiên>
Auth__SignedIdentity__KeyTenants__erp-a-key = <Id tenant>
```

`keyId` không khai báo trong `KeyTenants` sẽ rơi vào tenant mặc định (Id 1). Tenant do `keyId` đã ký quyết định; client không tự khai được tenant.
Khoá tenant (`PUT /api/tenants/{id}/active`) chặn ngay mọi truy cập của tenant đó.

## 2. Gọi API thay mặt người dùng (danh tính ký HMAC-SHA256)

Mỗi request kèm 5 header:

| Header | Ý nghĩa |
|---|---|
| `X-Api-Key` | `keyId` được cấp |
| `X-Timestamp` | Giây Unix hiện tại (lệch quá mức cho phép bị từ chối, chống phát lại) |
| `X-Identity-User` | Định danh người dùng bên hệ thống khách (không chứa khoảng trắng, dấu `:`) |
| `X-Identity-Principals` | Các principal của người đó, cách nhau dấu phẩy, ví dụ `group:ke-toan,department:hn` |
| `X-Signature` | `HMAC-SHA256(secret, "{timestamp}\n{user}\n{principals}")`, hex chữ thường |

**Principal** có dạng `loại:giá-trị`; loại do hệ thống khách tự đặt (`group`, `role`, `department`, `org-unit`…), chữ thường, bắt đầu bằng chữ cái.
Hệ thống khách tự đổi cây quyền của mình sang dạng này trước khi gửi. Hệ thống có sẵn cấu trúc cha–con (phòng ban, vai trò) có thể
**đẩy cây sang qua API** (mục 3b) thay vì gửi đủ mọi cấp cho từng người. Cây luôn do hệ thống khách làm chủ; Vault không có chỗ nhập tay.

Chữ ký sai/hết hạn/tenant bị khoá đều trả 401 với cùng một thông báo.

### C#

```csharp
using System.Security.Cryptography;
using System.Text;

static HttpRequestMessage Signed(HttpMethod method, string url, string keyId, string secret, string user, IEnumerable<string> principals)
{
    var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    var list = string.Join(",", principals);
    var sig = Convert.ToHexStringLower(HMACSHA256.HashData(
        Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{ts}\n{user}\n{list}")));

    var req = new HttpRequestMessage(method, url);
    req.Headers.Add("X-Api-Key", keyId);
    req.Headers.Add("X-Timestamp", ts.ToString());
    req.Headers.Add("X-Identity-User", user);
    req.Headers.Add("X-Identity-Principals", list);
    req.Headers.Add("X-Signature", sig);
    return req;
}
```

### Node.js

```js
import { createHmac } from 'node:crypto';

export function signedHeaders({ keyId, secret, user, principals }) {
  const ts = Math.floor(Date.now() / 1000);
  const list = principals.join(',');
  const signature = createHmac('sha256', secret).update(`${ts}\n${user}\n${list}`).digest('hex');
  return {
    'X-Api-Key': keyId,
    'X-Timestamp': String(ts),
    'X-Identity-User': user,
    'X-Identity-Principals': list,
    'X-Signature': signature,
  };
}
```

## 3. Nạp tài liệu và phân quyền xem

- Hệ thống ngoài đẩy tài liệu qua **connector loại Rest** trong tenant (**Nguồn nạp**): `POST /api/connectors/{connectorId}/documents` với `X-Api-Key` của connector (multipart: `file`, nhiều `acl` = principal được xem, tuỳ chọn `externalId` để cập nhật phiên bản); tài liệu mang tenant của connector. Chữ ký HMAC (mục 2) chỉ dùng để đọc: hỏi đáp, tìm kiếm, token widget.
- `POST /api/documents` (không qua connector) chỉ dành cho quản trị viên đăng nhập giao diện Vault; tài liệu vào connector Manual của tenant.
- Tài liệu chỉ xem được khi principal của người gọi (sau khi mở rộng theo cây phân quyền) khớp một `acl` của tài liệu. Không có `acl` = không ai xem.

### 3b. Đẩy cây phân quyền (tuỳ chọn)

Chỉ cần khi hệ thống khách chỉ gửi nhóm con trong `X-Identity-Principals` mà không tự gửi các nhóm cha. Dùng API key của connector Rest (cùng key nạp tài liệu), mỗi lần đẩy **thay toàn bộ cây** của tenant:

```
PUT /api/connectors/{connectorId}/principal-edges
X-Api-Key: <api key của connector>
{
  "edges": [ { "child": "dept:ke-toan", "parent": "dept:cong-ty" } ],
  "nodes": [ { "principal": "dept:ke-toan", "name": "Phòng Kế toán" } ]
}
```

`nodes` là tên hiển thị (tuỳ chọn): bỏ trường này thì giữ nguyên danh mục tên cũ, gửi danh sách (kể cả rỗng) thì thay toàn bộ.

**Quy tắc kế thừa quyền — có hai chiều:**
- Loại **`dept`** (phòng ban): quyền đi **xuống**. Thành viên phòng cha xem được tài liệu của mọi phòng con (tối đa 10 cấp); phòng con và phòng ngang cấp **không** thấy phòng cha hay nhau. `parent` là phòng quản lý, `child` là phòng trực thuộc.
- Các loại khác (`group:`, `role:`…): quyền đi **lên** — thành viên nhóm con có quyền của nhóm cha.

Cây có vòng hoặc principal tự làm cha chính nó bị từ chối. Nên gọi lại mỗi khi cơ cấu bên hệ thống khách đổi. Màn hình "Cây tài liệu" dựng theo các phòng `dept` và chỉ hiện nhánh người xem có quyền.

### 3c. Phiên bản, xoá tài liệu và thùng rác

**Phiên bản (không ghi đè).** Đẩy lại cùng `externalId` (hoặc tải tay cùng tên file, không phân biệt hoa thường) thì Vault giữ bản cũ và tạo phiên bản mới (v2, v3…). Cùng nội dung hệt bản hiện hành thì bỏ qua. Chỉ phiên bản mới nhất được dùng để hỏi đáp, tìm kiếm và hiện trong cây tài liệu.

**Xoá phải qua duyệt.** Không có API xoá thẳng, và các API duyệt/khôi phục/xoá hẳn dưới đây **không mở cho khoá HMAC hay API key connector**: chỉ dùng trên giao diện Vault hoặc bằng JWT quản trị/người duyệt (lấy qua cổng đổi token, mục 3d). Riêng connector được **đề nghị xoá** bằng `POST /api/connectors/{id}/trash-requests` (body `{externalId, reason}`); yêu cầu vẫn chờ người khác duyệt.

| Bước | API | Ai gọi |
|---|---|---|
| Yêu cầu xoá (kèm lý do) | `POST /api/documents/{id}/trash-request` | Quản trị viên |
| Duyệt / từ chối | `POST /api/documents/{id}/trash-approve` · `trash-reject` | Người duyệt: quản trị viên khác, hoặc principal `role:doc-approver`. **Không tự duyệt yêu cầu của mình** |
| Xem thùng rác | `GET /api/documents/trash` | Chỉ người duyệt |
| Khôi phục | `POST /api/documents/{id}/restore` | Người duyệt |

- Duyệt xoá thì **cả chuỗi phiên bản** vào thùng rác: biến khỏi hỏi đáp, tìm kiếm, cây tài liệu và widget (đoạn đã nạp vẫn được giữ để khôi phục).
- Quá **30 ngày** không khôi phục thì `TrashPurgeWorker` (chạy 6 giờ/lần) xoá vĩnh viễn.
- Khôi phục bị từ chối nếu đã có tài liệu cùng tên hiện hành; xử lý bản mới trước.
- Cần **ít nhất hai tài khoản** có quyền duyệt (người yêu cầu và người duyệt phải khác nhau).
- Mọi bước đều ghi vào **nhật ký truy cập** của Vault (không phải lịch sử chat): `document.trash-request`, `document.trash-approve`, `document.trash-reject`, `document.restore`. Tải tài liệu lên (kể cả ra phiên bản mới) ghi `document.upload`: người dùng là quản trị viên, hoặc `connector:{id}` khi đẩy qua API key. Tải lại đúng nội dung đã có thì không ghi. Việc tự xoá vĩnh viễn sau 30 ngày ghi `document.purge` với người dùng `system`, kèm tên các tài liệu đã xoá.
- Nguồn nạp kiểu quét (watch folder) tự nạp file không ghi `document.upload`; xem lịch sử các lần quét ở nút "Lịch sử chạy" của Nguồn nạp.

### 3d. Quản trị tenant bằng chữ ký HMAC (`POST /api/auth/admin-token`)

Để người của hệ thống khách tự vào giao diện Vault quản lý dữ liệu của **tenant mình** (tài liệu, thùng rác, phân quyền, nhật ký), máy chủ khách đổi chữ ký HMAC lấy JWT ngắn hạn. **Mặc định tắt.**

- Bật cho từng khoá: `Auth__SignedIdentity__AdminExchangeKeys__0={keyId}` (biến môi trường của Vault). Thời gian sống token: `Auth__SignedIdentity__AdminTokenMinutes` (mặc định 30, tối đa 240).
- Ký như mọi request HMAC (5 header), trong danh sách principal **phải cố ý ký kèm** `role:vault-admin` (quản trị tenant) hoặc `role:doc-approver` (chỉ duyệt xoá, không có quyền quản trị khác). Thiếu một trong hai: 403.
- Tenant do khoá quyết định; JWT cấp ra chỉ thấy dữ liệu của tenant đó. Không bao giờ có quyền superadmin hay quản lý tenant khác.
- Mỗi lần đổi token ghi `auth.admin-token` vào nhật ký truy cập.
- Chuyển người dùng tới `/login#token={token}` để giao diện Vault tự đăng nhập (dùng `#`, không dùng `?`).
- Để đề nghị xoá tài liệu đã đẩy lên, connector gọi `POST /api/connectors/{id}/trash-requests` (`{externalId, reason}`, header `X-Api-Key`). Chỉ tạo yêu cầu chờ duyệt, ghi `document.trash-request` với người dùng `connector:{id}`; người duyệt trong tenant quyết định.
- Khoá bị lộ thì kẻ nắm khoá tự ký được quyền quản trị tenant: chỉ bật cho khoá dùng ở máy chủ, và xoay khoá khi nghi ngờ.

### 3e. API quản lý tenant bằng HMAC (`/api/external/*`)

Để hệ thống khách tự dựng giao diện quản lý (không dùng giao diện Vault). **Mặc định tắt**; bật theo khoá bằng `Auth__SignedIdentity__TenantApiKeys__0={keyId}` (độc lập với `AdminExchangeKeys`). Khoá chưa bật: 403.

- Đọc: `GET /api/external/documents`, `/documents/tree`, `/documents/{id}`, `/documents/{id}/versions`, `/trash`, `/principal-edges`, `/audit`.
- Ghi: `POST /api/external/documents/{id}/reprocess`, `/trash-request` (`{reason}`), `/trash-approve`, `/trash-reject`, `/restore`.
- Duyệt/từ chối/khôi phục/xem thùng rác đòi chữ ký khai `role:doc-approver`; người đề nghị không tự duyệt được. **Không có xoá vĩnh viễn**.
- Tenant do khoá quyết định. Thao tác ghi nhật ký với người dùng đã khai và nội dung `api:{keyId}`.

## 4. Hỏi đáp / tìm kiếm

`POST /api/search`, `POST /api/ask`, `POST /api/ask/stream` với bộ header ký ở mục 2. Kết quả luôn giới hạn theo tenant và principal của người gọi.

## 5. Nhúng widget hỏi đáp vào trang của hệ thống khách

Khung chat gọn chạy trong `iframe`, nên CSS và JavaScript của hai bên không đụng nhau (không vỡ layout). Secret ký HMAC chỉ nằm ở **máy chủ** của hệ thống khách.

**Luồng:** trình duyệt người dùng → máy chủ khách (đã biết người dùng là ai) ký HMAC và gọi `POST /api/embed/token` → nhận token ngắn hạn (mặc định 10 phút, cấu hình `Auth__Embed__TokenMinutes`) → trả cho trang → widget dùng token để hỏi đáp.

**Bước 1 — đăng ký origin được nhúng** (superadmin): màn "Hệ thống khách" → "Nhúng widget", mỗi dòng một origin (`https://erp.congty.vn`; không đường dẫn, không `*`). Origin chưa đăng ký bị trình duyệt chặn nhúng (`Content-Security-Policy: frame-ancestors`). Mọi trang khác của Knowledge Vault luôn chặn nhúng.

**Bước 2 — máy chủ khách cấp token** (ví dụ Node.js; secret lấy từ biến môi trường, không đưa ra trình duyệt):

```js
import crypto from 'node:crypto';

app.get('/kv/token', requireLogin, async (req, res) => {
  const ts = Math.floor(Date.now() / 1000).toString();
  const user = req.user.username;                       // người dùng đang đăng nhập bên hệ thống khách
  const principals = req.user.groups.join(',');         // ví dụ "dept:ke-toan,role:nhan-vien"
  const sig = crypto.createHmac('sha256', process.env.KV_SECRET)
    .update(`${ts}\n${user}\n${principals}`).digest('hex');

  const r = await fetch('https://KV_HOST/api/embed/token', {
    method: 'POST',
    headers: { 'X-Api-Key': process.env.KV_KEY_ID, 'X-Timestamp': ts,
               'X-Identity-User': user, 'X-Identity-Principals': principals, 'X-Signature': sig },
  });
  res.status(r.status).json(await r.json());            // { token, expiresAt }
});
```

**Bước 3 — nhúng vào trang** (một dòng):

```html
<script src="https://KV_HOST/embed.js" data-tenant="ma-tenant" data-token-url="/kv/token"></script>
```

| Thuộc tính | Ý nghĩa |
|---|---|
| `data-tenant` | Mã tenant (bắt buộc), dùng để tra danh sách origin được nhúng |
| `data-token-url` | API trên máy chủ khách ở bước 2 (bắt buộc) |
| `data-mode` | `popup` (nút nổi góc phải dưới, mặc định) hoặc `inline` |
| `data-target` | Chỉ với `inline`: bộ chọn CSS của phần tử chứa khung chat; kích thước do phần tử đó quyết định |
| `data-primary`, `data-theme` | Màu chủ đạo (`#0a7d5a`) và `light`/`dark` |

Muốn tự nhúng không dùng script: `<iframe src="https://KV_HOST/embed?t=ma-tenant">`, rồi khi nhận `postMessage {type:'kv:ready'}` hoặc `{type:'kv:need-token'}` từ khung thì gửi lại `{type:'kv:token', token, expiresAt}` tới đúng origin của Knowledge Vault.

**Các ngăn của widget:** *Hỏi đáp*, *Cuộc trò chuyện* (mở lại, đổi tên, xoá các cuộc trò chuyện của chính người dùng) và *Tài liệu* (cây phòng ban chỉ gồm tài liệu người đó được xem, bấm để mở tệp). Tải lên, sửa, xoá tài liệu và phân quyền **không** có trong widget; hệ thống khách làm qua máy chủ của mình (mục 3).

**Lưu ý thuật ngữ:** *Cuộc trò chuyện* (lịch sử chat) là nội dung hỏi đáp của từng người, chỉ chính họ xem. *Nhật ký truy cập* (audit) là bản ghi của Vault về ai tìm, hỏi, mở tài liệu, duyệt xoá…; quản trị viên Vault xem trên giao diện Vault; hệ thống khách đọc nhật ký tenant mình qua `GET /api/external/audit` khi được bật (mục 3e). Không có trong widget.

**Giới hạn của token widget:** chỉ gọi `/api/ask`, `/api/search`, `/api/chats`, `/api/documents/tree` (cây tài liệu đã lọc theo quyền) và mở tệp tài liệu (`/api/documents/{id}/file`); mọi API khác (quản trị, nạp tài liệu, tenant…) trả 403, kể cả khi người dùng là quản trị viên bên hệ thống khách. Token không có quyền quản trị. Quyền xem tài liệu vẫn theo principal đã ký, cộng cây phòng ban.

## 6. Chưa có (giai đoạn sau)

- Nhận JWT của IdP ngoài (Keycloak, Azure AD…) và ánh xạ claim → principal theo tenant; hiện chỉ có chữ ký HMAC và JWT nội bộ.
- Cấu hình `keyId`/secret theo tenant lưu trong DB và giao diện xoay secret; hiện khai báo bằng biến môi trường.
