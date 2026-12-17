import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { plain } from '../../core/doc-tree-rows';
import { DocumentAclEntry, LibraryDocument, LibraryFolder, LibraryTree } from '../../core/models';

/** Mọi người đã đăng nhập của tenant; gán principal này nghĩa là dùng chung cho cả tenant. */
const EVERYONE = 'all:tenant';
const UNFILED = -1;
const STATUS_LABEL: Record<number, string> = { 0: 'Chờ xử lý', 1: 'Đang xử lý', 3: 'Lỗi' };
const SOURCE_LABEL: Record<number, string> = { 0: 'Thủ công', 1: 'Từ nguồn', 2: 'Được chia sẻ', 3: 'Kế thừa từ thư mục' };

type Row =
  | { kind: 'folder'; folder: LibraryFolder; depth: number; open: boolean; count: number }
  | { kind: 'unfiled'; depth: number; open: boolean; count: number }
  | { kind: 'doc'; doc: LibraryDocument; depth: number };

@Component({
  selector: 'app-library',
  imports: [FormsModule],
  template: `
    <div class="bar">
      <div class="search">
        <i class="pi pi-search"></i>
        <input type="search" placeholder="Tìm tài liệu theo tên..." [value]="q()" (input)="q.set($any($event.target).value)" aria-label="Tìm tài liệu" />
      </div>
      <div class="tools">
        @if (isAdmin()) {
          <button type="button" class="link" (click)="startCreate(null)"><i class="pi pi-plus"></i> Tạo kho</button>
        }
        <button type="button" class="icon" (click)="reload()" title="Làm mới" aria-label="Làm mới"><i class="pi pi-refresh"></i></button>
      </div>
    </div>

    @if (message()) { <p class="ok">{{ message() }}</p> }
    @if (error()) { <p class="error">{{ error() }}</p> }
    @if (tree()?.truncated) { <p class="muted">Chỉ hiện {{ tree()!.documents.length }} tài liệu đầu tiên.</p> }

    @if (creating(); as c) {
      <form class="card panel" (ngSubmit)="create()">
        <h2>{{ c.parentId === null ? 'Tạo kho mới' : 'Tạo thư mục con trong "' + nameOf(c.parentId) + '"' }}</h2>
        <input name="folderName" [(ngModel)]="newName" placeholder="Tên (không chứa dấu /)" aria-label="Tên thư mục" maxlength="200" required />
        <div class="actions"><button type="submit" [disabled]="!newName.trim()">Tạo</button><button type="button" class="link" (click)="creating.set(null)">Huỷ</button></div>
      </form>
    }

    @if (editFolder(); as f) {
      <div class="card panel">
        <h2>Quyền xem của "{{ f.name }}"</h2>
        <p class="muted">Áp dụng cho mọi tài liệu và thư mục con bên trong. Mỗi principal một dòng, ví dụ <code>dept:ke-toan</code>, <code>user:an</code>.</p>
        <textarea rows="4" [(ngModel)]="aclText" name="aclText" aria-label="Danh sách principal"></textarea>
        <label class="check"><input type="checkbox" [(ngModel)]="everyone" name="everyone" /> Dùng chung cho mọi người đã đăng nhập của hệ thống (<code>${EVERYONE}</code>)</label>
        @if (everyone) { <p class="warn">Mọi người trong tenant sẽ xem được toàn bộ tài liệu trong "{{ f.name }}".</p> }
        <div class="actions"><button type="button" (click)="saveFolderAcl(f)">Lưu quyền</button><button type="button" class="link" (click)="editFolder.set(null)">Đóng</button></div>
      </div>
    }

    @if (selectedDoc(); as d) {
      <div class="card panel">
        <h2>{{ d.title }}</h2>
        <p class="muted">Những ai đang xem được tài liệu này:</p>
        <ul class="acl">
          @for (e of acl(); track e.principal) {
            <li>
              <code>{{ e.principal }}</code><span class="tag">{{ sourceLabel(e.source) }}</span>
              @if (e.source === 2 && isAdmin()) { <button type="button" class="link danger" (click)="unshare(d, e.principal)">Thu hồi</button> }
            </li>
          } @empty { <li class="muted">Chưa ai (chỉ quản trị viên xem được).</li> }
        </ul>
        @if (isAdmin()) {
          <div class="share">
            <input name="shareTo" [(ngModel)]="shareTo" placeholder="Chia sẻ thêm cho, ví dụ user:an hoặc dept:ke-toan (cách nhau bằng dấu phẩy)" aria-label="Chia sẻ cho" />
            <button type="button" (click)="share(d)" [disabled]="!shareTo.trim()">Chia sẻ</button>
          </div>
          <p class="muted">Chia sẻ chỉ thêm quyền xem cho đúng người hoặc phòng được nêu; không công khai và không bớt quyền của ai.</p>
          <div class="share">
            <select name="moveTo" [(ngModel)]="moveTo" aria-label="Chuyển tới">
              <option [ngValue]="null">(Chưa phân loại)</option>
              @for (f of allFolders(); track f.id) { <option [ngValue]="f.id">{{ f.path }}</option> }
            </select>
            <button type="button" (click)="move(d)">Chuyển tài liệu</button>
          </div>
        }
        <div class="actions">
          <button type="button" (click)="openFile(d)"><i class="pi pi-external-link"></i> Mở</button>
          <button type="button" class="link" (click)="selectedDoc.set(null)">Đóng</button>
        </div>
      </div>
    }

    <div class="tree" role="tree">
      @for (r of rows(); track key(r)) {
        @switch (r.kind) {
          @case ('folder') {
            <div class="row folder" role="treeitem" [attr.aria-expanded]="r.open" [style.--d]="r.depth">
              <button type="button" class="caret" (click)="toggle(r.folder.id)" [attr.aria-label]="r.open ? 'Thu gọn' : 'Mở rộng'">
                <i class="pi" [class.pi-chevron-down]="r.open" [class.pi-chevron-right]="!r.open"></i>
              </button>
              <span class="ico"><i class="pi" [class.pi-folder-open]="r.open" [class.pi-folder]="!r.open"></i></span>
              <button type="button" class="name" (click)="toggle(r.folder.id)">{{ r.folder.name }}</button>
              <span class="count">{{ r.count }}</span>
              @if (isAdmin()) {
                <span class="row-actions">
                  <button type="button" class="open" (click)="startCreate(r.folder.id)" title="Tạo thư mục con"><i class="pi pi-plus"></i></button>
                  <button type="button" class="open" (click)="openFolderAcl(r.folder)" title="Quyền xem"><i class="pi pi-lock"></i></button>
                </span>
              }
            </div>
          }
          @case ('unfiled') {
            <div class="row folder" role="treeitem" [attr.aria-expanded]="r.open" [style.--d]="r.depth">
              <button type="button" class="caret" (click)="toggle(${UNFILED})" [attr.aria-label]="r.open ? 'Thu gọn' : 'Mở rộng'">
                <i class="pi" [class.pi-chevron-down]="r.open" [class.pi-chevron-right]="!r.open"></i>
              </button>
              <span class="ico"><i class="pi pi-inbox"></i></span>
              <button type="button" class="name" (click)="toggle(${UNFILED})">Chưa phân loại</button>
              <span class="count">{{ r.count }}</span>
            </div>
          }
          @case ('doc') {
            <div class="row doc" role="treeitem" [style.--d]="r.depth">
              <span class="ico doc-ico"><i class="pi pi-file"></i></span>
              <button type="button" class="name" (click)="select(r.doc)" [title]="r.doc.title">{{ r.doc.title }}</button>
              @if (statusLabel(r.doc.status); as s) { <span class="tag warn">{{ s }}</span> }
              <span class="ver">v{{ r.doc.version }}</span>
              <button type="button" class="open" (click)="select(r.doc)"><i class="pi pi-share-alt"></i> Chi tiết</button>
            </div>
          }
        }
      } @empty {
        <div class="empty">
          <i class="pi pi-folder-open"></i>
          <p>{{ q() ? 'Không có tài liệu nào khớp "' + q() + '".' : 'Chưa có kho hay tài liệu nào bạn được xem.' }}</p>
        </div>
      }
    </div>
  `,
  styles: `
    :host { display: block; }
    .bar { display: flex; gap: 1rem; align-items: center; flex-wrap: wrap; margin-bottom: 1rem; }
    .search { position: relative; flex: 1 1 18rem; max-width: 26rem; }
    .search i { position: absolute; left: .85rem; top: 50%; transform: translateY(-50%); color: var(--kv-muted); }
    .search input { width: 100%; padding-left: 2.4rem; border-radius: 999px; }
    .tools { display: flex; gap: .5rem; margin-left: auto; align-items: center; }
    .icon { border: 1px solid var(--kv-border); background: var(--kv-surface); color: var(--kv-muted); width: 2.1rem; height: 2.1rem; border-radius: 10px; cursor: pointer; }
    .icon:hover { color: var(--kv-primary); background: var(--kv-primary-soft); }
    .panel { margin-bottom: 1rem; display: grid; gap: .6rem; }
    .panel h2 { margin: 0; }
    .panel textarea, .panel input:not([type='checkbox']), .panel select { width: 100%; }
    .check { display: flex; gap: .5rem; align-items: center; }
    .warn { color: #b25e09; background: #fff4e0; border-radius: 8px; padding: .4rem .7rem; margin: 0; }
    .actions, .share { display: flex; gap: .5rem; align-items: center; }
    .share input, .share select { flex: 1 1 auto; }
    .acl { list-style: none; margin: 0; padding: 0; display: grid; gap: .3rem; }
    .acl li { display: flex; gap: .6rem; align-items: center; }
    .tag { background: var(--kv-bg); color: var(--kv-muted); border-radius: 999px; padding: .05rem .6rem; font-size: .78rem; }
    .tag.warn { background: #fff4e0; color: #b25e09; }

    .tree { background: var(--kv-surface); border: 1px solid var(--kv-border); border-radius: var(--kv-radius); box-shadow: var(--kv-shadow); padding: .5rem; }
    .row { --indent: 1.5rem; display: flex; align-items: center; gap: .6rem; min-height: 2.6rem; border-radius: 10px; padding: .15rem .6rem .15rem calc(.4rem + var(--d) * var(--indent)); }
    .row:hover { background: var(--kv-bg); }
    .caret { border: 0; background: none; color: var(--kv-muted); width: 1.4rem; height: 1.4rem; border-radius: 6px; cursor: pointer; padding: 0; font-size: .75rem; }
    .caret:hover { background: var(--kv-primary-soft); color: var(--kv-primary); }
    .ico { display: inline-grid; place-items: center; width: 2rem; height: 2rem; border-radius: 9px; flex: none; font-size: .95rem; background: var(--kv-primary-soft); color: var(--kv-primary); }
    .doc-ico { background: var(--kv-bg); color: var(--kv-muted); margin-left: 1.4rem; width: 1.8rem; height: 1.8rem; }
    .name { border: 0; background: none; text-align: left; font: inherit; color: var(--kv-text); cursor: pointer; padding: 0; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .folder .name { font-weight: 650; flex: 0 1 auto; }
    .doc .name { flex: 1 1 auto; }
    .doc .name:hover { color: var(--kv-primary); text-decoration: underline; }
    .count { background: var(--kv-primary-soft); color: var(--kv-primary); border-radius: 999px; padding: .05rem .6rem; font-size: .78rem; font-weight: 650; }
    .ver { color: var(--kv-muted); font-size: .8rem; }
    .row-actions { display: flex; gap: .15rem; margin-left: auto; }
    .open { border: 0; background: none; color: var(--kv-primary); font: inherit; font-size: .85rem; border-radius: 8px; padding: .25rem .6rem; cursor: pointer; opacity: 0; }
    .row:hover .open, .open:focus-visible { opacity: 1; }
    .open:hover { background: var(--kv-primary-soft); }
    .empty { text-align: center; color: var(--kv-muted); padding: 2.5rem 1rem; }
    .empty i { font-size: 2rem; }
  `,
})
export class LibraryPage implements OnInit {
  private readonly api = inject(ApiService);

