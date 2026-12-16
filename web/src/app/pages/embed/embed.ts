import { Component, ElementRef, HostBinding, OnDestroy, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { AnswerPart, ChatLine, answerParts, citedSources, newLine } from '../../core/chat-line';
import { buildTreeRows } from '../../core/doc-tree-rows';
import { AskSource, ChatSessionItem, DocumentTree, RelatedDocuments } from '../../core/models';

/** Thư mời nhận token từ trang cha (hệ thống khách). Chỉ tin message do chính trang cha gửi; ai được làm trang cha đã bị `frame-ancestors` quyết định ở server. */
const MSG_TOKEN = 'kv:token';
const MSG_READY = 'kv:ready';
const MSG_NEED_TOKEN = 'kv:need-token';
const TOKEN_WAIT_MS = 8000;
const HEX_COLOR = /^#?([0-9a-f]{3}|[0-9a-f]{6})$/i;

type View = 'chat' | 'history' | 'docs';

/** Trang chat gọn để nhúng vào hệ thống khác bằng iframe: hỏi đáp có nguồn, lịch sử hội thoại và cây tài liệu được phép xem. */
@Component({
  selector: 'app-embed',
  imports: [FormsModule],
  template: `
    <div class="embed">
      <nav class="tabs" role="tablist">
        <button type="button" role="tab" [class.on]="view() === 'chat'" [attr.aria-selected]="view() === 'chat'" (click)="show('chat')">Hỏi đáp</button>
        <button type="button" role="tab" [class.on]="view() === 'history'" [attr.aria-selected]="view() === 'history'" (click)="show('history')">Lịch sử</button>
        <button type="button" role="tab" [class.on]="view() === 'docs'" [attr.aria-selected]="view() === 'docs'" (click)="show('docs')">Tài liệu</button>
        <span class="grow"></span>
        @if (view() === 'chat' && lines().length) { <button type="button" class="new" (click)="newChat()">+ Mới</button> }
      </nav>

      @if (view() === 'chat') {
      <div class="scroll" #scroller>
        <div class="thread">
          @if (!lines().length) {
            <p class="muted hello">{{ ready() ? 'Hỏi bằng tiếng Việt; câu trả lời chỉ dựa trên tài liệu bạn có quyền xem và luôn kèm nguồn.' : 'Đang kết nối…' }}</p>
          }
          @for (m of lines(); track $index) {
            @if (m.role === 'user') {
              <div class="msg user"><div class="bubble">{{ m.content }}</div></div>
            } @else {
              <div class="msg bot">
                @if (m.isChat) { <div class="muted note">Trò chuyện, không dựa trên tài liệu</div> }
                <p class="answer">
                  @for (p of parts(m); track $index) {
                    {{ p.text }}@if (p.cite; as c) {<button type="button" class="cite" (click)="open(c)">[{{ c.index }}]</button>}
                  }
                  @if (m.streaming) { <span class="muted">▍</span> }
                </p>
                @for (s of cited(m); track s.chunkId) {
                  <div class="source">
                    <button type="button" class="cite" (click)="open(s)">[{{ s.index }}]</button>
                    <strong>{{ s.documentTitle }}</strong>@if (s.pageNumber) { <span class="muted"> — trang {{ s.pageNumber }}</span> }
                    @if (s.snippet) { <p class="snippet">{{ s.snippet }}</p> }
                  </div>
                }
              </div>
            }
          }
          @if (related(); as r) {
            <div class="source">
              <div class="row"><strong class="grow">Tài liệu liên quan tới file «{{ r.fileName }}»</strong>
                <button type="button" class="mini" (click)="related.set(null)" aria-label="Đóng">✕</button></div>
              <p class="muted">Tìm theo từ khoá: {{ r.keywords.join(', ') }}</p>
              @for (h of r.items; track h.chunkId) {
                <div class="hit">
                  <button type="button" class="cite" (click)="openDoc(h.documentId)">{{ h.documentTitle }}</button>
                  @if (h.pageNumber) { <span class="muted"> — trang {{ h.pageNumber }}</span> }
                  <p class="snippet">{{ h.snippet }}</p>
                </div>
              } @empty { <p class="muted">Không tìm thấy tài liệu nào bạn có quyền xem.</p> }
            </div>
          }
        </div>
      </div>

      <footer class="composer-wrap">
        @if (error()) { <p class="error">{{ error() }}</p> }
        @if (file(); as f) {
          <div class="chip"><span>📎 {{ f.name }}</span><button type="button" class="mini" (click)="file.set(null)" aria-label="Bỏ file">✕</button></div>
        }
        <div class="composer">
          <button type="button" class="mini attach" (click)="picker.click()" [disabled]="!ready() || asking()"
                  title="Đính kèm file để tìm tài liệu liên quan (PDF, Word, Excel, txt; tối đa 10 MB)" aria-label="Đính kèm file">📎</button>
          <input #picker type="file" hidden accept=".pdf,.docx,.xlsx,.txt" (change)="pickFile($event)" />
          <textarea rows="1" [ngModel]="question()" (ngModelChange)="question.set($event)" (keydown)="onKey($event)"
                    [disabled]="!ready()" placeholder="Nhập câu hỏi… (Enter để gửi)"></textarea>
          @if (asking()) {
            <button type="button" class="btn secondary" (click)="stop()">Dừng</button>
          } @else {
            <button type="button" class="btn" [disabled]="!canSubmit()" (click)="ask()">Gửi</button>
          }
        </div>
      </footer>
      } @else if (view() === 'history') {
      <div class="scroll panel">
        @if (error()) { <p class="error">{{ error() }}</p> }
        @for (c of sessions(); track c.id) {
          <div class="item" [class.active]="c.id === sessionId">
            <button type="button" class="open" (click)="openSession(c.id)" [title]="c.title">{{ c.title }}</button>
            <button type="button" class="mini" (click)="rename(c)" title="Đổi tên" aria-label="Đổi tên">✎</button>
            <button type="button" class="mini danger" (click)="remove(c)" title="Xoá" aria-label="Xoá">✕</button>
          </div>
        } @empty {
          <p class="muted hello">{{ loading() ? 'Đang tải…' : 'Chưa có cuộc trò chuyện nào.' }}</p>
        }
      </div>
      } @else {
      <div class="scroll panel">
        <input type="search" class="find" placeholder="Tìm tài liệu theo tên…" [ngModel]="q()" (ngModelChange)="q.set($event)" aria-label="Tìm tài liệu" />
        @if (error()) { <p class="error">{{ error() }}</p> }
        @for (r of rows(); track r.key) {
          @if (r.kind === 'dept') {
            <button type="button" class="dept" [style.--d]="r.depth" [attr.aria-expanded]="r.open" (click)="toggle(r.key)">
              <span class="caret">{{ r.open ? '▾' : '▸' }}</span><span class="nm">{{ r.name }}</span><span class="count">{{ r.count }}</span>
            </button>
          } @else {
            <button type="button" class="doc" [style.--d]="r.depth" (click)="openDoc(r.doc.id)" [title]="r.doc.title">
              <span class="nm">{{ r.doc.title }}</span><span class="muted ver">v{{ r.doc.version }}</span>
            </button>
          }
        } @empty {
          <p class="muted hello">{{ loading() ? 'Đang tải…' : q() ? 'Không có tài liệu nào khớp.' : 'Chưa có tài liệu nào bạn được xem.' }}</p>
        }
      </div>
      }
    </div>
  `,
  styles: `
    :host { display: block; height: 100vh; }
    .embed { display: flex; flex-direction: column; height: 100%; min-height: 0; background: var(--kv-embed-bg, transparent); }
    .scroll { flex: 1; min-height: 0; overflow-y: auto; }
    .tabs { display: flex; align-items: center; gap: .25rem; padding: .5rem .9rem 0; border-bottom: 1px solid var(--kv-border); }
    .tabs button { border: 0; background: none; font: inherit; font-size: .88rem; color: var(--kv-muted); padding: .4rem .7rem; cursor: pointer;
      border-bottom: 2px solid transparent; margin-bottom: -1px; }
    .tabs button.on { color: var(--kv-primary); border-bottom-color: var(--kv-primary); font-weight: 650; }
    .tabs .new { color: var(--kv-primary); border-radius: 8px; }
    .tabs .grow { flex: 1; }
    .panel { padding: .6rem .9rem; display: flex; flex-direction: column; gap: .15rem; }
    .item { display: flex; align-items: center; gap: .2rem; border-radius: 8px; }
    .item:hover, .item.active { background: var(--kv-primary-soft); }
    .item .open { flex: 1; min-width: 0; text-align: left; border: 0; background: none; font: inherit; color: inherit; padding: .5rem .6rem; cursor: pointer;
      overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .mini { border: 0; background: none; color: var(--kv-muted); cursor: pointer; border-radius: 6px; width: 1.7rem; height: 1.7rem; }
    .mini:hover { color: var(--kv-primary); }
    .mini.danger:hover { color: #c0392b; }
    .find { width: 100%; margin-bottom: .4rem; padding: .45rem .8rem; border-radius: 999px; border: 1px solid var(--kv-border); font: inherit; box-sizing: border-box; }
    .dept, .doc { display: flex; align-items: center; gap: .4rem; width: 100%; border: 0; background: none; font: inherit; color: inherit; cursor: pointer;
      text-align: left; border-radius: 8px; padding: .4rem .5rem .4rem calc(.4rem + var(--d) * 1.1rem); }
    .dept:hover, .doc:hover { background: var(--kv-primary-soft); }
    .dept .nm { font-weight: 650; }
    .doc { padding-left: calc(1.5rem + var(--d) * 1.1rem); }
    .nm { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .caret { width: 1rem; color: var(--kv-muted); }
    .count { background: var(--kv-primary-soft); color: var(--kv-primary); border-radius: 999px; padding: 0 .55rem; font-size: .76rem; font-weight: 650; }
    .ver { font-size: .78rem; }
    .thread { padding: .9rem .9rem .4rem; display: flex; flex-direction: column; gap: 1rem; }
    .hello { text-align: center; padding: 1.5rem .5rem; }
    .msg.user { display: flex; justify-content: flex-end; }
    .bubble { max-width: 85%; padding: .55rem .85rem; border-radius: 16px 16px 4px 16px; background: var(--kv-primary); color: #fff;
      white-space: pre-wrap; overflow-wrap: anywhere; }
    .note { font-size: .78rem; margin-bottom: .2rem; }
    .answer { white-space: pre-wrap; line-height: 1.65; margin: 0 0 .4rem; overflow-wrap: anywhere; }
    .cite { display: inline-block; min-width: 1.4rem; padding: 0 .3rem; margin: 0 .1rem; border: 0; border-radius: 6px;
      background: var(--kv-primary-soft); color: var(--kv-primary); cursor: pointer; font: inherit; font-size: .78rem; font-weight: 700; }
    .cite:hover { background: var(--kv-primary); color: #fff; }
    .source { padding: .5rem .7rem; margin-top: .4rem; border: 1px solid var(--kv-border); border-radius: 10px; background: var(--kv-bg); font-size: .88rem; }
    .snippet { margin: .25rem 0 0; font-size: .84rem; white-space: pre-wrap; overflow-wrap: anywhere; }
    .composer-wrap { padding: .4rem .9rem .8rem; }
    .composer-wrap .error { margin: 0 0 .4rem; }
    .composer { display: flex; align-items: flex-end; gap: .5rem; border: 1px solid var(--kv-border); border-radius: 14px; padding: .45rem .55rem; background: #fff; }
    .composer:focus-within { border-color: var(--kv-primary); box-shadow: 0 0 0 3px var(--kv-primary-soft); }
    .composer textarea { flex: 1; min-width: 0; border: 0; resize: none; font: inherit; padding: .25rem .2rem; box-shadow: none !important; max-height: 8rem; }
    .composer textarea:focus { outline: none; }
    .attach { font-size: 1.1rem; }
    .chip { display: flex; align-items: center; gap: .4rem; font-size: .85rem; margin-bottom: .3rem; }
    .hit { margin-top: .4rem; }
  `,
})
export class EmbedPage implements OnInit, OnDestroy {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private abort: AbortController | null = null;
  private onToken: (() => void) | null = null;
  private readonly scroller = viewChild<ElementRef<HTMLElement>>('scroller');
  private readonly listener = (e: MessageEvent) => this.receive(e);
  private readonly params = new URLSearchParams(window.location.search);

  protected readonly lines = signal<ChatLine[]>([]);
  protected readonly question = signal('');
  protected readonly asking = signal(false);
  protected readonly ready = signal(false);
  protected readonly error = signal('');
  protected sessionId: number | null = null;

  protected readonly view = signal<View>('chat');
  protected readonly loading = signal(false);
  protected readonly sessions = signal<ChatSessionItem[]>([]);
  protected readonly tree = signal<DocumentTree | null>(null);
  protected readonly q = signal('');
  protected readonly collapsed = signal<Set<string>>(new Set());
  protected readonly rows = computed(() => buildTreeRows(this.tree(), this.q(), this.collapsed()));

  protected readonly related = signal<RelatedDocuments | null>(null);
  protected readonly file = signal<File | null>(null);
  private restored = false;

  protected readonly canSubmit = computed(() => this.ready() && (this.question().trim().length > 0 || this.file() !== null));

  /** Tuỳ biến màu qua query (?primary=%230a7&theme=dark), giá trị được kiểm tra chặt trước khi đưa vào CSS. */
  @HostBinding('style') get theme(): Record<string, string> {
    const style: Record<string, string> = {};
    const primary = this.params.get('primary') ?? '';
    if (HEX_COLOR.test(primary)) style['--kv-primary'] = primary.startsWith('#') ? primary : `#${primary}`;
    if (this.params.get('theme') === 'dark') {
      Object.assign(style, { '--kv-text': '#e8eaf2', '--kv-muted': '#9aa2b8', '--kv-border': '#343a52', '--kv-bg': '#20243a', '--kv-primary-soft': '#2c3254', color: '#e8eaf2' });
    }
    return style;
  }

  ngOnInit(): void {
    // Nền trong suốt để hoà vào trang chủ; giao diện quản trị không bị ảnh hưởng vì chỉ đặt khi ở trang này.
    document.body.style.background = 'transparent';
    window.addEventListener('message', this.listener);
    this.post({ type: MSG_READY });
  }

  ngOnDestroy(): void {
    window.removeEventListener('message', this.listener);
    document.body.style.background = '';
    this.abort?.abort();
  }

  private receive(e: MessageEvent): void {
    if (e.source !== window.parent) return;
    const d = e.data as { type?: string; token?: unknown; expiresAt?: unknown } | null;
    if (d?.type !== MSG_TOKEN || typeof d.token !== 'string' || typeof d.expiresAt !== 'string') return;
    this.auth.setEmbedToken(d.token, d.expiresAt);
    this.ready.set(true);
    this.error.set('');
    this.onToken?.();
    void this.restoreLastSession();
  }

  private post(message: object): void {
    if (window.parent === window) return;
    const referrer = document.referrer ? new URL(document.referrer).origin : '*';
    window.parent.postMessage(message, referrer);
  }

  /** Token sắp hết hạn: xin trang cha cấp lại (máy chủ của họ ký danh tính) và chờ một lúc. */
  private async ensureToken(): Promise<boolean> {
    if (this.auth.hasFreshEmbedToken()) return true;
    const waiting = new Promise<boolean>(resolve => {
      const timer = setTimeout(() => resolve(false), TOKEN_WAIT_MS);
      this.onToken = () => { clearTimeout(timer); resolve(true); };
    });
    this.post({ type: MSG_NEED_TOKEN });
    const ok = await waiting;
    this.onToken = null;
    return ok;
  }

  protected parts(m: ChatLine): AnswerPart[] { return answerParts(m); }
  protected cited(m: ChatLine): AskSource[] { return citedSources(m); }

  protected onKey(e: KeyboardEvent): void {
    if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) {
      e.preventDefault();
      void this.ask();
    }
  }

  private patchLast(change: (m: ChatLine) => Partial<ChatLine>): void {
    this.lines.update(list => list.map((m, i) => (i === list.length - 1 ? { ...m, ...change(m) } : m)));
  }

  protected pickFile(e: Event): void {
    const input = e.target as HTMLInputElement;
    this.file.set(input.files?.[0] ?? null);
    input.value = '';
  }

  /** Có file đính kèm thì gửi = tìm tài liệu liên quan tới file (kèm câu hỏi nếu có); file không được lưu. */
  private async searchByFile(f: File): Promise<void> {
    try {
      const r = await this.api.searchByFile(f, this.question());
      this.related.set(r);
      this.file.set(null);
      this.question.set('');
      this.scrollToBottom();
    } catch (err) {
      this.error.set(errorMessage(err));
    } finally {
      this.asking.set(false);
    }
  }

  /** Mở lại cuộc trò chuyện gần nhất của người dùng khi widget vừa tải, để tải lại trang không mất hội thoại. */
  private async restoreLastSession(): Promise<void> {
    if (this.restored || this.sessionId !== null || this.lines().length) return;
    this.restored = true;
    try {
      const last = (await this.api.listChats())[0];
      if (last && this.sessionId === null && !this.lines().length) await this.openSession(last.id);
    } catch {
      // Không khôi phục được thì bắt đầu cuộc trò chuyện mới, không báo lỗi.
    }
  }

  protected async ask(): Promise<void> {
    if (!this.canSubmit() || this.asking()) return;
    this.error.set('');
    this.related.set(null);
    this.asking.set(true);
    if (!(await this.ensureToken())) {
      this.error.set('Phiên đã hết hạn và chưa làm mới được. Hãy tải lại trang.');
      this.asking.set(false);
      return;
    }
    const f = this.file();
    if (f) return this.searchByFile(f);

    const text = this.question().trim();
    this.question.set('');
    this.lines.update(list => [...list, newLine('user', text, false), newLine('assistant', '', true)]);
    this.scrollToBottom();
    this.abort = new AbortController();
    try {
      await this.api.askStream(text, {}, this.sessionId, ev => {
        switch (ev.type) {
          case 'session': this.sessionId = ev.sessionId; break;
          case 'rewrite': this.patchLast(() => ({ rewritten: ev.text })); break;
          case 'mode': this.patchLast(() => ({ isChat: ev.text === 'chat' })); break;
          case 'sources': this.patchLast(() => ({ sources: ev.sources })); break;
          case 'token': this.patchLast(m => ({ content: m.content + ev.text })); this.scrollToBottom(); break;
          case 'cited': this.patchLast(() => ({ cited: ev.cited })); break;
          case 'error': this.error.set(ev.text); break;
        }
      }, this.abort.signal);
    } catch (err) {
      if ((err as Error).name !== 'AbortError') this.error.set(errorMessage(err));
    } finally {
      this.patchLast(() => ({ streaming: false }));
      this.lines.update(list => list.filter(m => m.role === 'user' || m.content !== ''));
      this.asking.set(false);
      this.abort = null;
    }
  }

  protected async show(v: View): Promise<void> {
    if (this.asking()) return;
    this.view.set(v);
    this.error.set('');
    if (v === 'chat') { this.scrollToBottom(); return; }
    if (!(await this.ensureToken())) { this.error.set('Phiên đã hết hạn và chưa làm mới được. Hãy tải lại trang.'); return; }
    this.loading.set(true);
    try {
      if (v === 'history') this.sessions.set(await this.api.listChats());
      else this.tree.set(await this.api.getDocumentTree());
    } catch (err) {
      this.error.set(errorMessage(err));
    } finally {
      this.loading.set(false);
    }
  }

  protected newChat(): void {
    if (this.asking()) return;
    this.sessionId = null;
    this.lines.set([]);
    this.error.set('');
  }

  protected async openSession(id: number): Promise<void> {
    if (!(await this.ensureToken())) { this.error.set('Phiên đã hết hạn và chưa làm mới được. Hãy tải lại trang.'); return; }
    try {
      const detail = await this.api.getChat(id);
      this.sessionId = id;
      this.lines.set(detail.messages.map(m => ({
        role: m.role, content: m.content, sources: m.sources, cited: null, rewritten: null, isChat: m.isChat, streaming: false,
      })));
      this.error.set('');
      this.view.set('chat');
      this.scrollToBottom();
    } catch (err) {
      this.error.set(errorMessage(err));
    }
  }

  protected async rename(c: ChatSessionItem): Promise<void> {
    const title = window.prompt('Tên cuộc trò chuyện', c.title)?.trim();
    if (!title || title === c.title) return;
    try {
      await this.api.renameChat(c.id, title);
      this.sessions.update(list => list.map(x => (x.id === c.id ? { ...x, title } : x)));
    } catch (err) {
      this.error.set(errorMessage(err));
    }
  }

  protected async remove(c: ChatSessionItem): Promise<void> {
    if (!window.confirm(`Xoá cuộc trò chuyện "${c.title}"?`)) return;
    try {
      await this.api.deleteChat(c.id);
      this.sessions.update(list => list.filter(x => x.id !== c.id));
      if (c.id === this.sessionId) this.newChat();
    } catch (err) {
      this.error.set(errorMessage(err));
    }
  }

  protected toggle(key: string): void {
    const next = new Set(this.collapsed());
    if (!next.delete(key)) next.add(key);
    this.collapsed.set(next);
  }

  protected async openDoc(id: number): Promise<void> {
    try {
      await this.api.openDocument(id);
    } catch (err) {
      this.error.set(errorMessage(err));
    }
  }

  protected stop(): void {
    this.abort?.abort();
  }

  protected async open(s: AskSource): Promise<void> {
    try {
      await this.api.openDocument(s.documentId, s.pageNumber);
    } catch (err) {
      this.error.set(errorMessage(err));
    }
  }

  private scrollToBottom(): void {
    setTimeout(() => {
      const el = this.scroller()?.nativeElement;
      if (el) el.scrollTop = el.scrollHeight;
    });
  }
}
