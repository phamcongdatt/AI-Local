# Hướng dẫn tích hợp Knowledge Vault dành cho hệ thống đối tác

Tài liệu này dành cho đội lập trình của **hệ thống đối tác** (ERP, CRM, cổng nội bộ…) muốn dùng Knowledge Vault để tra cứu tài liệu nội bộ bằng hỏi đáp.
Bạn không cần biết Knowledge Vault viết bằng gì; chỉ cần gọi HTTP và ký chữ ký HMAC-SHA256.

## 1. Tổng quan

Knowledge Vault dành cho hệ thống của bạn một **tenant** riêng: tài liệu, phân quyền và nhật ký tách biệt, không lẫn với đối tác khác.

Có ba cách dùng, có thể kết hợp:

| Nhu cầu | Cách làm | Mục |
|---|---|---|
| Đưa tài liệu của bạn vào Vault và quy định ai được xem | Máy chủ của bạn gọi API đẩy tài liệu bằng API key của connector | 4 |
| Cho người dùng hỏi đáp ngay trong giao diện của bạn | Nhúng widget (một dòng `<script>`) | 5 |
| Tự làm giao diện hỏi đáp riêng | Máy chủ của bạn gọi API hỏi đáp thay người dùng | 6 |
| Cập nhật phiên bản tài liệu, xoá tài liệu | Đẩy lại cùng `externalId` để ra phiên bản mới; xoá phải qua thùng rác có duyệt | 4d |

Nguyên tắc chung: **hệ thống của bạn là nơi biết người dùng là ai và thuộc nhóm nào**. Mỗi lần gọi, bạn gửi danh tính và các nhóm của người đó; Vault chỉ trả về tài liệu mà các nhóm đó được phép xem. Vault không gọi ngược về hệ thống của bạn.

## 2. Bên Knowledge Vault cấp cho bạn

Liên hệ quản trị viên Knowledge Vault để nhận:

| Thông tin | Ví dụ | Ghi chú |
|---|---|---|
| Địa chỉ Vault (`KV_HOST`) | `https://kv.congty.vn` | Dùng trong mọi ví dụ bên dưới |
| Mã tenant | `erp-a` | Chữ thường |
| `keyId` | `erp-a-key` | Gửi kèm mỗi request, không bí mật |
| `secret` | chuỗi dài ngẫu nhiên | **Bí mật.** Chỉ để trên máy chủ, không đưa vào trình duyệt, mã nguồn công khai hay ứng dụng di động |
| `ConnectorId` và API key của connector | số và chuỗi | **Bí mật.** Dùng để đẩy tài liệu và cây phòng ban (mục 4) |

Bạn cần gửi lại cho quản trị viên Vault: danh sách **origin** các trang sẽ nhúng widget (ví dụ `https://erp.congty.vn`), nếu dùng mục 5.

## 3. Xác thực: ký mỗi request bằng HMAC-SHA256

Mỗi request từ máy chủ của bạn kèm 5 header:

| Header | Giá trị |
|---|---|
| `X-Api-Key` | `keyId` được cấp |
| `X-Timestamp` | Số giây Unix hiện tại (UTC) |
| `X-Identity-User` | Định danh người dùng bên hệ thống của bạn (không chứa khoảng trắng và dấu `:`) |
| `X-Identity-Principals` | Các nhóm của người đó, cách nhau dấu phẩy, ví dụ `dept:ke-toan,role:nhan-vien` |
| `X-Signature` | `HMAC-SHA256(secret, "{timestamp}\n{user}\n{principals}")`, viết hex chữ thường |

Chuỗi cần ký gồm ba phần nối bằng ký tự xuống dòng `\n` (không có `\n` ở cuối), đúng y như giá trị gửi ở các header.

**Principal** có dạng `loại:giá-trị`, loại do bạn tự đặt, chữ thường và bắt đầu bằng chữ cái (`dept`, `group`, `role`…). Ví dụ `dept:ke-toan`. Chỉ cần thống nhất cách đặt tên giữa các lần gọi: principal gửi khi hỏi đáp phải khớp với principal dùng khi đẩy tài liệu.