  protected readonly isAdmin = inject(AuthService).isAdmin;
  protected readonly tree = signal<LibraryTree | null>(null);
  protected readonly collapsed = signal<Set<number>>(new Set());
  protected readonly q = signal('');
  protected readonly message = signal('');
  protected readonly error = signal('');

  protected readonly creating = signal<{ parentId: number | null } | null>(null);
  protected newName = '';
  protected readonly editFolder = signal<LibraryFolder | null>(null);
  protected aclText = '';
  protected everyone = false;
  protected readonly selectedDoc = signal<LibraryDocument | null>(null);
  protected readonly acl = signal<DocumentAclEntry[]>([]);
  protected shareTo = '';
  protected moveTo: number | null = null;

  /** Tất cả thư mục kèm đường dẫn đầy đủ, dùng cho ô "Chuyển tới". */
  protected readonly allFolders = computed(() => {
    const folders = this.tree()?.folders ?? [];
    const byId = new Map(folders.map(f => [f.id, f]));
    const path = (f: LibraryFolder): string => (f.parentId !== null && byId.has(f.parentId) ? path(byId.get(f.parentId)!) + ' / ' : '') + f.name;
    return folders.map(f => ({ id: f.id, path: path(f) })).sort((a, b) => a.path.localeCompare(b.path, 'vi'));
  });

