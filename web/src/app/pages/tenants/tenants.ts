import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { Tenant } from '../../core/models';

const DEFAULT_TENANT_ID = 1;

@Component({
  selector: 'app-tenants',
  imports: [FormsModule],
  template: `
    <div class="page">
      <div class="page-head"><h1>Hệ thống khách (tenant)</h1></div>
      <p class="muted">
        Mỗi tenant là một hệ thống dùng chung kho nhưng có tài liệu, nguồn nạp, phân quyền và nhật ký riêng; các tenant không thấy dữ liệu của nhau.
        Khoá tenant sẽ chặn mọi truy cập của người dùng thuộc tenant đó.
      </p>
      @if (error()) { <p class="error">{{ error() }}</p> }
      @if (message()) { <p class="ok">{{ message() }}</p> }

      <div class="card">
        <h2>Thêm tenant</h2>
        <div class="row">
          <input placeholder="Mã (chữ thường, số, gạch ngang — ví dụ erp-a)" [ngModel]="code()" (ngModelChange)="code.set($event)" />
          <input class="grow" placeholder="Tên hiển thị" [ngModel]="name()" (ngModelChange)="name.set($event)" />
          <button type="button" class="btn" [disabled]="!code().trim() || !name().trim()" (click)="create()">Tạo tenant</button>
        </div>
      </div>

      @if (editing(); as t) {
        <div class="card">
          <h2>Nhúng widget — {{ t.name }}</h2>
          <p class="muted">
            Mỗi dòng một origin được phép nhúng khung chat vào trang của họ, ví dụ <span class="mono">https://erp.congty.vn</span>
            (không đường dẫn, không dùng *). Để trống = không ai được nhúng.
          </p>
          <textarea rows="4" class="mono" style="width:100%" [ngModel]="originsText()" (ngModelChange)="originsText.set($event)"></textarea>
          <div class="row">
            <button type="button" class="btn" (click)="saveOrigins(t)">Lưu</button>
            <button type="button" class="btn secondary" (click)="editing.set(null)">Đóng</button>
          </div>
        </div>
      }

      <div class="card">
        <table>
          <thead><tr><th>Id</th><th>Mã</th><th>Tên</th><th>Trạng thái</th><th></th></tr></thead>
          <tbody>
            @for (t of tenants(); track t.id) {
              <tr>
                <td class="mono">{{ t.id }}</td>
                <td class="mono">{{ t.code }}</td>
                <td>{{ t.name }}</td>
                <td><span class="tag" [class]="t.isActive ? 'success' : 'danger'">{{ t.isActive ? 'Đang hoạt động' : 'Đã khoá' }}</span></td>
                <td class="actions">
                  <button type="button" class="link" (click)="editOrigins(t)">Nhúng widget</button>
                  @if (t.id !== defaultId) {
                    <button type="button" class="link" [class.danger]="t.isActive" (click)="toggle(t)">{{ t.isActive ? 'Khoá' : 'Mở khoá' }}</button>
                  } @else {
                    <span class="muted">Mặc định</span>
                  }
                </td>
              </tr>
            } @empty {
              <tr><td colspan="5" class="muted">Chưa có tenant.</td></tr>
            }
          </tbody>
        </table>
      </div>
    </div>
  `,
})
export class TenantsPage implements OnInit {
  private readonly api = inject(ApiService);

  protected readonly defaultId = DEFAULT_TENANT_ID;
  protected readonly tenants = signal<Tenant[]>([]);
  protected readonly code = signal('');
  protected readonly name = signal('');
  protected readonly error = signal('');
  protected readonly message = signal('');
  protected readonly editing = signal<Tenant | null>(null);
  protected readonly originsText = signal('');

  ngOnInit(): void {
    void this.reload();
  }

  private async reload(): Promise<void> {
    try {
      this.tenants.set(await this.api.listTenants());
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async create(): Promise<void> {
    this.error.set('');
    this.message.set('');
    try {
      await this.api.createTenant(this.code().trim(), this.name().trim());
      this.message.set(`Đã tạo tenant "${this.code().trim()}".`);
      this.code.set('');
      this.name.set('');
      await this.reload();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async editOrigins(t: Tenant): Promise<void> {
    this.error.set('');
    this.message.set('');
    try {
      this.originsText.set((await this.api.getEmbedOrigins(t.id)).join('\n'));
      this.editing.set(t);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async saveOrigins(t: Tenant): Promise<void> {
    this.error.set('');
    this.message.set('');
    try {
      const saved = await this.api.setEmbedOrigins(t.id, this.originsText().split('\n').map(x => x.trim()).filter(Boolean));
      this.originsText.set(saved.join('\n'));
      this.message.set(`Đã lưu ${saved.length} origin được nhúng cho "${t.code}".`);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async toggle(t: Tenant): Promise<void> {
    if (t.isActive && !confirm(`Khoá tenant "${t.code}"? Người dùng của tenant này sẽ không truy cập được cho đến khi mở khoá.`)) return;
    this.error.set('');
    this.message.set('');
    try {
      await this.api.setTenantActive(t.id, !t.isActive);
      this.message.set(t.isActive ? `Đã khoá "${t.code}".` : `Đã mở khoá "${t.code}".`);
      await this.reload();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }
}
