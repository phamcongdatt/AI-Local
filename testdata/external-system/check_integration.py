#!/usr/bin/env python3
"""Tự kiểm tra kết nối với Knowledge Vault cho hệ thống đối tác. Chỉ dùng thư viện chuẩn Python 3.9+.

Cấu hình qua biến môi trường (KHÔNG ghi secret vào file/lệnh):
  KV_HOST               vd http://localhost:8080
  KV_TENANT_CODE        mã tenant (dùng cho trang /embed)
  KV_KEY_ID, KV_SECRET  khoá HMAC để ĐỌC / cấp token widget
  KV_CONNECTOR_ID, KV_CONNECTOR_API_KEY   connector Rest để GHI tài liệu / đẩy cây (tuỳ chọn)
  KV_EMBED_ORIGIN       origin trang sẽ nhúng widget, vd http://localhost:4200 (tuỳ chọn)
  KV_USER               người dùng thử (mặc định kv-selftest); KV_PRINCIPALS (mặc định role:selftest)

Mặc định chỉ ĐỌC. Thêm --write để đẩy 1 tài liệu thử (acl không ai có, externalId cố định nên chạy lại không trùng).
Thoát mã 0 nếu mọi bước đạt, 1 nếu có bước không đạt.
"""
import base64, hashlib, hmac, json, os, sys, time, uuid
import urllib.error, urllib.request

HOST = os.environ.get("KV_HOST", "").rstrip("/")
TENANT = os.environ.get("KV_TENANT_CODE", "")
KEY_ID, SECRET = os.environ.get("KV_KEY_ID", ""), os.environ.get("KV_SECRET", "")
CONN_ID, CONN_KEY = os.environ.get("KV_CONNECTOR_ID", ""), os.environ.get("KV_CONNECTOR_API_KEY", "")
ORIGIN = os.environ.get("KV_EMBED_ORIGIN", "")
USER = os.environ.get("KV_USER", "kv-selftest")
PRINCIPALS = os.environ.get("KV_PRINCIPALS", "role:selftest")
RESULTS = []
if hasattr(sys.stdout, "reconfigure"):  # Windows cmd mặc định cp1252, không in được tiếng Việt
    sys.stdout.reconfigure(encoding="utf-8")


def call(method, path, headers=None, body=None, raw=None):
    data = raw if raw is not None else (json.dumps(body).encode() if body is not None else None)
    h = dict(headers or {})
    if body is not None:
        h["Content-Type"] = "application/json"
    req = urllib.request.Request(HOST + path, data=data, method=method, headers=h)
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            return r.status, dict(r.headers), r.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as e:
        return e.code, dict(e.headers), e.read().decode("utf-8", "replace")
    except Exception as e:  # không kết nối được
        return 0, {}, str(e)


def signed(user=USER, principals=PRINCIPALS, ts=None):
    ts = int(time.time()) if ts is None else ts
    sig = hmac.new(SECRET.encode(), f"{ts}\n{user}\n{principals}".encode(), hashlib.sha256).hexdigest()
    return {"X-Api-Key": KEY_ID, "X-Timestamp": str(ts), "X-Identity-User": user,
            "X-Identity-Principals": principals, "X-Signature": sig}


def step(name, ok, detail="", hint=""):
    RESULTS.append(ok)
    print(f"[{'ĐẠT' if ok else 'KHÔNG ĐẠT'}] {name}" + (f" - {detail}" if detail else ""))
    if not ok and hint:
        print(f"           gợi ý: {hint}")


def explain(status, text):
    """Rút mã lỗi + gợi ý từ thân 401 của Vault."""
    try:
        j = json.loads(text)
        return f"HTTP {status}, code={j.get('code')}", j.get("hint", "")
    except Exception:
        return f"HTTP {status}", "Kiểm tra KV_HOST có đúng và Vault đang chạy." if status == 0 else ""