  protected readonly rows = computed<Row[]>(() => this.buildRows());

  ngOnInit(): void {
    void this.reload();
  }

  protected statusLabel(s: number): string | null { return STATUS_LABEL[s] ?? null; }
  protected sourceLabel(s: number): string { return SOURCE_LABEL[s] ?? String(s); }
  protected nameOf(id: number | null): string { return this.tree()?.folders.find(f => f.id === id)?.name ?? ''; }

  protected key(r: Row): string {
    return r.kind === 'folder' ? `f${r.folder.id}` : r.kind === 'unfiled' ? 'unfiled' : `d${r.doc.id}`;
  }

  private buildRows(): Row[] {
    const t = this.tree();
    if (!t) return [];
    const needle = plain(this.q().trim());
    const searching = needle.length > 0;
    const docs = searching ? t.documents.filter(d => plain(d.title).includes(needle)) : t.documents;

    const children = new Map<number | null, LibraryFolder[]>();
    for (const f of t.folders) children.set(f.parentId, [...(children.get(f.parentId) ?? []), f]);
    const docsIn = (id: number | null) => docs.filter(d => (d.folderId ?? null) === id);
    const countUnder = (id: number): number => docsIn(id).length + (children.get(id) ?? []).reduce((n, c) => n + countUnder(c.id), 0);

    const out: Row[] = [];
    const add = (f: LibraryFolder, depth: number) => {
      const count = countUnder(f.id);
      if (searching && count === 0) return;
      const open = searching || !this.collapsed().has(f.id);
      out.push({ kind: 'folder', folder: f, depth, open, count });
      if (!open) return;
      (children.get(f.id) ?? []).forEach(c => add(c, depth + 1));
      docsIn(f.id).forEach(doc => out.push({ kind: 'doc', doc, depth: depth + 1 }));
    };
    (children.get(null) ?? []).forEach(f => add(f, 0));

    const unfiled = docsIn(null);
    if (unfiled.length > 0) {
      const open = searching || !this.collapsed().has(UNFILED);
      out.push({ kind: 'unfiled', depth: 0, open, count: unfiled.length });
      if (open) unfiled.forEach(doc => out.push({ kind: 'doc', doc, depth: 1 }));
    }
    return out;
  }

