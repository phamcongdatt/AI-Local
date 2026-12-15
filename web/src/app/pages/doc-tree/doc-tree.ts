import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ApiService, errorMessage } from '../../core/api.service';
import { DocumentTree, DocumentTreeItem, DocumentTreeNode } from '../../core/models';

type Row =
  | { kind: 'dept'; key: string; name: string; depth: number; count: number; open: boolean; empty: boolean }
  | { kind: 'doc'; key: string; depth: number; doc: DocumentTreeItem };

const UNGROUPED = '__ungrouped__';
const STATUS_LABEL: Record<number, string> = { 0: 'Chờ xử lý', 1: 'Đang xử lý', 3: 'Lỗi' };

/** Bỏ dấu + chữ thường để tìm không phân biệt dấu. */
const plain = (s: string) => s.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/gi, 'd').toLowerCase();

@Component({
  selector: 'app-doc-tree',
  template: `
    <div class="bar">
      <div class="search">
        <i class="pi pi-search"></i>
        <input type="search" placeholder="Tìm tài liệu theo tên..." [value]="q()" (input)="q.set($any($event.target).value)" aria-label="Tìm tài liệu" />
      </div>
      <div class="stats muted">
        <span><b>{{ deptCount() }}</b> phòng ban</span><span><b>{{ docCount() }}</b> tài liệu</span>
      </div>
      <div class="tools">
        <button type="button" class="icon" (click)="expandAll(true)" title="Mở hết" aria-label="Mở hết"><i class="pi pi-angle-double-down"></i></button>
        <button type="button" class="icon" (click)="expandAll(false)" title="Thu gọn" aria-label="Thu gọn"><i class="pi pi-angle-double-up"></i></button>
        <button type="button" class="icon" (click)="reload()" title="Làm mới" aria-label="Làm mới"><i class="pi pi-refresh"></i></button>
      </div>
    </div>

    @if (error()) { <p class="error">{{ error() }}</p> }
    @if (tree()?.truncated) { <p class="muted">Chỉ hiện {{ tree()!.documents.length }} tài liệu đầu tiên.</p> }

    <div class="tree" role="tree">
      @for (r of rows(); track r.key) {
        @if (r.kind === 'dept') {
          <div class="row dept" role="treeitem" [attr.aria-expanded]="r.open" [style.--d]="r.depth">
            <button type="button" class="caret" (click)="toggle(r.key)" [attr.aria-label]="r.open ? 'Thu gọn' : 'Mở rộng'">
              <i class="pi" [class.pi-chevron-down]="r.open" [class.pi-chevron-right]="!r.open"></i>
            </button>
            <span class="ico dept-ico"><i class="pi" [class.pi-sitemap]="r.key !== '${UNGROUPED}'" [class.pi-inbox]="r.key === '${UNGROUPED}'"></i></span>
            <button type="button" class="name" (click)="toggle(r.key)">{{ r.name }}</button>
            <span class="count">{{ r.count }}</span>
          </div>
        } @else {
          <div class="row doc" role="treeitem" [style.--d]="r.depth">
            <span class="ico doc-ico"><i class="pi pi-file"></i></span>
            <button type="button" class="name" (click)="open(r.doc)" [title]="r.doc.title">{{ r.doc.title }}</button>
            @if (statusLabel(r.doc.status); as s) { <span class="tag warn">{{ s }}</span> }
            <span class="ver">v{{ r.doc.version }}</span>
            <button type="button" class="open" (click)="open(r.doc)"><i class="pi pi-external-link"></i> Mở</button>
          </div>
        }
      } @empty {
        <div class="empty">
          <i class="pi pi-folder-open"></i>
          <p>{{ q() ? 'Không có tài liệu nào khớp "' + q() + '".' : 'Chưa có tài liệu nào bạn được xem.' }}</p>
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
    .stats { display: flex; gap: 1rem; margin-left: auto; }
    .stats b { color: var(--kv-text); }
    .tools { display: flex; gap: .25rem; }
    .icon { border: 1px solid var(--kv-border); background: var(--kv-surface); color: var(--kv-muted); width: 2.1rem; height: 2.1rem; border-radius: 10px; cursor: pointer; }
    .icon:hover { color: var(--kv-primary); background: var(--kv-primary-soft); }

    .tree { background: var(--kv-surface); border: 1px solid var(--kv-border); border-radius: var(--kv-radius); box-shadow: var(--kv-shadow); padding: .5rem; }
    .row {
      --indent: 1.5rem;
      display: flex; align-items: center; gap: .6rem; min-height: 2.6rem; border-radius: 10px;
      padding: .15rem .6rem .15rem calc(.4rem + var(--d) * var(--indent));
    }
    .row:hover { background: var(--kv-bg); }

    .caret { border: 0; background: none; color: var(--kv-muted); width: 1.4rem; height: 1.4rem; border-radius: 6px; cursor: pointer; padding: 0; font-size: .75rem; }
    .caret:hover { background: var(--kv-primary-soft); color: var(--kv-primary); }
    .ico { display: inline-grid; place-items: center; width: 2rem; height: 2rem; border-radius: 9px; flex: none; font-size: .95rem; }
    .dept-ico { background: var(--kv-primary-soft); color: var(--kv-primary); }
    .doc-ico { background: var(--kv-bg); color: var(--kv-muted); margin-left: 1.4rem; width: 1.8rem; height: 1.8rem; }

    .name { border: 0; background: none; text-align: left; font: inherit; color: var(--kv-text); cursor: pointer; padding: 0; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .dept .name { font-weight: 650; }
    .doc .name { flex: 1 1 auto; }
    .doc .name:hover { color: var(--kv-primary); text-decoration: underline; }
    .dept .name { flex: 0 1 auto; }
    .count { background: var(--kv-primary-soft); color: var(--kv-primary); border-radius: 999px; padding: .05rem .6rem; font-size: .78rem; font-weight: 650; }
    .ver { color: var(--kv-muted); font-size: .8rem; }
    .tag.warn { background: #fff4e0; color: #b25e09; }
    .open { border: 0; background: none; color: var(--kv-primary); font: inherit; font-size: .85rem; border-radius: 8px; padding: .25rem .6rem; cursor: pointer; opacity: 0; }
    .row:hover .open, .open:focus-visible { opacity: 1; }
    .open:hover { background: var(--kv-primary-soft); }

    .empty { text-align: center; color: var(--kv-muted); padding: 2.5rem 1rem; }
    .empty i { font-size: 2rem; }
  `,
})
export class DocTreePage implements OnInit {
  private readonly api = inject(ApiService);