Lưu ý:
- Đồng hồ máy chủ của bạn phải chính xác (đồng bộ NTP). Timestamp lệch quá nhiều bị từ chối để chống phát lại.
- Chữ ký sai, hết hạn, sửa nội dung header hoặc tenant bị khoá đều trả **401** với cùng một thông báo.
- Người dùng không có principal nào (`X-Identity-Principals` rỗng) sẽ không thấy tài liệu nào.

### Node.js

```js
import { createHmac } from 'node:crypto';

export function signedHeaders({ keyId, secret, user, principals }) {
  const ts = Math.floor(Date.now() / 1000);
  const list = principals.join(',');
  const signature = createHmac('sha256', secret)
    .update(`${ts}\n${user}\n${list}`).digest('hex');
  return {
    'X-Api-Key': keyId,
    'X-Timestamp': String(ts),
    'X-Identity-User': user,
    'X-Identity-Principals': list,
    'X-Signature': signature,
  };
}
```

### C#

```csharp
using System.Security.Cryptography;
using System.Text;

static void Sign(HttpRequestMessage req, string keyId, string secret, string user, IEnumerable<string> principals)
{
    var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    var list = string.Join(",", principals);
    var sig = Convert.ToHexStringLower(HMACSHA256.HashData(
        Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{ts}\n{user}\n{list}")));

    req.Headers.Add("X-Api-Key", keyId);
    req.Headers.Add("X-Timestamp", ts.ToString());
    req.Headers.Add("X-Identity-User", user);
    req.Headers.Add("X-Identity-Principals", list);
    req.Headers.Add("X-Signature", sig);
}
```

### Python

```python
import hmac, hashlib, time

def signed_headers(key_id, secret, user, principals):
    ts = str(int(time.time()))
    lst = ",".join(principals)
    sig = hmac.new(secret.encode(), f"{ts}\n{user}\n{lst}".encode(), hashlib.sha256).hexdigest()
    return {"X-Api-Key": key_id, "X-Timestamp": ts, "X-Identity-User": user,
            "X-Identity-Principals": lst, "X-Signature": sig}
```

### Thử nhanh bằng dòng lệnh

Gọi tìm kiếm để kiểm tra khoá và chữ ký đã đúng (bash, cần `openssl` và `curl`):

```bash
KV_HOST=https://kv.congty.vn
KEY_ID=erp-a-key
SECRET='...'                       # secret được cấp
USER=an.nguyen
PRINCIPALS='dept:ke-toan'
TS=$(date +%s)
SIG=$(printf '%s\n%s\n%s' "$TS" "$USER" "$PRINCIPALS" | openssl dgst -sha256 -hmac "$SECRET" -hex | sed 's/^.* //')

curl -sS -X POST "$KV_HOST/api/search" \
  -H "Content-Type: application/json" \
  -H "X-Api-Key: $KEY_ID" -H "X-Timestamp: $TS" \
  -H "X-Identity-User: $USER" -H "X-Identity-Principals: $PRINCIPALS" \
  -H "X-Signature: $SIG" \
  -d '{"query":"hướng dẫn kê khai thuế"}'
```

Nhận 200 là thông; nhận 401 thì xem lại secret, timestamp và chuỗi ký.

## 4. Đưa tài liệu vào Vault và quy định ai được xem

### 4a. Đẩy tài liệu (bằng connector Rest)

Đẩy tài liệu **không** dùng chữ ký HMAC của mục 3 (`POST /api/documents` chỉ dành cho quản trị viên Vault). Hệ thống của bạn dùng một **connector Rest** do quản trị viên Vault tạo trong tenant của bạn. Bạn nhận:

| Thông tin | Ý nghĩa |
|---|---|
| `ConnectorId` | Số định danh connector, nằm trong đường dẫn |
| `ConnectorApiKey` | API key của connector, gửi trong header `X-Api-Key`. **Bí mật**, chỉ hiện một lần khi tạo; mất thì nhờ quản trị viên cấp lại (key cũ mất hiệu lực) |

`POST {KV_HOST}/api/connectors/{ConnectorId}/documents`, kiểu `multipart/form-data`, chỉ cần header `X-Api-Key`:

| Trường | Ý nghĩa |
|---|---|
| `file` | Tệp tài liệu |
| `acl` | Principal được phép xem. **Có thể lặp nhiều lần**, mỗi lần một principal (ví dụ `dept:ke-toan`) |
| `externalId` | (tuỳ chọn) Mã tài liệu bên hệ thống của bạn. Gửi lại cùng `externalId` sẽ cập nhật phiên bản mới thay vì tạo bản trùng |