  protected async reload(): Promise<void> {
    this.error.set('');
    try {
      this.tree.set(await this.api.getLibraryTree());
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected toggle(id: number): void {
    const next = new Set(this.collapsed());
    if (!next.delete(id)) next.add(id);
    this.collapsed.set(next);
  }

  protected startCreate(parentId: number | null): void {
    this.newName = '';
    this.editFolder.set(null);
    this.creating.set({ parentId });
  }

  protected async create(): Promise<void> {
    const parentId = this.creating()?.parentId ?? null;
    await this.run(async () => {
      await this.api.createFolder(parentId, this.newName.trim());
      this.creating.set(null);
      this.message.set('Đã tạo.');
      await this.reload();
    });
  }

  protected openFolderAcl(f: LibraryFolder): void {
    this.creating.set(null);
    this.everyone = f.acl.includes(EVERYONE);
    this.aclText = f.acl.filter(p => p !== EVERYONE).join('\n');
    this.editFolder.set(f);
  }

  protected async saveFolderAcl(f: LibraryFolder): Promise<void> {
    const principals = this.aclText.split(/[\n,]/).map(p => p.trim()).filter(Boolean);
    if (this.everyone) principals.push(EVERYONE);
    await this.run(async () => {
      await this.api.setFolderAcl(f.id, principals, this.everyone);
      this.editFolder.set(null);
      this.message.set('Đã lưu quyền; các tài liệu bên dưới được tính lại quyền xem.');
      await this.reload();
    });
  }

  protected async select(d: LibraryDocument): Promise<void> {
    this.message.set('');
    this.shareTo = '';
    this.moveTo = d.folderId;
    this.selectedDoc.set(d);
    this.acl.set([]);
    if (this.isAdmin()) await this.run(async () => this.acl.set(await this.api.getDocumentAcl(d.id)));
  }

  protected async share(d: LibraryDocument): Promise<void> {
    const principals = this.shareTo.split(/[\n,]/).map(p => p.trim()).filter(Boolean);
    const everyone = principals.includes(EVERYONE);
    if (everyone && !confirm('Chia sẻ cho mọi người đã đăng nhập của hệ thống? Tài liệu sẽ không còn riêng tư.')) return;
    await this.run(async () => {
      await this.api.shareDocument(d.id, principals, everyone);
      this.shareTo = '';
      this.message.set('Đã chia sẻ.');
      this.acl.set(await this.api.getDocumentAcl(d.id));
    });
  }

  protected async unshare(d: LibraryDocument, principal: string): Promise<void> {
    await this.run(async () => {
      await this.api.unshareDocument(d.id, [principal]);
      this.message.set('Đã thu hồi.');
      this.acl.set(await this.api.getDocumentAcl(d.id));
    });
  }

  protected async move(d: LibraryDocument): Promise<void> {
    await this.run(async () => {
      await this.api.moveDocument(d.id, this.moveTo);
      this.selectedDoc.set(null);
      this.message.set('Đã chuyển tài liệu; quyền kế thừa đổi theo thư mục mới.');
      await this.reload();
    });
  }

  protected async openFile(d: LibraryDocument): Promise<void> {
    await this.run(() => this.api.openDocument(d.id));
  }

  private async run(action: () => Promise<unknown>): Promise<void> {
    this.error.set('');
    try {
      await action();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }
}
