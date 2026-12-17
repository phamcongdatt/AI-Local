import { DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuditLog } from '../../core/models';

const ACTIONS: { value: string; label: string }[] = [
  { value: 'search', label: 'search — tìm kiếm' },
  { value: 'search.file', label: 'search.file — tìm bằng file' },
  { value: 'ask', label: 'ask — hỏi đáp' },
  { value: 'file.open', label: 'file.open — mở file' },
  { value: 'file.denied', label: 'file.denied — bị chặn mở file' },
  { value: 'acl.sync', label: 'acl.sync — đồng bộ quyền' },
  { value: 'document.upload', label: 'document.upload — tải tài liệu / phiên bản mới' },
  { value: 'document.purge', label: 'document.purge — tự xoá vĩnh viễn sau 30 ngày' },
  { value: 'auth.admin-token', label: 'auth.admin-token — hệ thống khách đổi chữ ký lấy token quản trị' },
  { value: 'document.trash-request', label: 'document.trash-request — yêu cầu xoá' },
  { value: 'document.trash-approve', label: 'document.trash-approve — duyệt xoá' },
  { value: 'document.trash-reject', label: 'document.trash-reject — từ chối xoá' },
  { value: 'document.restore', label: 'document.restore — khôi phục' },
  { value: 'document.reprocess', label: 'document.reprocess — xử lý lại' },
  { value: 'connector.create', label: 'connector.create — tạo nguồn nạp' },
  { value: 'connector.update', label: 'connector.update — sửa nguồn nạp' },
  { value: 'connector.delete', label: 'connector.delete — xoá nguồn nạp' },
  { value: 'connector.toggle', label: 'connector.toggle — bật/tắt nguồn nạp' },
  { value: 'connector.rotate-key', label: 'connector.rotate-key — cấp lại API key' },
];

@Component({
  selector: 'app-audit',
  imports: [FormsModule, DatePipe],
  template: `
    <div class="page">
      <div class="page-head"><h1>Nhật ký truy cập</h1><p class="muted">Nhật ký dành cho quản trị: ai đã tìm, hỏi, mở tài liệu, duyệt xoá, thay đổi nguồn nạp. Không phải nội dung các cuộc trò chuyện (xem ở trang Hỏi đáp).</p></div>
      <div class="card">
        <div class="row">
          <input class="grow" placeholder="Người dùng" [ngModel]="userKey()" (ngModelChange)="userKey.set($event)" (keydown.enter)="reload(true)" />
          <select [ngModel]="action()" (ngModelChange)="action.set($event)">
            <option value="">Mọi hành động</option>
            @for (a of actions; track a.value) { <option [value]="a.value">{{ a.label }}</option> }
          </select>
          <button type="button" class="btn secondary" (click)="reload(true)">Lọc</button>
        </div>
        @if (error()) { <p class="error">{{ error() }}</p> }

        <table>
          <thead><tr><th>Thời điểm</th><th>Người dùng</th><th>Hành động</th><th>Nội dung</th><th>Tài liệu</th></tr></thead>
          <tbody>
            @for (l of items(); track l.id) {
              <tr [class.denied]="l.action === 'file.denied'">
                <td>{{ l.at | date: 'dd/MM/yyyy HH:mm:ss' }}</td>
                <td>{{ l.userKey }}</td>
                <td class="mono">{{ l.action }}</td>
                <td>{{ l.query }}</td>
                <td class="mono">{{ l.documentIds }}</td>
              </tr>
            } @empty {
              <tr><td colspan="5" class="muted">Chưa có nhật ký.</td></tr>
            }
          </tbody>
        </table>

        <div class="row end">
          <span class="muted">{{ total() }} dòng · Trang {{ page() }}/{{ pages() }}</span>
          <button type="button" class="btn secondary" [disabled]="page() <= 1" (click)="go(page() - 1)">Trước</button>
          <button type="button" class="btn secondary" [disabled]="page() >= pages()" (click)="go(page() + 1)">Sau</button>
        </div>
      </div>
    </div>
  `,
  styles: `
    .denied td { background: var(--kv-danger-soft); }
  `,
})
export class AuditPage implements OnInit {
  private readonly api = inject(ApiService);
  private static readonly PageSize = 50;

  protected readonly actions = ACTIONS;
  protected readonly items = signal<AuditLog[]>([]);
  protected readonly total = signal(0);
  protected readonly page = signal(1);
  protected readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / AuditPage.PageSize)));
  protected readonly userKey = signal('');
  protected readonly action = signal('');
  protected readonly error = signal('');

  ngOnInit(): void {
    void this.reload(true);
  }

  protected async reload(resetPage: boolean): Promise<void> {
    if (resetPage) this.page.set(1);
    this.error.set('');
    try {
      const r = await this.api.listAudit({
        userKey: this.userKey(), action: this.action(), page: this.page(), pageSize: AuditPage.PageSize,
      });
      this.items.set(r.items);
      this.total.set(r.total);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected go(page: number): void {
    this.page.set(page);
    void this.reload(false);
  }
}
