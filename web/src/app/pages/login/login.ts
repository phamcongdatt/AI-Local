import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { errorMessage } from '../../core/api.service';

@Component({
  selector: 'app-login',
  imports: [FormsModule],
  template: `
    <div class="wrap">
      <div class="card login">
        <div class="logo"><i class="pi pi-shield"></i></div>
        <h1>Knowledge Vault</h1>
        <p class="muted lead">
          Đăng nhập thử cho môi trường phát triển (dev-token). Bản triển khai thật sẽ thay bằng SSO/OIDC.
        </p>
        <form (ngSubmit)="submit()">
          <div class="field">
            <label for="user">Tên người dùng</label>
            <input id="user" name="user" [ngModel]="userKey()" (ngModelChange)="userKey.set($event)" autocomplete="username" required />
          </div>
          <div class="field">
            <label for="principals">Nhóm/vai trò (cách nhau bởi dấu phẩy, ví dụ group:ke-toan, role:admin)</label>
            <input id="principals" name="principals" [ngModel]="principals()" (ngModelChange)="principals.set($event)" />
          </div>
          <div class="field">
            <label for="tenant">Tenant (mã số, mặc định 1)</label>
            <input id="tenant" name="tenant" type="number" min="1" [ngModel]="tenantId()" (ngModelChange)="tenantId.set($event)" />
          </div>
          <label class="check"><input type="checkbox" name="admin" [ngModel]="isAdmin()" (ngModelChange)="isAdmin.set($event)" /> Quản trị viên</label>
          <label class="check"><input type="checkbox" name="superadmin" [ngModel]="isSuperAdmin()" (ngModelChange)="isSuperAdmin.set($event)" /> Superadmin (quản lý các hệ thống khách)</label>
          @if (error()) { <p class="error">{{ error() }}</p> }
          <button type="submit" class="btn block" [disabled]="!userKey().trim()" [class.loading]="busy()">Đăng nhập</button>
        </form>
      </div>
    </div>
  `,
  styles: `
    .wrap { min-height: 100vh; display: grid; place-items: center; padding: 1.5rem;
      background: radial-gradient(1200px 500px at 50% -10%, #dfe2ff, transparent), var(--kv-bg); }
    .login { width: 100%; max-width: 440px; padding: 2rem; }
    .logo i { font-size: 1.6rem; }
    .logo { width: 52px; height: 52px; border-radius: 14px; display: grid; place-items: center; margin-bottom: 1rem;
      background: var(--kv-primary); color: #fff; font-size: 1.5rem; box-shadow: 0 8px 20px rgba(79, 70, 229, .35); }
    .lead { margin-bottom: 1.25rem; }
    .check { display: flex; align-items: center; gap: .5rem; margin-bottom: 1rem; font-size: .92rem; }
  `,
})
export class LoginPage implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly userKey = signal('');
  protected readonly principals = signal('');
  protected readonly isAdmin = signal(false);
  protected readonly isSuperAdmin = signal(false);
  protected readonly tenantId = signal(1);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  /** Hệ thống khách chuyển người dùng tới /login#token=... (token đổi từ chữ ký HMAC): đăng nhập luôn rồi xoá token khỏi thanh địa chỉ. */
  ngOnInit(): void {
    const token = new URLSearchParams(window.location.hash.replace(/^#/, '')).get('token');
    if (!token) return;
    history.replaceState(null, '', window.location.pathname + window.location.search);
    try {
      this.auth.signInWithToken(token);
      void this.router.navigate([this.auth.isAdmin() || this.auth.canApproveTrash() ? '/documents' : '/ask']);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async submit(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      const list = this.principals().split(',').map(p => p.trim()).filter(Boolean);
      await this.auth.devLogin(this.userKey().trim(), list, this.isAdmin() || this.isSuperAdmin(), this.tenantId() || 1, this.isSuperAdmin());
      await this.router.navigate(['/ask']);
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
