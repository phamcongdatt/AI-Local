import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { DocTreePage } from '../doc-tree/doc-tree';
import { LibraryPage } from '../library/library';
import { DocumentDetail, DocumentListItem, DocumentStatus, DocumentVersion, TrashList } from '../../core/models';

const STATUS_LABEL: Record<number, string> = { 0: 'Chờ xử lý', 1: 'Đang xử lý', 2: 'Hoàn tất', 3: 'Lỗi' };
const STATUS_SEVERITY: Record<number, 'secondary' | 'info' | 'success' | 'danger'> = { 0: 'secondary', 1: 'info', 2: 'success', 3: 'danger' };

@Component({
  selector: 'app-documents',
  imports: [FormsModule, DatePipe, DecimalPipe, DocTreePage, LibraryPage],
  template: `
    <div class="page">
      <div class="page-head"><h1>Tài liệu</h1><p class="muted">Tài liệu theo phòng ban; bạn chỉ thấy phần mình có quyền xem.</p></div>

      <div class="seg" role="tablist">
        <button type="button" role="tab" [class.on]="view() === 'tree'" [attr.aria-selected]="view() === 'tree'" (click)="setView('tree')"><i class="pi pi-sitemap"></i> Theo phòng ban</button>
        <button type="button" role="tab" [class.on]="view() === 'library'" [attr.aria-selected]="view() === 'library'" (click)="setView('library')"><i class="pi pi-folder"></i> Kho tài liệu</button>
        @if (isAdmin()) {
          <button type="button" role="tab" [class.on]="view() === 'table'" [attr.aria-selected]="view() === 'table'" (click)="setView('table')"><i class="pi pi-cog"></i> Quản lý</button>
        }
        @if (canApprove()) {
          <button type="button" role="tab" [class.on]="view() === 'trash'" [attr.aria-selected]="view() === 'trash'" (click)="setView('trash')"><i class="pi pi-trash"></i> Thùng rác</button>
        }
      </div>

      @if (view() === 'tree') {
        <app-doc-tree />
      } @else if (view() === 'library') {
        <app-library />
      } @else if (view() === 'trash') {
        @if (message()) { <p class="ok">{{ message() }}</p> }
        @if (error()) { <p class="error">{{ error() }}</p> }
        <div class="card">
          <h2>Yêu cầu xoá chờ duyệt</h2>
          <p class="muted">Tài liệu vẫn dùng bình thường cho tới khi được duyệt. Người gửi yêu cầu không tự duyệt được, chỉ rút lại được.</p>
          <table>
            <thead><tr><th>Tài liệu</th><th>Người yêu cầu</th><th>Lý do</th><th>Ngày</th><th></th></tr></thead>
            <tbody>
              @for (t of trash().pending; track t.id) {
                <tr>
                  <td>{{ t.title }} <span class="muted">v{{ t.version }}</span></td>
                  <td>{{ t.requestedBy }}</td>
                  <td>{{ t.reason }}</td>
                  <td>{{ t.requestedAt | date: 'dd/MM/yyyy HH:mm' }}</td>
                  <td class="actions">
                    <button type="button" class="link" [disabled]="t.requestedBy === userKey()" (click)="decide(t.id, true, t.title)">Duyệt xoá</button>
                    <button type="button" class="link" (click)="decide(t.id, false, t.title)">Từ chối</button>
                  </td>
                </tr>
              } @empty {
                <tr><td colspan="5" class="muted">Không có yêu cầu nào đang chờ.</td></tr>
              }
            </tbody>
          </table>
        </div>

        <div class="card">
          <h2>Thùng rác</h2>
          <p class="muted">Tài liệu ở đây không còn xuất hiện ở tìm kiếm và hỏi đáp, và bị xoá vĩnh viễn sau 30 ngày nếu không khôi phục.</p>
          <table>
            <thead><tr><th>Tài liệu</th><th>Người duyệt</th><th>Vào thùng rác</th><th>Xoá vĩnh viễn</th><th></th></tr></thead>
            <tbody>
              @for (t of trash().trashed; track t.id) {
                <tr>
                  <td>{{ t.title }} <span class="muted">v{{ t.version }}@if (t.versionCount > 1) { · {{ t.versionCount }} phiên bản }</span>
                    @if (t.reason) { <div class="muted">Lý do: {{ t.reason }}</div> }</td>
                  <td>{{ t.trashedBy }}</td>
                  <td>{{ t.trashedAt | date: 'dd/MM/yyyy HH:mm' }}</td>
                  <td>{{ t.purgeAt | date: 'dd/MM/yyyy' }} <span class="muted">(còn {{ daysLeft(t.purgeAt) }} ngày)</span></td>
                  <td class="actions"><button type="button" class="link" (click)="restore(t)">Khôi phục</button></td>
                </tr>
              } @empty {
                <tr><td colspan="5" class="muted">Thùng rác trống.</td></tr>
              }
            </tbody>
          </table>
        </div>
      } @else {
      <div class="card">
        <h2>Tải lên</h2>
        <div class="row">
          <input type="file" #file accept=".pdf,.docx,.xlsx,.txt,.png,.jpg,.jpeg,.tif,.tiff" (change)="picked.set(file.files?.[0] ?? null)" />
          <input class="grow" placeholder="Quyền xem (ví dụ group:ke-toan, user:nam) — bỏ trống = không ai xem được"
                 [ngModel]="acl()" (ngModelChange)="acl.set($event)" />
          <input class="grow" placeholder="Kho/Thư mục (ví dụ Kinh doanh/Hợp đồng/2026) — bỏ trống = chưa phân loại"
                 [ngModel]="path()" (ngModelChange)="path.set($event)" />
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
                  <button type="button" class="link" (click)="toggleVersions(d)">Phiên bản</button>
                  @if (d.trashRequestedAt) {
                    <span class="tag info" [title]="d.trashReason ?? ''">Chờ duyệt xoá · {{ d.trashRequestedBy }}</span>
                  } @else {
                    <button type="button" class="link danger" (click)="requestTrash(d)">Yêu cầu xoá</button>
                  }
                </td>
              </tr>
              @if (versionsOf() === d.id) {
                <tr class="detail">
                  <td colspan="6">
                    @for (v of versions(); track v.id) {
                      <div>v{{ v.version }}@if (v.isCurrent) { <span class="tag success">hiện hành</span> }
                        · {{ v.fileSize / 1024 | number: '1.0-0' }} KB · {{ v.createdAt | date: 'dd/MM/yyyy HH:mm' }}
                        · <button type="button" class="link" (click)="openVersion(v.id)">Mở file</button></div>
                    }
                  </td>
                </tr>
              }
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
  private readonly auth = inject(AuthService);
  protected readonly isAdmin = this.auth.isAdmin;
  protected readonly canApprove = this.auth.canApproveTrash;
  protected readonly userKey = this.auth.userKey;
  private static readonly PageSize = 20;

  /** Mặc định ai cũng xem cây; quản trị viên có thêm chế độ quản lý (bảng + tải lên). */
  protected readonly view = signal<'tree' | 'library' | 'table' | 'trash'>('tree');
  protected readonly trash = signal<TrashList>({ pending: [], trashed: [] });
  protected readonly versions = signal<DocumentVersion[]>([]);
  protected readonly versionsOf = signal<number | null>(null);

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
  protected readonly path = signal('');
  protected readonly uploading = signal(false);
  protected readonly message = signal('');
  protected readonly error = signal('');

  ngOnInit(): void {
    // Cây tự tải dữ liệu; bảng quản lý chỉ tải khi quản trị viên chuyển sang.
  }

  protected setView(v: 'tree' | 'library' | 'table' | 'trash'): void {
    this.view.set(v);
    this.message.set('');
    this.error.set('');
    if (v === 'table') void this.reload(true);
    if (v === 'trash') void this.loadTrash();
  }

  protected daysLeft(purgeAt: string | null): number {
    return purgeAt ? Math.max(0, Math.ceil((new Date(purgeAt).getTime() - Date.now()) / 86_400_000)) : 0;
  }

  private async loadTrash(): Promise<void> {
    try {
      this.trash.set(await this.api.listTrash());
    } catch (e) {
      this.error.set(errorMessage(e));
    }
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
      const r = await this.api.uploadDocument(file, principals, undefined, this.path());
      this.message.set(r.alreadyExisted
        ? 'Tài liệu này đã có trong kho (cùng nội dung), không tạo bản mới.'
        : r.version > 1
          ? `Đã nhận tài liệu thành phiên bản ${r.version} của tài liệu cùng tên (bản cũ vẫn được giữ lại), đang xử lý nền.`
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

  protected async requestTrash(d: DocumentListItem): Promise<void> {
    const reason = prompt(`Lý do muốn đưa "${d.title}" vào thùng rác? Tài liệu chỉ vào thùng rác khi người có quyền duyệt.`);
    if (!reason?.trim()) return;
    this.message.set('');
    this.error.set('');
    try {
      await this.api.requestTrash(d.id, reason.trim());
      this.message.set(`Đã gửi yêu cầu xoá "${d.title}"; chờ người có quyền duyệt.`);
      this.selected.set(null);
      await this.reload(false);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async decide(id: number, approve: boolean, title: string): Promise<void> {
    if (approve && !confirm(`Duyệt đưa "${title}" (cả các phiên bản) vào thùng rác? Sau 30 ngày sẽ bị xoá vĩnh viễn nếu không khôi phục.`)) return;
    this.message.set('');
    this.error.set('');
    try {
      await (approve ? this.api.approveTrash(id) : this.api.rejectTrash(id));
      this.message.set(approve ? `Đã đưa "${title}" vào thùng rác.` : `Đã bỏ yêu cầu xoá "${title}".`);
      await this.loadTrash();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async restore(t: { id: number; title: string }): Promise<void> {
    this.message.set('');
    this.error.set('');
    try {
      await this.api.restoreDocument(t.id);
      this.message.set(`Đã khôi phục "${t.title}".`);
      await this.loadTrash();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async toggleVersions(d: DocumentListItem): Promise<void> {
    if (this.versionsOf() === d.id) { this.versionsOf.set(null); return; }
    try {
      this.versions.set(await this.api.listVersions(d.id));
      this.versionsOf.set(d.id);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async openVersion(id: number): Promise<void> {
    try {
      await this.api.openDocument(id);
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
