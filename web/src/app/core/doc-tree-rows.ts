import { DocumentTree, DocumentTreeItem, DocumentTreeNode } from './models';

export type TreeRow =
  | { kind: 'dept'; key: string; name: string; depth: number; count: number; open: boolean; empty: boolean }
  | { kind: 'doc'; key: string; depth: number; doc: DocumentTreeItem };

export const UNGROUPED = '__ungrouped__';

/** Bỏ dấu + chữ thường để tìm không phân biệt dấu. */
export const plain = (s: string) => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/gi, 'd').toLowerCase();

/** Dựng danh sách hàng phẳng của cây phòng ban; đang tìm thì ẩn nhánh không có kết quả và mở hết. */
export function buildTreeRows(t: DocumentTree | null, query: string, closed: ReadonlySet<string>): TreeRow[] {
  if (!t) return [];
  const needle = plain(query.trim());
  const searching = needle.length > 0;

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

  const out: TreeRow[] = [];
  const add = (key: string, name: string, depth: number) => {
    const count = key === UNGROUPED ? docsOf(key).length : countUnder(key);
    if (searching && count === 0) return;
    const open = searching || !closed.has(key);
    out.push({ kind: 'dept', key, name, depth, count, open, empty: count === 0 });
    if (!open) return;
    (children.get(key) ?? []).forEach(c => add(c.principal, c.name, depth + 1));
    docsOf(key).forEach(d => out.push({ kind: 'doc', key: `${key}#${d.id}`, depth: depth + 1, doc: d }));
  };
  (children.get(null) ?? []).forEach(n => add(n.principal, n.name, 0));
  if (docsOf(UNGROUPED).length > 0) add(UNGROUPED, 'Chưa phân phòng ban', 0);
  return out;
}