Quy tắc phân quyền: người dùng chỉ xem được tài liệu khi **có ít nhất một principal trùng với một `acl` của tài liệu** (sau khi mở rộng theo cây ở mục 4c). Tài liệu **không có `acl` thì không ai xem được**. Kết quả 202 nghĩa là Vault đã nhận và xử lý nền; 401 là sai `ConnectorId` hoặc `X-Api-Key`.

```bash
curl -sS -X POST "$KV_HOST/api/connectors/$CONNECTOR_ID/documents" \
  -H "X-Api-Key: $CONNECTOR_API_KEY" \
  -F "file=@huong-dan-ke-khai-thue.pdf" \
  -F "acl=dept:ke-toan" -F "acl=dept:giam-doc" \
  -F "externalId=DOC-1001"
```

Cùng `ConnectorId` và `ConnectorApiKey` dùng cho mục 4c (đẩy cây). Chỉ máy chủ của bạn được giữ key này.

### 4b. Khi nào cần connector

Mọi việc **ghi** vào Vault từ hệ thống ngoài (đẩy tài liệu, đẩy cây phòng ban) đều qua connector. Chữ ký HMAC ở mục 3 chỉ dùng cho **đọc**: hỏi đáp, tìm kiếm, cấp token widget.

### 4c. Đẩy cây phòng ban/nhóm (tuỳ chọn)

Chỉ cần khi hệ thống của bạn gửi nhóm **con** trong `X-Identity-Principals` mà không gửi kèm các nhóm cha. Dùng `X-Api-Key` của connector (mục 4a); mỗi lần gọi **thay toàn bộ** cây của tenant:

```
PUT {KV_HOST}/api/connectors/{connectorId}/principal-edges
X-Api-Key: <API key của connector>
Content-Type: application/json

{
  "edges": [
    { "child": "dept:ke-toan", "parent": "dept:cong-ty" },
    { "child": "dept:ke-toan-thue", "parent": "dept:ke-toan" }
  ],
  "nodes": [
    { "principal": "dept:ke-toan", "name": "Phòng Kế toán" }
  ]
}
```

- `nodes` (tên hiển thị) là tuỳ chọn. Bỏ trường này thì giữ nguyên danh mục tên cũ; gửi danh sách (kể cả rỗng) thì thay toàn bộ.
- Cây có vòng hoặc principal tự làm cha chính nó bị từ chối.
- Gọi lại mỗi khi cơ cấu tổ chức bên bạn thay đổi.

**Quy tắc kế thừa quyền (hai chiều khác nhau):**

| Loại principal | Hướng | Ví dụ |
|---|---|---|
| `dept` (phòng ban) | Quyền đi **xuống**: thành viên phòng cha xem được tài liệu của mọi phòng con (tối đa 10 cấp). Phòng con và phòng ngang cấp **không** thấy phòng cha hay nhau | Thành viên `dept:cong-ty` xem được tài liệu của `dept:ke-toan` |
| Loại khác (`group`, `role`…) | Quyền đi **lên**: thành viên nhóm con có quyền của nhóm cha | Thành viên `group:ke-toan-thue` có quyền của `group:ke-toan` |

`parent` là phòng quản lý, `child` là phòng trực thuộc.

### 4d. Phiên bản tài liệu và xoá tài liệu

**Phiên bản (không ghi đè).** Tải lên tài liệu cùng mã nguồn thì Vault **giữ bản cũ và tạo phiên bản mới** (v2, v3…), không bao giờ ghi đè:

- Đẩy qua connector: cùng `externalId` (mục 4a) thành phiên bản mới. Cùng nội dung hệt bản hiện hành thì Vault bỏ qua, không tạo thêm.
- Tải tay trên giao diện Vault: cùng **tên file** (không phân biệt hoa thường) thì thành phiên bản mới.
- Chỉ phiên bản mới nhất được dùng để hỏi đáp, tìm kiếm và hiện trong cây tài liệu. Quản trị viên Vault xem được danh sách phiên bản và mở file bản cũ ở tab "Quản lý".
- **Ưu tiên bản mới:** nếu hai tài liệu khác nhau có đoạn nội dung giống hệt nhau, kết quả hỏi đáp, tìm kiếm và tìm bằng file chỉ lấy đoạn của tài liệu mới hơn.

