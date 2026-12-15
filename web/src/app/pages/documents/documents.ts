import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { DocTreePage } from '../doc-tree/doc-tree';
import { DocumentDetail, DocumentListItem, DocumentStatus } from '../../core/models';

const STATUS_LABEL: Record<number, string> = { 0: 'Chờ xử lý', 1: 'Đang xử lý', 2: 'Hoàn tất', 3: 'Lỗi' };
const STATUS_SEVERITY: Record<number, 'secondary' | 'info' | 'success' | 'danger'> = { 0: 'secondary', 1: 'info', 2: 'success', 3: 'danger' };

@Component({
  selector: 'app-documents',
  imports: [FormsModule, DatePipe, DecimalPipe, DocTreePage],
  template: `
    <div class="page">
      <div class="page-head"><h1>Tài liệu</h1><p class="muted">Tài liệu theo phòng ban; bạn chỉ thấy phần mình có quyền xem.</p></div>

      @if (isAdmin()) {
        <div class="seg" role="tablist">
          <button type="button" role="tab" [class.on]="view() === 'tree'" [attr.aria-selected]="view() === 'tree'" (click)="setView('tree')"><i class="pi pi-sitemap"></i> Theo phòng ban</button>
          <button type="button" role="tab" [class.on]="view() === 'table'" [attr.aria-selected]="view() === 'table'" (click)="setView('table')"><i class="pi pi-cog"></i> Quản lý</button>
        </div>
      }

      @if (view() === 'tree') {
        <app-doc-tree />
      } @else {
      <div class="card">
        <h2>Tải lên</h2>
        <div class="row">
          <input type="file" #file accept=".pdf,.docx,.xlsx,.txt,.png,.jpg,.jpeg,.tif,.tiff" (change)="picked.set(file.files?.[0] ?? null)" />
          <input class="grow" placeholder="Quyền xem (ví dụ group:ke-toan, user:nam) — bỏ trống = không ai xem được"
                 [ngModel]="acl()" (ngModelChange)="acl.set($event)" />
          <button type="button" class="btn" [disabled]="!picked() || uploading()" [class.loading]="uploading()" (click)="upload(file)">Tải lên</button>
        </div>
        @if (message()) { <p class="ok">{{ message() }}</p> }
        @if (error()) { <p class="error">{{ error() }}</p> }
      </div>

      <div class="card">
        <div class="row">
          <input class="grow" placeholder="Lọc theo tiêu đề" [ngModel]="title()" (ngModelChange)="title.set($event)" (keydown.enter)="reload(true)" />
          <select [ngModel]="status()" (ngModelChange)="status.set($event); reload(true)">
            <option [ngValue]="null">Mọi trạng thái</option>
            @for (s of statuses; track s) { <option [ngValue]="s">{{ label(s) }}</option> }
          </select>
          <button type="button" class="btn secondary" (click)="reload(true)">Lọc</button>
          <button type="button" class="btn secondary" (click)="reload(false)">Làm mới</button>
        </div>

        <table>
          <thead>
            <tr><th>Tiêu đề</th><th>Phiên bản</th><th>Dung lượng</th><th>Trạng thái</th><th>Ngày nạp</th><th></th></tr>
          </thead>
          <tbody>
            @for (d of items(); track d.id) {
              <tr>
                <td>{{ d.title }}@if (d.externalId) { <div class="muted mono">{{ d.externalId }}</div> }</td>
                <td>v{{ d.version }}</td>
                <td>{{ d.fileSize / 1024 | number: '1.0-0' }} KB</td>
                <td><span class="tag" [class]="severity(d.status)">{{ label(d.status) }}</span></td>
                <td>{{ d.createdAt | date: 'dd/MM/yyyy HH:mm' }}</td>
                <td class="actions">
                  <button type="button" class="link" (click)="detail(d)">Chi tiết</button>
                  <button type="button" class="link" (click)="open(d)">Mở file</button>
                  @if (d.status === statusFailed) {
                    <button type="button" class="link" (click)="reprocess(d)">Xử lý lại</button>
                  }
                  <button type="button" class="link danger" (click)="remove(d)">Xoá</button>
                </td>
              </tr>
              @if (selected()?.id === d.id) {
                <tr class="detail">
                  <td colspan="6">
                    Số đoạn: {{ selected()!.chunkCount }} · Đoạn OCR kém: {{ selected()!.lowConfidenceChunkCount }}
                    @if (selected()!.error) { · <span class="error">Lỗi: {{ selected()!.error }}</span> }
                  </td>
                </tr>
              }
            } @empty {
              <tr><td colspan="6" class="muted">Chưa có tài liệu.</td></tr>
            }
          </tbody>
        </table>

        <div class="row end">
          <span class="muted">{{ total() }} tài liệu · Trang {{ page() }}/{{ pages() }}</span>
          <button type="button" class="btn secondary" [disabled]="page() <= 1" (click)="go(page() - 1)">Trước</button>
          <button type="button" class="btn secondary" [disabled]="page() >= pages()" (click)="go(page() + 1)">Sau</button>
        </div>
      </div>
      }
    </div>
  `,
  styles: `
    .seg { display: inline-flex; background: var(--kv-surface); border: 1px solid var(--kv-border); border-radius: 999px; padding: .2rem; margin-bottom: 1rem; }
    .seg button { border: 0; background: none; font: inherit; color: var(--kv-muted); padding: .4rem 1rem; border-radius: 999px; cursor: pointer; display: inline-flex; gap: .4rem; align-items: center; }
    .seg button.on { background: var(--kv-primary); color: #fff; box-shadow: 0 2px 8px rgba(79, 70, 229, .3); }
  `,
})
export class DocumentsPage implements OnInit {
  private readonly api = inject(ApiService);
  protected readonly isAdmin = inject(AuthService).isAdmin;
  private static readonly PageSize = 20;

