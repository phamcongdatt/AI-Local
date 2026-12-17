import { Injectable, computed, signal } from '@angular/core';
import { Session } from './models';

const STORAGE_KEY = 'kv.session';

/** Phiên đăng nhập lưu ở sessionStorage (mất khi đóng tab). Quyền thật luôn do server kiểm tra; cờ isAdmin chỉ để ẩn/hiện menu. */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly _session = signal<Session | null>(this.load());

  readonly session = this._session.asReadonly();
  readonly isLoggedIn = computed(() => this._session() !== null);
  readonly isAdmin = computed(() => this._session()?.isAdmin === true);
  /** Người duyệt xoá/khôi phục tài liệu: quản trị viên hoặc nhóm role:doc-approver. Quyền thật do server kiểm tra. */
  readonly canApproveTrash = computed(() =>
    this._session()?.isAdmin === true || (this._session()?.principals ?? []).includes('role:doc-approver'));
  readonly isSuperAdmin = computed(() => this._session()?.isSuperAdmin === true);
  readonly tenantId = computed(() => this._session()?.tenantId ?? 1);
  readonly userKey = computed(() => this._session()?.userKey ?? '');
  readonly principals = computed(() => this._session()?.principals ?? []);

  /** Token của widget nhúng: chỉ giữ trong bộ nhớ, không lưu sessionStorage và không làm giao diện coi là đã đăng nhập (không hiện menu quản trị). */
  private embed: { token: string; expiresAt: number } | null = null;

  get token(): string | null {
    return this._session()?.token ?? this.embed?.token ?? null;
  }

  setEmbedToken(token: string, expiresAt: string): void {
    this.embed = { token, expiresAt: new Date(expiresAt).getTime() };
  }

  /** Token widget còn dùng được ít nhất `marginMs` nữa. */
  hasFreshEmbedToken(marginMs = 30_000): boolean {
    return this.embed !== null && this.embed.expiresAt - Date.now() > marginMs;
  }

  async devLogin(userKey: string, principals: string[], isAdmin: boolean, tenantId = 1, isSuperAdmin = false): Promise<void> {
    const res = await fetch('/api/auth/dev-token', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ userKey, principals, isAdmin, tenantId, isSuperAdmin }),
    });
    if (!res.ok) {
      const body = await res.json().catch(() => null);
      throw new Error(body?.error ?? (res.status === 404
        ? 'Đăng nhập thử chỉ bật ở môi trường Development.'
        : `Đăng nhập thất bại (${res.status}).`));
    }
    const { token, expiresAt } = await res.json();
    const session: Session = { token, expiresAt, userKey: userKey.trim().toLowerCase(), principals, isAdmin, isSuperAdmin, tenantId };
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    this._session.set(session);
  }

  /**
   * Đăng nhập bằng JWT do máy chủ của hệ thống khách đổi từ chữ ký HMAC (POST /api/auth/admin-token) rồi chuyển hướng người dùng
   * tới /login#token=... Thông tin hiển thị lấy từ payload; quyền thật vẫn do server kiểm tra từ chữ ký của token.
   */
  signInWithToken(token: string): void {
    const payload = AuthService.decodePayload(token);
    const exp = Number(payload?.['exp']);
    if (!payload || !payload['sub'] || !exp || exp * 1000 <= Date.now()) throw new Error('Token không hợp lệ hoặc đã hết hạn.');

    const asList = (v: unknown): string[] => (Array.isArray(v) ? v : v === undefined ? [] : [v]).map(String);
    const roles = asList(payload['role']);
    const session: Session = {
      token,
      expiresAt: new Date(exp * 1000).toISOString(),
      userKey: String(payload['sub']),
      principals: asList(payload['principal']),
      isAdmin: roles.includes('admin'),
      isSuperAdmin: roles.includes('superadmin'),
      tenantId: Number(payload['tenant']) || 1,
    };
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    this._session.set(session);
  }

  private static decodePayload(token: string): Record<string, unknown> | null {
    try {
      const b64 = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
      return JSON.parse(new TextDecoder().decode(Uint8Array.from(atob(b64), c => c.charCodeAt(0))));
    } catch {
      return null;
    }
  }

  logout(): void {
    sessionStorage.removeItem(STORAGE_KEY);
    this._session.set(null);
  }

  private load(): Session | null {
    try {
      const raw = sessionStorage.getItem(STORAGE_KEY);
      const s = raw ? (JSON.parse(raw) as Session) : null;
      return s && new Date(s.expiresAt).getTime() > Date.now()
        ? { ...s, principals: s.principals ?? [], isSuperAdmin: s.isSuperAdmin === true, tenantId: s.tenantId ?? 1 } : null;
    } catch {
      return null;
    }
  }
}