**Xoá tài liệu: không có xoá thẳng.** API xoá trực tiếp đã bị bỏ, và connector **không** có quyền xoá. Quy trình:

1. Quản trị viên tenant bấm "Yêu cầu xoá" kèm lý do. Trong lúc chờ, tài liệu vẫn dùng bình thường.
2. Người duyệt (quản trị viên khác, hoặc người có principal `role:doc-approver`) duyệt hoặc từ chối. Người gửi yêu cầu không tự duyệt được, chỉ rút lại được.
3. Khi duyệt, cả chuỗi phiên bản vào **thùng rác**: biến khỏi hỏi đáp, tìm kiếm và cây tài liệu. Chỉ người duyệt thấy thùng rác và bấm "Khôi phục".
4. Quá **30 ngày** không khôi phục thì tự xoá vĩnh viễn (cả nội dung đã nạp và file gốc).

Khôi phục bị từ chối nếu trong lúc đó đã có tài liệu cùng tên hiện hành; xử lý bản mới trước. Nếu bạn cần xoá một tài liệu đã đẩy lên, hãy **đề nghị xoá bằng API key connector** (`POST /api/connectors/{ConnectorId}/trash-requests`, body `{"externalId": "...", "reason": "..."}`, trả 202; 404 nếu không có tài liệu hiện hành với `externalId` đó; 400 nếu đã có yêu cầu chờ duyệt). Đây chỉ là **yêu cầu**: connector không tự xoá được, người duyệt trong tenant của bạn duyệt trên giao diện Vault (xem mục 6a). Mọi bước (yêu cầu, duyệt, từ chối, khôi phục, tự xoá sau 30 ngày) và mỗi lần bạn đẩy tài liệu hoặc phiên bản mới lên đều được ghi vào nhật ký truy cập của Vault (không phải lịch sử chat).

## 5. Nhúng widget hỏi đáp vào trang của bạn

Khung chat gọn chạy trong `iframe` nên CSS/JavaScript của hai bên không đụng nhau, không làm vỡ giao diện của bạn. Secret chỉ nằm ở máy chủ của bạn; trình duyệt người dùng chỉ nhận **token ngắn hạn** (mặc định 10 phút).

```
Trình duyệt ──(1) xin token──▶ Máy chủ của bạn ──(2) ký HMAC, POST /api/embed/token──▶ Knowledge Vault
Trình duyệt ◀──(4) token────── Máy chủ của bạn ◀──(3) { token, expiresAt } ──────────── Knowledge Vault
Trình duyệt: iframe widget dùng token để hỏi đáp trực tiếp với Knowledge Vault
```

### Bước 1. Đăng ký origin

Gửi cho quản trị viên Vault danh sách origin các trang sẽ nhúng widget, ví dụ `https://erp.congty.vn`.
Mỗi origin gồm `https://` + tên miền (+ cổng nếu khác mặc định); **không** có đường dẫn, không dùng `*`. Trang ở origin chưa đăng ký sẽ không hiện widget (trình duyệt chặn nhúng).

### Bước 2. Làm API cấp token trên máy chủ của bạn

API này chỉ trả token cho người dùng **đang đăng nhập** ở hệ thống của bạn, và lấy username, nhóm từ phiên đăng nhập (không lấy từ dữ liệu trình duyệt gửi lên).

```js
import crypto from 'node:crypto';

app.get('/kv/token', requireLogin, async (req, res) => {
  const ts = Math.floor(Date.now() / 1000).toString();
  const user = req.user.username;
  const principals = req.user.groups.join(',');          // ví dụ "dept:ke-toan,role:nhan-vien"
  const sig = crypto.createHmac('sha256', process.env.KV_SECRET)
    .update(`${ts}\n${user}\n${principals}`).digest('hex');

  const r = await fetch(`${process.env.KV_HOST}/api/embed/token`, {
    method: 'POST',
    headers: {
      'X-Api-Key': process.env.KV_KEY_ID,
      'X-Timestamp': ts,
      'X-Identity-User': user,
      'X-Identity-Principals': principals,
      'X-Signature': sig,
    },
  });
  res.status(r.status).json(await r.json());              // { token, expiresAt }
});
```

### Bước 3. Dán script vào trang