def main():
    write = "--write" in sys.argv
    if not HOST:
        print("Thiếu KV_HOST."); return 1
    s, _, t = call("GET", "/health")
    step("Vault truy cập được", s == 200, f"HTTP {s}", "Kiểm tra KV_HOST, mạng, tường lửa.")
    if s != 200:
        return 1

    if KEY_ID and SECRET:
        s, _, t = call("GET", "/api/integration/check", signed())
        if s == 200:
            j = json.loads(t)
            step("Khoá HMAC hợp lệ", True, f"tenant={j['tenant']['tenantCode']}, làm được: {', '.join(j['canDo'])}")
            for p in j["tenant"]["problems"]:
                print(f"           lưu ý: {p}")
            if TENANT and TENANT != j["tenant"]["tenantCode"]:
                step("KV_TENANT_CODE khớp tenant của khoá", False, f"khoá thuộc '{j['tenant']['tenantCode']}'", "Sửa KV_TENANT_CODE hoặc KV_KEY_ID.")
        else:
            d, h = explain(s, t); step("Khoá HMAC hợp lệ", False, d, h)

        s, _, t = call("GET", "/api/integration/check", signed(ts=int(time.time()) - 3600))
        step("Vault từ chối đồng hồ lệch (kiểm tra chống phát lại)", s == 401 and "timestamp_skew" in t, f"HTTP {s}")

        s, _, t = call("POST", "/api/search", signed(), {"query": "quy định", "pageSize": 1})
        step("Tìm kiếm bằng chữ ký HMAC", s == 200, f"HTTP {s}", "Khoá HMAC chỉ để đọc; kiểm tra secret/đồng hồ.")

        s, _, t = call("POST", "/api/embed/token", signed())
        tok = None
        if s == 200:
            tok = json.loads(t)["token"]
            claims = json.loads(base64.urlsafe_b64decode(tok.split(".")[1] + "=="))
            ok = claims.get("scope") == "embed" and bool(claims.get("tenant"))
            step("Cấp token widget", ok, f"tenant={claims.get('tenant')}, scope={claims.get('scope')}")
        else:
            d, h = explain(s, t); step("Cấp token widget", False, d, h)
        if tok:
            s, _, _ = call("GET", "/api/documents", {"Authorization": "Bearer " + tok})
            step("Token widget bị giới hạn (không gọi được API quản trị)", s == 403, f"HTTP {s}")
    else:
        print("[BỎ QUA] Chưa có KV_KEY_ID/KV_SECRET: bỏ các bước HMAC.")

    if TENANT and ORIGIN:
        s, h, _ = call("GET", f"/embed?t={TENANT}")
        csp = next((v for k, v in h.items() if k.lower() == "content-security-policy"), "")
        step("Trang /embed cho phép origin của bạn nhúng", ORIGIN.rstrip("/") in csp, csp,
             "Nhờ quản trị Vault đăng ký origin này cho tenant (màn Quản lý tenant > Nhúng widget).")

    if CONN_ID and CONN_KEY:
        ch = {"X-Connector-Id": CONN_ID, "X-Api-Key": CONN_KEY}
        s, _, t = call("GET", "/api/integration/check", ch)
        if s == 200:
            j = json.loads(t)
            step("API key connector hợp lệ", True, f"tenant={j['tenant']['tenantCode']}, làm được: {', '.join(j['canDo'])}")
        else:
            d, h = explain(s, t); step("API key connector hợp lệ", False, d, h)
        if write and s == 200:
            b = uuid.uuid4().hex
            body = (f"--{b}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"kv-selftest.txt\"\r\n"
                    f"Content-Type: text/plain\r\n\r\nTai lieu thu ket noi, co the xoa.\r\n"
                    f"--{b}\r\nContent-Disposition: form-data; name=\"externalId\"\r\n\r\nkv-selftest\r\n"
                    f"--{b}\r\nContent-Disposition: form-data; name=\"acl\"\r\n\r\nrole:kv-selftest-khong-ai-co\r\n"
                    f"--{b}--\r\n").encode()
            s, _, t = call("POST", f"/api/connectors/{CONN_ID}/documents",
                           {"X-Api-Key": CONN_KEY, "Content-Type": f"multipart/form-data; boundary={b}"}, raw=body)
            step("Đẩy tài liệu thử qua connector (--write)", s in (200, 202), f"HTTP {s}",
                 "Phải dùng POST /api/connectors/{ConnectorId}/documents với X-Api-Key của connector, không dùng khoá HMAC.")
            if s in (200, 202):
                print("           tài liệu 'kv-selftest' không ai thấy được; nhờ quản trị Vault xoá khi xong.")
        elif not write:
            print("[BỎ QUA] Bước ghi tài liệu: thêm --write để chạy.")
        print("[GHI CHÚ] Việc đẩy cây phòng ban không chạy thử vì nó thay toàn bộ cây; quyền này đã thể hiện ở 'làm được' ở trên.")
    else:
        print("[BỎ QUA] Chưa có KV_CONNECTOR_ID/KV_CONNECTOR_API_KEY: bỏ các bước ghi.")

    print(f"\nKết quả: {sum(RESULTS)}/{len(RESULTS)} bước đạt.")
    return 0 if all(RESULTS) else 1


if __name__ == "__main__":
    sys.exit(main())
