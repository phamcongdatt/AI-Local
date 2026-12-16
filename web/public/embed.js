/*!
 * Knowledge Vault — script nhúng widget hỏi đáp.
 *
 * <script src="https://KV_HOST/embed.js"
 *         data-tenant="ma-tenant"
 *         data-token-url="/kv/token"          // API của MÁY CHỦ BẠN, trả { "token": "...", "expiresAt": "..." }
 *         data-mode="popup"                   // popup (nút nổi, mặc định) hoặc inline
 *         data-target="#kv-chat"              // chỉ với inline: phần tử sẽ chứa khung chat
 *         data-primary="#0a7d5a"              // tuỳ chọn: màu chủ đạo
 *         data-theme="light"></script>        // tuỳ chọn: light | dark
 *
 * Secret ký HMAC KHÔNG bao giờ đặt ở trình duyệt: máy chủ của bạn ký rồi gọi POST /api/embed/token của Knowledge Vault,
 * trả token ngắn hạn cho trang này (xem Docs/TICH_HOP_HE_THONG_NGOAI.md).
 */
(function () {
  'use strict';
  var script = document.currentScript;
  if (!script) return;

  var base = new URL(script.src).origin;
  var cfg = script.dataset;
  var tokenUrl = cfg.tokenUrl;
  if (!cfg.tenant || !tokenUrl) { console.error('[KnowledgeVault] Thiếu data-tenant hoặc data-token-url.'); return; }

  var query = 't=' + encodeURIComponent(cfg.tenant);
  if (cfg.primary) query += '&primary=' + encodeURIComponent(cfg.primary);
  if (cfg.theme) query += '&theme=' + encodeURIComponent(cfg.theme);

  var frame = document.createElement('iframe');
  frame.src = base + '/embed?' + query;
  frame.title = 'Knowledge Vault';
  frame.setAttribute('allow', '');
  frame.style.cssText = 'border:0;width:100%;height:100%;display:block;background:transparent;color-scheme:normal;';

  function sendToken() {
    fetch(tokenUrl, { credentials: 'include' })
      .then(function (r) { if (!r.ok) throw new Error('HTTP ' + r.status); return r.json(); })
      .then(function (d) {
        if (frame.contentWindow) frame.contentWindow.postMessage({ type: 'kv:token', token: d.token, expiresAt: d.expiresAt }, base);
      })
      .catch(function (e) { console.error('[KnowledgeVault] Không lấy được token từ ' + tokenUrl, e); });
  }

  // Chỉ nhận message do chính khung của Knowledge Vault gửi.
  window.addEventListener('message', function (e) {
    if (e.source !== frame.contentWindow || e.origin !== base) return;
    if (e.data && (e.data.type === 'kv:ready' || e.data.type === 'kv:need-token')) sendToken();
  });

  function mountInline() {
    var target = cfg.target && document.querySelector(cfg.target);
    if (!target) { console.error('[KnowledgeVault] Không thấy phần tử data-target: ' + cfg.target); return; }
    target.appendChild(frame);
  }

  function mountPopup() {
    var panel = document.createElement('div');
    panel.style.cssText = 'position:fixed;right:20px;bottom:84px;width:min(400px,calc(100vw - 24px));height:min(600px,calc(100vh - 110px));' +
      'display:none;background:#fff;border-radius:14px;box-shadow:0 8px 32px rgba(0,0,0,.22);overflow:hidden;z-index:2147483000;';
    panel.appendChild(frame);

    var button = document.createElement('button');
    button.type = 'button';
    button.setAttribute('aria-label', 'Mở trợ lý tra cứu tài liệu');
    button.textContent = '💬';
    button.style.cssText = 'position:fixed;right:20px;bottom:20px;width:54px;height:54px;border:0;border-radius:50%;cursor:pointer;' +
      'font-size:24px;color:#fff;background:' + (cfg.primary || '#4f46e5') + ';box-shadow:0 4px 16px rgba(0,0,0,.25);z-index:2147483001;';
    button.addEventListener('click', function () {
      panel.style.display = panel.style.display === 'none' ? 'block' : 'none';
    });

    document.body.appendChild(panel);
    document.body.appendChild(button);
  }

  function mount() { (cfg.mode === 'inline' ? mountInline : mountPopup)(); }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', mount); else mount();
})();