```html
<script src="https://KV_HOST/embed.js"
        data-tenant="erp-a"
        data-token-url="/kv/token"></script>
```

| Thuộc tính | Ý nghĩa |
|---|---|
| `data-tenant` | Mã tenant (bắt buộc) |
| `data-token-url` | Địa chỉ API cấp token ở bước 2 (bắt buộc) |
| `data-mode` | `popup`: nút nổi góc phải dưới (mặc định) hoặc `inline`: nhúng vào một vùng của trang |
| `data-target` | Chỉ với `inline`: bộ chọn CSS của phần tử chứa khung chat. Kích thước do phần tử đó quyết định |
| `data-primary` | Màu chủ đạo, ví dụ `#0a7d5a` |
| `data-theme` | `light` hoặc `dark` |

Ví dụ nhúng vào một vùng của trang:

```html
<div id="kv-chat" style="height: 560px"></div>
<script src="https://KV_HOST/embed.js"
        data-tenant="erp-a" data-token-url="/kv/token"
        data-mode="inline" data-target="#kv-chat"
        data-primary="#0a7d5a"></script>
```

`embed.js` phải được tải từ chính địa chỉ Vault (`KV_HOST`), không sao chép sang máy chủ của bạn.

### Tự nhúng bằng iframe (không dùng script)

```html
<iframe src="https://KV_HOST/embed?t=erp-a" style="border:0;width:100%;height:560px"></iframe>
```

Khung gửi lên trang cha thông điệp `postMessage` `{ type: 'kv:ready' }` khi sẵn sàng và `{ type: 'kv:need-token' }` khi cần token mới. Trang cha trả lời bằng
`iframe.contentWindow.postMessage({ type: 'kv:token', token, expiresAt }, 'https://KV_HOST')`, luôn chỉ rõ origin đích là Vault (không dùng `'*'`).
Token sắp hết hạn thì khung tự xin lại.

### Giới hạn của token widget

- Widget có ba ngăn: **Hỏi đáp**, **Cuộc trò chuyện** (mở lại, đổi tên, xoá các cuộc trò chuyện của chính người dùng) và **Tài liệu** (cây phòng ban chỉ gồm tài liệu người đó được xem, bấm để mở tệp). Không có tải lên, sửa, xoá tài liệu hay phân quyền trong widget; những việc đó làm từ máy chủ của bạn (mục 4).
- Chỉ gọi được hỏi đáp, tìm kiếm, lịch sử chat, cây tài liệu (`GET /api/documents/tree`) và mở tệp tài liệu. Mọi API khác (quản trị, nạp tài liệu, tenant…) trả **403**, kể cả khi người dùng là quản trị viên bên hệ thống của bạn.
- Không có quyền quản trị.
- Quyền xem tài liệu vẫn theo principal bạn đã ký và cây phòng ban.
- Hết hạn sau vài phút: widget tự xin token mới qua API ở bước 2, nên người dùng đăng xuất bên hệ thống của bạn thì tối đa vài phút sau widget cũng hết dùng được.

## 6. Tự làm giao diện hỏi đáp (gọi API từ máy chủ)

Tất cả dùng 5 header ở mục 3 và kiểu `application/json`:

| API | Mục đích |
|---|---|
| `POST /api/search` | Tìm đoạn tài liệu liên quan, không sinh câu trả lời. Body: `{"query": "...", "page": 1, "pageSize": 10}` |
| `POST /api/ask` | Hỏi và nhận câu trả lời kèm nguồn trích dẫn. Body: `{"question": "..."}` |
| `POST /api/ask/stream` | Như trên nhưng nhận câu trả lời dần dần (Server-Sent Events) |
| `POST /api/search/by-file` | Tìm tài liệu liên quan bằng file đính kèm (xem bên dưới) |
| `GET /api/documents/tree` | Cây phòng ban/nhóm chỉ gồm tài liệu người đó được xem |
| `GET /api/documents/{id}/file` | Mở/tải file tài liệu (chỉ khi người đó có quyền xem; luôn là phiên bản hiện hành) |
| `GET /api/chats`, `GET /api/chats/{id}` | Danh sách và nội dung cuộc trò chuyện của chính người dùng |
| `PUT /api/chats/{id}`, `DELETE /api/chats/{id}` | Đổi tên, xoá cuộc trò chuyện của chính người dùng |
| `GET /api/integration/check` | Tự kiểm tra kết nối (mục 7a) |