  /** Mặc định ai cũng xem cây; quản trị viên có thêm chế độ quản lý (bảng + tải lên). */
  protected readonly view = signal<'tree' | 'table'>('tree');

  protected readonly statuses = [0, 1, 2, 3];
  protected readonly statusFailed = DocumentStatus.Failed;
  protected readonly items = signal<DocumentListItem[]>([]);
  protected readonly total = signal(0);
  protected readonly page = signal(1);
  protected readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / DocumentsPage.PageSize)));
  protected readonly title = signal('');
  protected readonly status = signal<DocumentStatus | null>(null);
  protected readonly selected = signal<DocumentDetail | null>(null);

  protected readonly picked = signal<File | null>(null);
  protected readonly acl = signal('');
  protected readonly uploading = signal(false);
  protected readonly message = signal('');
  protected readonly error = signal('');

  ngOnInit(): void {
    // Cây tự tải dữ liệu; bảng quản lý chỉ tải khi quản trị viên chuyển sang.
  }

  protected setView(v: 'tree' | 'table'): void {
    this.view.set(v);
    if (v === 'table') void this.reload(true);
  }

  protected label(s: number): string { return STATUS_LABEL[s] ?? String(s); }
  protected severity(s: number) { return STATUS_SEVERITY[s] ?? 'secondary'; }

  protected async reload(resetPage: boolean): Promise<void> {
    if (resetPage) this.page.set(1);
    this.error.set('');
    try {
      const r = await this.api.listDocuments({
        status: this.status(), title: this.title(), page: this.page(), pageSize: DocumentsPage.PageSize,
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

  protected async upload(input: HTMLInputElement): Promise<void> {
    const file = this.picked();
    if (!file) return;
    this.uploading.set(true);
    this.message.set('');
    this.error.set('');
    try {
      const principals = this.acl().split(',').map(p => p.trim()).filter(Boolean);
      const r = await this.api.uploadDocument(file, principals);
      this.message.set(r.alreadyExisted
        ? 'Tài liệu này đã có trong kho (cùng nội dung), không tạo bản mới.'
        : `Đã nhận tài liệu (phiên bản ${r.version}), đang xử lý nền.`);
      input.value = '';
      this.picked.set(null);
      await this.reload(true);
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.uploading.set(false);
    }
  }

  protected async detail(d: DocumentListItem): Promise<void> {
    if (this.selected()?.id === d.id) { this.selected.set(null); return; }
    try {
      this.selected.set(await this.api.getDocument(d.id));
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async reprocess(d: DocumentListItem): Promise<void> {
    this.message.set('');
    this.error.set('');
    try {
      await this.api.reprocessDocument(d.id);
      this.message.set(`Đã đưa "${d.title}" vào hàng đợi xử lý lại.`);
      this.selected.set(null);
      await this.reload(false);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async remove(d: DocumentListItem): Promise<void> {
    if (!confirm(`Xoá tài liệu "${d.title}"? Tài liệu sẽ biến khỏi tìm kiếm và hỏi đáp.`)) return;
    this.message.set('');
    this.error.set('');
    try {
      await this.api.deleteDocument(d.id);
      this.message.set(`Đã xoá "${d.title}".`);
      this.selected.set(null);
      await this.reload(false);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async open(d: DocumentListItem): Promise<void> {
    try {
      await this.api.openDocument(d.id);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }
}
