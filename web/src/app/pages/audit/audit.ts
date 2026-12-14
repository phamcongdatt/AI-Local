import { DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuditLog } from '../../core/models';

const ACTIONS = ['search', 'ask', 'file.open', 'file.denied', 'acl.sync'];

@Component({
  selector: 'app-audit',
  imports: [FormsModule, DatePipe],
  template: `
    <div class="page">
      <div class="page-head"><h1>Nhật ký truy cập</h1><p class="muted">Ai đã tìm, hỏi và mở tài liệu nào.</p></div>
      <div class="card">
        <div class="row">
          <input class="grow" placeholder="Người dùng" [ngModel]="userKey()" (ngModelChange)="userKey.set($event)" (keydown.enter)="reload(true)" />
          <select [ngModel]="action()" (ngModelChange)="action.set($event)">
            <option value="">Mọi hành động</option>
            @for (a of actions; track a) { <option [value]="a">{{ a }}</option> }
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