Các cuộc trò chuyện (lịch sử chat) lưu ở Vault theo từng `X-Identity-User`, nên hãy gửi **cùng một định danh ổn định** cho mỗi người (không đổi giữa các lần gọi) thì họ mới thấy lại các cuộc trò chuyện của mình. Hỏi tiếp trong cùng cuộc trò chuyện bằng cách gửi kèm `sessionId`.

> **Lưu ý thuật ngữ — hai thứ khác nhau.**
> - **Cuộc trò chuyện** (lịch sử chat): nội dung hỏi và đáp của từng người, chỉ chính họ xem được, qua `/api/chats` hoặc ngăn "Cuộc trò chuyện" của widget.
> - **Nhật ký truy cập** (audit): bản ghi của Vault về ai đã tìm, hỏi, mở tài liệu, duyệt xoá… Quản trị viên Vault xem trên giao diện Vault; máy chủ của bạn đọc được nhật ký của tenant mình qua `GET /api/external/audit` (mục 6b) nếu được bật. Không hiện trong widget.

Các API quản trị (`POST /api/documents`, thùng rác, phiên bản, phân quyền, nhật ký, tenant) **không** mở mặc định cho khoá HMAC hay khoá connector; dùng bằng JWT quản trị trên giao diện Vault, hoặc bằng chữ ký HMAC qua `/api/external/*` khi được bật (mục 6b). Khoá connector chỉ đẩy tài liệu, đẩy cây phân quyền và **đề nghị** xoá (mục 4).

### 6a. Tự quản lý dữ liệu của tenant mình trên giao diện Vault

Quản trị viên bên bạn không cần nhờ quản trị viên Vault: máy chủ của bạn đổi chữ ký HMAC lấy JWT ngắn hạn rồi chuyển người dùng sang giao diện Vault. Tính năng **mặc định tắt**; nhờ quản trị viên Vault bật cho `keyId` của bạn (`AdminExchangeKeys`).

1. Máy chủ của bạn gọi `POST /api/auth/admin-token`, ký như mọi request HMAC (5 header). Trong danh sách principal **phải cố ý ký kèm** `role:vault-admin` (quản trị tenant) hoặc `role:doc-approver` (chỉ duyệt xoá). Thiếu: 403.
2. Nhận `{ token, expiresAt, ... }` (hết hạn sau khoảng 30 phút). JWT chỉ thấy dữ liệu của **tenant của khoá**, không bao giờ có quyền quản lý tenant khác.
3. Chuyển trình duyệt người dùng tới `https://{host-vault}/login#token={token}`. Giao diện tự đăng nhập, xoá token khỏi thanh địa chỉ và mở trang Tài liệu. Dùng phần `#` (không phải `?`) để token không đi vào log máy chủ.
4. Quản trị tenant dùng được tab Quản lý, Thùng rác, Phân quyền, Nguồn nạp, Nhật ký truy cập của **tenant mình**. Người chỉ có `role:doc-approver` chỉ vào được thùng rác để duyệt hoặc khôi phục.

Mỗi lần đổi token được ghi `auth.admin-token` vào nhật ký truy cập. Khoá HMAC bị lộ thì kẻ có khoá tự ký được quyền quản trị tenant: chỉ bật cho khoá dùng ở máy chủ và xoay khoá khi nghi ngờ.

Kết quả luôn giới hạn theo tenant của bạn và principal của người dùng được ký. Không gọi trực tiếp từ trình duyệt bằng secret; hãy gọi qua máy chủ của bạn, hoặc dùng widget (mục 5).

### 6b. Tự dựng giao diện quản lý trong hệ thống của bạn (`/api/external/*`)

Nếu bạn muốn quản lý ngay trong giao diện của mình, máy chủ của bạn gọi các API dưới đây, ký HMAC như mục 3. **Mặc định tắt**; nhờ quản trị viên Vault bật cho `keyId` của bạn (`Auth__SignedIdentity__TenantApiKeys__0`). Khoá không được bật nhận 403 `Khoá này không được dùng API quản lý tenant.`. Mọi kết quả chỉ thuộc **tenant của khoá**.