  protected readonly tree = signal<DocumentTree | null>(null);
  protected readonly collapsed = signal<Set<string>>(new Set());
  protected readonly q = signal('');
  protected readonly error = signal('');

  protected readonly deptCount = computed(() => this.tree()?.nodes.length ?? 0);
  protected readonly docCount = computed(() => this.tree()?.documents.length ?? 0);

  protected readonly rows = computed<Row[]>(() => {
    const t = this.tree();
    if (!t) return [];
    const needle = plain(this.q().trim());
    const searching = needle.length > 0;
    const closed = this.collapsed();

    const docs = searching ? t.documents.filter(d => plain(d.title).includes(needle)) : t.documents;
    const children = new Map<string | null, DocumentTreeNode[]>();
    for (const n of t.nodes) children.set(n.parentPrincipal, [...(children.get(n.parentPrincipal) ?? []), n]);

    const docsOf = (key: string) => docs.filter(d => key === UNGROUPED ? d.departments.length === 0 : d.departments.includes(key));
    const countUnder = (key: string): number => {
      const ids = new Set<number>();
      const walk = (k: string) => { docsOf(k).forEach(d => ids.add(d.id)); (children.get(k) ?? []).forEach(c => walk(c.principal)); };
      walk(key);
      return ids.size;
    };

    const out: Row[] = [];
    const add = (key: string, name: string, depth: number) => {
      const count = key === UNGROUPED ? docsOf(key).length : countUnder(key);
      if (searching && count === 0) return; // đang tìm: ẩn nhánh không có kết quả
      const open = searching || !closed.has(key);
      out.push({ kind: 'dept', key, name, depth, count, open, empty: count === 0 });
      if (!open) return;
      (children.get(key) ?? []).forEach(c => add(c.principal, c.name, depth + 1));
      docsOf(key).forEach(d => out.push({ kind: 'doc', key: `${key}#${d.id}`, depth: depth + 1, doc: d }));
    };
    (children.get(null) ?? []).forEach(n => add(n.principal, n.name, 0));
    if (docsOf(UNGROUPED).length > 0) add(UNGROUPED, 'Chưa phân phòng ban', 0);
    return out;
  });

  ngOnInit(): void {
    void this.reload();
  }

  protected statusLabel(s: number): string | null { return STATUS_LABEL[s] ?? null; }

  protected async reload(): Promise<void> {
    this.error.set('');
    try {
      this.tree.set(await this.api.getDocumentTree());
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected toggle(key: string): void {
    const next = new Set(this.collapsed());
    if (!next.delete(key)) next.add(key);
    this.collapsed.set(next);
  }

  protected expandAll(open: boolean): void {
    this.collapsed.set(open ? new Set() : new Set([...(this.tree()?.nodes.map(n => n.principal) ?? []), UNGROUPED]));
  }

  protected async open(d: DocumentTreeItem): Promise<void> {
    try {
      await this.api.openDocument(d.id);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }
}
