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

- Đẩy tài liệu: `POST /api/documents` (multipart: `file`, nhiều `acl` = principal được xem, tuỳ chọn `externalId` để cập nhật phiên bản).
  Tài liệu vào connector Manual của **tenant của người gọi**.
- Hoặc tạo connector loại Rest trong tenant (**Nguồn nạp**) và dùng API key của connector; tài liệu mang tenant của connector.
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

## 4. Hỏi đáp / tìm kiếm

`POST /api/search`, `POST /api/ask`, `POST /api/ask/stream` với bộ header ký ở mục 2. Kết quả luôn giới hạn theo tenant và principal của người gọi.

## 5. Chưa có (giai đoạn sau)

- Nhận JWT của IdP ngoài (Keycloak, Azure AD…) và ánh xạ claim → principal theo tenant; hiện chỉ có chữ ký HMAC và JWT nội bộ.
- Cấu hình `keyId`/secret theo tenant lưu trong DB và giao diện xoay secret; hiện khai báo bằng biến môi trường.