| Việc | API |
|---|---|
| Danh sách tài liệu (lọc `status`, `connectorId`, `title`, phân trang) | `GET /api/external/documents` |
| Cây tài liệu đầy đủ của tenant | `GET /api/external/documents/tree` |
| Chi tiết và các phiên bản | `GET /api/external/documents/{id}`, `GET /api/external/documents/{id}/versions` |
| Xử lý lại tài liệu lỗi | `POST /api/external/documents/{id}/reprocess` |
| Đề nghị xoá (body `{"reason":"..."}`) | `POST /api/external/documents/{id}/trash-request` |
| Duyệt / từ chối yêu cầu xoá | `POST /api/external/documents/{id}/trash-approve`, `.../trash-reject` |
| Xem thùng rác và yêu cầu chờ duyệt | `GET /api/external/trash` |
| Khôi phục từ thùng rác | `POST /api/external/documents/{id}/restore` |
| Xem cây phân quyền | `GET /api/external/principal-edges` (ghi cây vẫn qua connector, mục 4c) |
| Nhật ký truy cập (lọc `userKey`, `action`, `from`, `to`, phân trang) | `GET /api/external/audit` |

Quy tắc an toàn:
- Duyệt, từ chối, xem thùng rác và khôi phục **chỉ thành công khi chữ ký khai principal `role:doc-approver`**; người đề nghị không tự duyệt được yêu cầu của chính mình. Người dùng không có quyền nhận 403.
- **Không có xoá vĩnh viễn** qua API này: tài liệu trong thùng rác tự xoá hẳn sau 30 ngày, hoặc quản trị viên Vault xoá trên giao diện.
- `X-Identity-User` bạn khai được ghi vào nhật ký truy cập, kèm nguồn `api:{keyId}`, nên hãy khai đúng người thao tác.
- Khoá lộ thì kẻ có khoá xem được nhật ký và duyệt/khôi phục thùng rác của tenant bạn: chỉ bật cho khoá ở máy chủ và xoay khoá khi nghi ngờ.

### Tìm tài liệu liên quan bằng file

Người dùng bấm 📎 trong widget để gửi một file (PDF, Word `.docx`, Excel `.xlsx`, `.txt`; tối đa 10 MB). Vault đọc file trong bộ nhớ, lấy từ khoá chính rồi trả về các tài liệu liên quan **chỉ trong phạm vi người đó có quyền xem**. File không được lưu vào kho, nhưng lượt tìm (tên file, câu hỏi kèm theo và danh sách tài liệu liên quan) được ghi vào cuộc trò chuyện của người dùng như một lượt hỏi đáp, nên mở lại cuộc trò chuyện vẫn thấy. Từ máy chủ của bạn có thể gọi `POST /api/search/by-file` (multipart: `file`, `question` và `sessionId` tuỳ chọn; có `sessionId` thì ghi nối vào cuộc trò chuyện đó, không thì tạo mới; kết quả trả thêm `sessionId`, `reply`, `sources`) với 5 header HMAC như `/api/search`. Mỗi tài liệu trả một dòng kèm đoạn trích tốt nhất và `keywords` đã dùng để tìm.

Khi widget tải lại, nó tự mở lại cuộc trò chuyện gần nhất của người dùng (cuộc trò chuyện lưu ở Vault theo từng người, không lưu ở trình duyệt).

## 7. Mã lỗi thường gặp

Mọi lỗi 401 gửi tới Vault bằng `X-Api-Key` đều kèm thân JSON `{ error, code, hint }`; `hint` nói rõ cần sửa gì.

| `code` | Ý nghĩa | Cách xử lý |
|---|---|---|
| `missing_credentials` | Thiếu một trong các header `X-Api-Key`, `X-Timestamp`, `X-Identity-User`, `X-Signature` | Gửi đủ 4 header (kèm `X-Identity-Principals`) |
| `invalid_timestamp` | `X-Timestamp` không phải số giây Unix | Dùng giây Unix UTC |
| `timestamp_skew` | Đồng hồ máy chủ của bạn lệch quá ngưỡng (`maxSkewSeconds`); kèm `serverTime` của Vault | Đồng bộ NTP |
| `invalid_credentials` | Sai keyId, secret, chữ ký hoặc API key connector (Vault cố ý không nói cụ thể để không lộ khoá) | Chạy `GET /api/integration/check` (mục 7a) và so lại chuỗi ký |
| `wrong_credential_type` | Dùng khoá của hệ thống ngoài cho API chỉ dành cho quản trị Vault (ví dụ `POST /api/documents`) | Đẩy tài liệu qua `POST /api/connectors/{ConnectorId}/documents` (mục 4a) |

