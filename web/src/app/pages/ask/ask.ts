import { Component, ElementRef, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { AnswerPart, ChatLine, answerParts, citedSources, newLine } from '../../core/chat-line';
import { AskSource, ChatSessionItem, SearchFilterValue, SearchHit } from '../../core/models';

const MIME_OPTIONS = [
  { value: '', label: 'Mọi loại file' },
  { value: 'application/pdf', label: 'PDF' },
  { value: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document', label: 'Word (docx)' },
  { value: 'text/plain', label: 'Văn bản (txt)' },
];

const MAX_COMPOSER_ROWS = 6;

@Component({
  selector: 'app-ask',
  imports: [FormsModule],
  template: `
    <div class="chat" [class.list-open]="listOpen()">
      <aside class="sessions">
        <button type="button" class="btn new" (click)="newChat()"><i class="pi pi-plus"></i> Cuộc trò chuyện mới</button>
        <div class="list">
          @for (s of sessions(); track s.id) {
            <div class="item" [class.active]="s.id === activeId()">
              <button type="button" class="open" (click)="selectSession(s.id)" [title]="s.title">{{ s.title }}</button>
              <button type="button" class="mini" (click)="rename(s)" title="Đổi tên" aria-label="Đổi tên"><i class="pi pi-pencil"></i></button>
              <button type="button" class="mini danger" (click)="remove(s)" title="Xoá" aria-label="Xoá"><i class="pi pi-trash"></i></button>
            </div>
          } @empty {
            <p class="muted empty">Chưa có cuộc trò chuyện nào.</p>
          }
        </div>
      </aside>

      <section class="conversation">
        <header class="bar">
          <button type="button" class="toggle" (click)="listOpen.set(!listOpen())" aria-label="Danh sách cuộc trò chuyện"><i class="pi pi-bars"></i></button>
          <strong class="title">{{ activeTitle() }}</strong>
        </header>

        <div class="scroll" #scroller>
          <div class="thread">
            @if (!lines().length && hits() === null) {
              <div class="welcome">
                <h1>Bạn muốn tra cứu gì hôm nay?</h1>
                <p class="muted">Hỏi bằng tiếng Việt tự nhiên; câu trả lời chỉ dựa trên tài liệu bạn có quyền xem và luôn kèm nguồn trích dẫn.</p>
                <div class="suggest">
                  @for (q of suggestions; track q) {
                    <button type="button" (click)="useSuggestion(q)">{{ q }}</button>
                  }
                </div>
              </div>
            }

            @for (m of lines(); track $index) {
              @if (m.role === 'user') {
                <div class="msg user"><div class="bubble">{{ m.content }}</div></div>
              } @else {
                <div class="msg bot">
                  <div class="avatar-bot"><i class="pi pi-shield"></i></div>
                  <div class="body">
                    @if (m.isChat) { <div class="muted note">Trò chuyện, không dựa trên tài liệu</div> }
                    @if (m.rewritten) { <div class="muted note">Đã hiểu câu hỏi là: <em>{{ m.rewritten }}</em></div> }
                    <p class="answer">
                      @for (p of parts(m); track $index) {
                        {{ p.text }}@if (p.cite; as c) {<button type="button" class="cite" (click)="open(c.documentId, c.pageNumber)">[{{ c.index }}]</button>}
                      }
                      @if (m.streaming) { <span class="muted">▍</span> }
                    </p>
                    @if (showPermissionHint(m)) {
                      <p class="muted">
                        Chưa trả lời được từ tài liệu. Có thể kho chưa có thông tin này, bạn chưa có quyền xem tài liệu liên quan,
                        hoặc câu hỏi chưa đủ cụ thể: hãy nêu rõ tên tài liệu hoặc nội dung cần biết, hoặc dùng nút Tìm kiếm để xem đoạn nào khớp.
                        Nhóm hiện tại của bạn: <span class="mono">{{ principalsText() }}</span>.
                      </p>
                    }
                    @if (citedSources(m); as srcs) {
                      @if (srcs.length) {
                        <div class="sources">
                          @for (s of srcs; track s.chunkId) {
                            <div class="source">
                              <button type="button" class="cite" (click)="open(s.documentId, s.pageNumber)">[{{ s.index }}]</button>
                              <strong>{{ s.documentTitle }}</strong>@if (s.pageNumber) { <span class="muted"> — trang {{ s.pageNumber }}</span> }
                              @if (s.snippet) { <p class="snippet">{{ s.snippet }}</p> }
                            </div>
                          }
                        </div>
                      }
                    }
                  </div>
                </div>
              }
            }

            @if (hits() !== null) {
              <div class="card hits">
                <div class="row"><h2 class="grow">Kết quả tìm kiếm ({{ hits()!.length }})</h2>
                  <button type="button" class="link" (click)="hits.set(null)">Đóng</button></div>
                @for (h of hits(); track h.chunkId) {
                  <div class="hit">
                    <button type="button" class="hit-title" (click)="open(h.documentId, h.pageNumber)">{{ h.documentTitle }}</button>
                    @if (h.pageNumber) { <span class="muted"> — trang {{ h.pageNumber }}</span> }
                    <p class="snippet">{{ h.snippet }}</p>
                  </div>
                } @empty {
                  <p class="muted">Không tìm thấy tài liệu nào bạn có quyền xem.</p>
                }
              </div>
            }
          </div>
        </div>

        <footer class="composer-wrap">
          @if (error()) { <p class="error">{{ error() }}</p> }
          @if (showFilters()) {
            <div class="filters">
              <div class="field"><label for="mime">Loại file</label>
                <select id="mime" [ngModel]="mime()" (ngModelChange)="mime.set($event)">
                  @for (o of mimeOptions; track o.value) { <option [value]="o.value">{{ o.label }}</option> }
                </select></div>
              <div class="field"><label for="from">Từ ngày (chỉ khi Tìm kiếm)</label>
                <input id="from" type="date" [ngModel]="from()" (ngModelChange)="from.set($event)" /></div>
              <div class="field"><label for="to">Đến ngày</label>
                <input id="to" type="date" [ngModel]="to()" (ngModelChange)="to.set($event)" /></div>
            </div>
          }
          <div class="composer">
            <textarea id="q" [rows]="rows()" [ngModel]="question()" (ngModelChange)="question.set($event)"
                      (keydown)="onKey($event)" placeholder="Nhập câu hỏi… (Enter để gửi, Shift+Enter xuống dòng)"></textarea>
            @if (file(); as f) {
              <div class="chip"><i class="pi pi-paperclip"></i> {{ f.name }}
                <button type="button" class="link" (click)="file.set(null)" aria-label="Bỏ file">✕</button></div>
            }
            <div class="tools">
              <button type="button" class="link" (click)="picker.click()" title="Đính kèm file để tìm tài liệu liên quan (PDF, Word, Excel, txt; tối đa 10 MB)"><i class="pi pi-paperclip"></i> Đính kèm file</button>
              <input #picker type="file" hidden accept=".pdf,.docx,.xlsx,.txt" (change)="pickFile($event)" />
              <button type="button" class="link" (click)="showFilters.set(!showFilters())"><i class="pi pi-sliders-h"></i> Bộ lọc</button>
              <span class="grow"></span>
              @if (asking()) {
                <button type="button" class="btn secondary" (click)="stop()">Dừng</button>
              } @else {
                <button type="button" class="btn secondary" [disabled]="!canSubmit()" (click)="search()">Tìm kiếm</button>
                <button type="button" class="btn" [disabled]="!canSubmit()" (click)="ask()">Gửi</button>
              }
            </div>
          </div>
        </footer>
      </section>
    </div>
  `,
  styles: `
    :host { display: block; height: 100vh; }
    .chat { display: flex; height: 100%; background: var(--kv-surface); }

    .sessions { width: 272px; flex: none; display: flex; flex-direction: column; gap: .75rem; padding: .9rem .75rem;
      border-right: 1px solid var(--kv-border); background: var(--kv-bg); }
    .new { width: 100%; }
    .list { flex: 1; overflow-y: auto; display: flex; flex-direction: column; gap: .15rem; }
    .empty { padding: .5rem .6rem; }
    .item { display: flex; align-items: center; border-radius: 9px; }
    .item:hover, .item.active { background: var(--kv-primary-soft); }
    .item.active .open { font-weight: 650; color: var(--kv-primary); }
    .open { flex: 1; min-width: 0; text-align: left; background: none; border: 0; padding: .55rem .65rem; font: inherit; color: var(--kv-text);
      cursor: pointer; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .mini { display: none; background: none; border: 0; padding: .35rem .4rem; border-radius: 6px; color: var(--kv-muted); cursor: pointer; }
    .item:hover .mini, .item.active .mini { display: inline-block; }
    .mini:hover { background: #fff; color: var(--kv-primary); }
    .mini.danger:hover { color: var(--kv-danger); }

    .conversation { flex: 1; min-width: 0; display: flex; flex-direction: column; }
    .bar { display: flex; align-items: center; gap: .6rem; padding: .7rem 1.25rem; border-bottom: 1px solid var(--kv-border); }
    .title { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .toggle { display: none; background: none; border: 0; cursor: pointer; font-size: 1.1rem; color: var(--kv-text); }
    .scroll { flex: 1; overflow-y: auto; }
    .thread { max-width: 820px; margin: 0 auto; padding: 1.5rem 1.25rem 1rem; display: flex; flex-direction: column; gap: 1.4rem; }

    .welcome { text-align: center; padding: 12vh 0 1rem; }
    .welcome h1 { font-size: 1.7rem; }
    .suggest { display: flex; flex-wrap: wrap; gap: .6rem; justify-content: center; margin-top: 1.25rem; }
    .suggest button { padding: .55rem .9rem; border: 1px solid var(--kv-border); border-radius: 999px; background: var(--kv-surface);
      font: inherit; font-size: .9rem; cursor: pointer; }
    .suggest button:hover { border-color: var(--kv-primary); background: var(--kv-primary-soft); }

    .msg.user { display: flex; justify-content: flex-end; }
    .bubble { max-width: 80%; padding: .65rem 1rem; border-radius: 18px 18px 4px 18px; background: var(--kv-primary); color: #fff;
      white-space: pre-wrap; overflow-wrap: anywhere; }
    .msg.bot { display: flex; gap: .8rem; align-items: flex-start; }
    .avatar-bot { flex: none; width: 32px; height: 32px; border-radius: 50%; display: grid; place-items: center;
      background: var(--kv-primary-soft); color: var(--kv-primary); }
    .body { flex: 1; min-width: 0; }
    .note { font-size: .8rem; margin-bottom: .2rem; }
    .answer { white-space: pre-wrap; line-height: 1.7; font-size: 1.02rem; margin: 0 0 .5rem; overflow-wrap: anywhere; }

    .cite { display: inline-block; min-width: 1.5rem; padding: 0 .35rem; margin: 0 .1rem; border: 0; border-radius: 6px;
      background: var(--kv-primary-soft); color: var(--kv-primary); cursor: pointer; font: inherit; font-size: .8rem; font-weight: 700; }
    .cite:hover { background: var(--kv-primary); color: #fff; }
    .sources { display: grid; gap: .5rem; margin-top: .6rem; }
    .source { padding: .6rem .8rem; border: 1px solid var(--kv-border); border-radius: 10px; background: var(--kv-bg); font-size: .92rem; }
    .snippet { margin: .3rem 0 0; color: var(--kv-text); font-size: .88rem; white-space: pre-wrap; overflow-wrap: anywhere; }

    .hits { margin: 0; }
    .hit { padding: .8rem 0; border-bottom: 1px solid var(--kv-border); }
    .hit:last-child { border-bottom: 0; padding-bottom: 0; }
    .hit-title { background: none; border: 0; padding: 0; color: var(--kv-primary); cursor: pointer; font: inherit; font-weight: 650; }
    .hit-title:hover { text-decoration: underline; }

    .composer-wrap { max-width: 820px; width: 100%; margin: 0 auto; padding: .5rem 1.25rem 1.1rem; }
    .filters { display: flex; gap: .75rem; flex-wrap: wrap; margin-bottom: .4rem; }
    .filters .field { margin-bottom: 0; }
    .composer { border: 1px solid var(--kv-border); border-radius: 16px; padding: .6rem .75rem .5rem; background: #fff; box-shadow: var(--kv-shadow); }
    .composer:focus-within { border-color: var(--kv-primary); box-shadow: 0 0 0 3px var(--kv-primary-soft); }
    .composer textarea { width: 100%; border: 0; padding: .2rem .1rem; resize: none; font: inherit; font-size: 1.02rem; box-shadow: none !important; }
    .composer textarea:focus { outline: none; }
    .chip { display: inline-flex; align-items: center; gap: .4rem; font-size: .85rem; background: var(--kv-primary-soft, #eef); border-radius: 999px; padding: .15rem .6rem; margin-top: .3rem; }
    .tools { display: flex; align-items: center; gap: .5rem; margin-top: .3rem; }
    .tools .grow { flex: 1; }

    @media (max-width: 800px) {
      :host { height: auto; min-height: calc(100vh - 60px); }
      .chat { min-height: calc(100vh - 60px); position: relative; }
      .sessions { display: none; position: absolute; z-index: 5; inset: 0 auto 0 0; box-shadow: var(--kv-shadow); }
      .list-open .sessions { display: flex; }
      .toggle { display: inline-block; }
    }
  `,
})
export class AskPage implements OnInit {
  private readonly api = inject(ApiService);
  private abort: AbortController | null = null;
  private readonly scroller = viewChild<ElementRef<HTMLElement>>('scroller');

  protected readonly mimeOptions = MIME_OPTIONS;
  protected readonly suggestions = [
    'Quy trình duyệt hợp đồng mua hàng gồm mấy bước?',
    'Lương tháng 10 của phòng IT là bao nhiêu?',
    'Quy định nghỉ phép năm như thế nào?',
  ];

  protected readonly sessions = signal<ChatSessionItem[]>([]);
  protected readonly activeId = signal<number | null>(null);
  protected readonly lines = signal<ChatLine[]>([]);
  protected readonly hits = signal<SearchHit[] | null>(null);
  protected readonly file = signal<File | null>(null);

  protected readonly question = signal('');
  protected readonly mime = signal('');
  protected readonly from = signal('');
  protected readonly to = signal('');
  protected readonly showFilters = signal(false);
  protected readonly listOpen = signal(false);
  protected readonly asking = signal(false);
  protected readonly error = signal('');

  protected readonly canSubmit = computed(() => this.question().trim().length > 0 || this.file() !== null);
  protected readonly rows = computed(() => Math.min(MAX_COMPOSER_ROWS, Math.max(1, this.question().split('\n').length)));
  protected readonly activeTitle = computed(() =>
    this.sessions().find(s => s.id === this.activeId())?.title ?? 'Cuộc trò chuyện mới');

  private readonly auth = inject(AuthService);
  protected readonly principalsText = computed(() => this.auth.principals().join(', ') || 'chưa có nhóm nào');

  async ngOnInit(): Promise<void> {
    await this.refreshSessions();
  }

  private async refreshSessions(): Promise<void> {
    try {
      this.sessions.set(await this.api.listChats());
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected newChat(): void {
    if (this.asking()) this.stop();
    this.activeId.set(null);
    this.lines.set([]);
    this.hits.set(null);
    this.error.set('');
    this.listOpen.set(false);
  }

  protected async selectSession(id: number): Promise<void> {
    if (id === this.activeId() && !this.asking()) { this.listOpen.set(false); return; }
    if (this.asking()) this.stop();
    this.error.set('');
    this.hits.set(null);
    try {
      const detail = await this.api.getChat(id);
      this.activeId.set(id);
      this.lines.set(detail.messages.map(m => ({
        role: m.role, content: m.content, sources: m.sources, cited: null, rewritten: null, isChat: m.isChat, streaming: false,
      })));
      this.listOpen.set(false);
      this.scrollToBottom();
    } catch (e) {
      this.error.set(errorMessage(e));
      await this.refreshSessions();
    }
  }

  protected async rename(s: ChatSessionItem): Promise<void> {
    const title = window.prompt('Tên cuộc trò chuyện', s.title)?.trim();
    if (!title || title === s.title) return;
    try {
      await this.api.renameChat(s.id, title);
      this.sessions.update(list => list.map(x => (x.id === s.id ? { ...x, title } : x)));
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async remove(s: ChatSessionItem): Promise<void> {
    if (!window.confirm(`Xoá cuộc trò chuyện "${s.title}"?`)) return;
    try {
      await this.api.deleteChat(s.id);
      this.sessions.update(list => list.filter(x => x.id !== s.id));
      if (s.id === this.activeId()) this.newChat();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected useSuggestion(q: string): void {
    this.question.set(q);
  }

  protected onKey(e: KeyboardEvent): void {
    if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) {
      e.preventDefault();
      void this.ask();
    }
  }

  protected citedSources(m: ChatLine): AskSource[] {
    return citedSources(m);
  }

  protected parts(m: ChatLine): AnswerPart[] {
    return answerParts(m);
  }

  protected showPermissionHint(m: ChatLine): boolean {
    return !m.streaming && !m.isChat && m.content.startsWith('Không tìm thấy');
  }

  private filter(): SearchFilterValue {
    return { mimeType: this.mime() || null };
  }

  /** Lọc theo ngày chỉ có ở tìm kiếm (API hỏi đáp chưa nhận); ngày "đến" tính hết ngày đó. */
  private dateFilter(): SearchFilterValue {
    return {
      from: this.from() ? `${this.from()}T00:00:00Z` : null,
      to: this.to() ? `${this.to()}T23:59:59Z` : null,
    };
  }

  protected pickFile(e: Event): void {
    const input = e.target as HTMLInputElement;
    this.file.set(input.files?.[0] ?? null);
    input.value = '';
  }

  /** Có file đính kèm thì "Gửi" và "Tìm kiếm" đều là tìm tài liệu liên quan tới file (kèm câu hỏi nếu có). */
  private async searchByFile(f: File): Promise<void> {
    this.error.set('');
    this.hits.set(null);
    try {
      const text = this.question().trim();
      const r = await this.api.searchByFile(f, text, this.activeId());
      // Server đã lưu lượt này vào phiên chat; hiện đúng như khi mở lại phiên.
      this.lines.update(list => [
        ...list,
        newLine('user', text ? `📎 ${f.name}\n${text}` : `📎 ${f.name}`, false),
        { ...newLine('assistant', r.reply, false), sources: r.sources },
      ]);
      if (r.sessionId !== null) this.activeId.set(r.sessionId);
      this.file.set(null);
      this.question.set('');
      await this.refreshSessions();
      this.scrollToBottom();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async search(): Promise<void> {
    if (!this.canSubmit()) return;
    const f = this.file();
    if (f) return this.searchByFile(f);
    this.error.set('');
    this.hits.set(null);
    try {
      this.hits.set((await this.api.search(this.question().trim(), { ...this.filter(), ...this.dateFilter() })).items);
      this.scrollToBottom();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  /** Sửa tin trợ lý cuối cùng (đang sinh) theo cách bất biến để signal cập nhật. */
  private patchLast(change: (m: ChatLine) => Partial<ChatLine>): void {
    this.lines.update(list => list.map((m, i) => (i === list.length - 1 ? { ...m, ...change(m) } : m)));
  }

  protected async ask(): Promise<void> {
    if (!this.canSubmit() || this.asking()) return;
    const f = this.file();
    if (f) return this.searchByFile(f);
    const text = this.question().trim();
    this.question.set('');
    this.error.set('');
    this.hits.set(null);
    this.lines.update(list => [
      ...list,
      newLine('user', text, false),
      newLine('assistant', '', true),
    ]);
    this.asking.set(true);
    this.scrollToBottom();
    this.abort = new AbortController();
    try {
      await this.api.askStream(text, this.filter(), this.activeId(), e => {
        switch (e.type) {
          case 'session':
            this.activeId.set(e.sessionId);
            this.sessions.update(list => [{ id: e.sessionId, title: e.text, lastActivityAt: new Date().toISOString() }, ...list]);
            break;
          case 'rewrite': this.patchLast(() => ({ rewritten: e.text })); break;
          case 'mode': this.patchLast(() => ({ isChat: e.text === 'chat' })); break;
          case 'sources': this.patchLast(() => ({ sources: e.sources })); break;
          case 'token': this.patchLast(m => ({ content: m.content + e.text })); this.scrollToBottom(); break;
          case 'cited': this.patchLast(() => ({ cited: e.cited })); break;
          case 'error': this.error.set(e.text); break;
        }
      }, this.abort.signal);
    } catch (e) {
      if ((e as Error).name !== 'AbortError') this.error.set(errorMessage(e));
    } finally {
      this.patchLast(() => ({ streaming: false }));
      this.lines.update(list => list.filter(m => m.role === 'user' || m.content !== '')); // bỏ tin trợ lý rỗng (lỗi/dừng sớm)
      this.asking.set(false);
      this.abort = null;
      await this.refreshSessions();
    }
  }

  protected stop(): void {
    this.abort?.abort();
  }

  private scrollToBottom(): void {
    setTimeout(() => {
      const el = this.scroller()?.nativeElement;
      if (el) el.scrollTop = el.scrollHeight;
    });
  }

  protected async open(documentId: number, page: number | null): Promise<void> {
    try {
      await this.api.openDocument(documentId, page);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }
}
