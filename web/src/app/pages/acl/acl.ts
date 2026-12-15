import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { UserPrincipals } from '../../core/models';

@Component({
  selector: 'app-acl',
  imports: [FormsModule],
  template: `
    <div class="page">
      <div class="page-head"><h1>Phân quyền</h1></div>
      <p class="muted">
        Danh sách principal quyết định người dùng xem được tài liệu nào. Mỗi principal có dạng
        <span class="mono">loại:giá-trị</span> với loại tuỳ hệ thống của bạn, ví dụ <span class="mono">user:tên</span>,
        <span class="mono">group:kế-toán</span>, <span class="mono">role:admin</span>, <span class="mono">department:hn</span>.
      </p>
      @if (error()) { <p class="error">{{ error() }}</p> }
      @if (message()) { <p class="ok">{{ message() }}</p> }

      <div class="card">
        <h2>Đặt quyền cho người dùng</h2>
        <div class="row">
          <input class="grow" placeholder="Tên người dùng" [ngModel]="userKey()" (ngModelChange)="userKey.set($event)" />
          <input class="grow" placeholder="Principal, cách nhau bởi dấu phẩy" [ngModel]="principals()" (ngModelChange)="principals.set($event)" />
          <button type="button" class="btn" [disabled]="!userKey().trim()" (click)="save()">Lưu (thay toàn bộ)</button>
        </div>
      </div>

      <div class="card">
        <table>
          <thead><tr><th>Người dùng</th><th>Principal</th><th></th></tr></thead>
          <tbody>
            @for (u of users(); track u.userKey) {
              <tr>
                <td>{{ u.userKey }}</td>
                <td class="mono">{{ u.principals.join(', ') || '—' }}</td>
                <td><button type="button" class="link" (click)="edit(u)">Sửa</button></td>
              </tr>
            } @empty {
              <tr><td colspan="3" class="muted">Chưa có ánh xạ nào.</td></tr>
            }
          </tbody>
        </table>
      </div>
    </div>
  `,
})
export class AclPage implements OnInit {
  private readonly api = inject(ApiService);

  protected readonly users = signal<UserPrincipals[]>([]);
  protected readonly userKey = signal('');
  protected readonly principals = signal('');
  protected readonly error = signal('');
  protected readonly message = signal('');

  ngOnInit(): void {
    void this.reload();
  }

  private async reload(): Promise<void> {
    try {
      this.users.set(await this.api.listUserPrincipals());
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected edit(u: UserPrincipals): void {
    this.userKey.set(u.userKey);
    this.principals.set(u.principals.join(', '));
  }

  protected async save(): Promise<void> {
    this.error.set('');
    this.message.set('');
    try {
      const list = this.principals().split(',').map(p => p.trim()).filter(Boolean);
      await this.api.replaceUserPrincipals(this.userKey().trim(), list);
      this.message.set(`Đã lưu quyền cho ${this.userKey().trim()}.`);
      await this.reload();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }
}