Các tình huống khác:

| Mã | Nguyên nhân thường gặp | Cách xử lý |
|---|---|---|
| 400 | Dữ liệu gửi không hợp lệ (principal sai định dạng, cây có vòng, thiếu trường) | Đọc nội dung lỗi trả về |
| 401 | Sai `keyId`/secret, chữ ký sai, timestamp lệch, header bị sửa, tenant bị khoá | Kiểm tra từng mục ở phần 3; đồng bộ giờ máy chủ |
| 403 | Token widget gọi API không được phép, hoặc khoá không đủ quyền | Dùng đúng loại khoá cho đúng API |
| Widget trắng / "refused to connect" | Origin trang chưa đăng ký, hoặc sai `data-tenant` | Báo quản trị viên Vault bổ sung origin |
| Widget hiện nhưng không hỏi được | API cấp token (bước 2) lỗi hoặc trả sai định dạng | Mở tab Network, kiểm tra `/kv/token` trả `{ token, expiresAt }` |
| Hỏi mà không thấy tài liệu | Principal gửi không khớp `acl` của tài liệu, hoặc tài liệu chưa có `acl` | So lại tên principal giữa lúc đẩy tài liệu và lúc hỏi |

### 7a. Tự kiểm tra kết nối

`GET /api/integration/check` trả tenant, việc khoá làm được (`canDo`) và các vấn đề cấu hình (chưa đăng ký origin, chưa có tài liệu...). Chỉ đọc, không ghi gì. Gửi 5 header HMAC như ở mục 3, hoặc `X-Connector-Id` + `X-Api-Key` để kiểm tra khoá connector.

Có sẵn script chạy một lần cho mọi bước (`testdata/external-system/check_integration.py`, chỉ cần Python 3.9+, không cài thư viện). Đặt các biến môi trường `KV_HOST`, `KV_TENANT_CODE`, `KV_KEY_ID`, `KV_SECRET`, `KV_CONNECTOR_ID`, `KV_CONNECTOR_API_KEY`, `KV_EMBED_ORIGIN` rồi chạy `python check_integration.py`. Script in bảng ĐẠT / KHÔNG ĐẠT kèm gợi ý; thêm `--write` để đẩy một tài liệu thử mà không ai xem được.

## 8. Danh sách kiểm tra trước khi đưa vào dùng

- [ ] Đã nhận `KV_HOST`, mã tenant, `keyId`, `secret`
- [ ] Secret chỉ nằm ở máy chủ (biến môi trường/kho bí mật), không có trong mã nguồn hay trình duyệt
- [ ] Đồng hồ máy chủ được đồng bộ giờ
- [ ] `check_integration.py` (mục 7a) báo đạt toàn bộ
- [ ] Gọi thử `POST /api/search` bằng dòng lệnh ở mục 3 nhận 200
- [ ] Đẩy thử một tài liệu với `acl` rõ ràng và kiểm tra: người trong nhóm thấy, người ngoài nhóm không thấy
- [ ] Đẩy lại tài liệu cùng `externalId` có nội dung khác: ra phiên bản mới, hỏi đáp chỉ dùng bản mới nhất
- [ ] Đã biết xoá tài liệu phải qua thùng rác có duyệt (connector gửi `POST /api/connectors/{ConnectorId}/trash-requests`, người duyệt bên bạn quyết định ở mục 6a), 30 ngày mới xoá hẳn
- [ ] `X-Identity-User` của mỗi người ổn định giữa các lần gọi (để giữ lịch sử chat)
- [ ] (Nếu nhúng widget) origin đã đăng ký; API cấp token chỉ trả cho người đã đăng nhập
- [ ] (Nếu có cơ cấu phòng ban) đã đẩy cây và thử với tài khoản phòng cha và phòng con
- [ ] (Nếu muốn tự quản lý tenant trên giao diện Vault) đã nhờ bật `AdminExchangeKeys` cho `keyId` và thử đổi token ở mục 6a; khoá chỉ nằm ở máy chủ
- [ ] Có kế hoạch xoay `secret` khi nghi lộ (nhờ quản trị viên Vault đổi và cập nhật lại phía bạn)
