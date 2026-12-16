import { Component, ElementRef, HostBinding, OnDestroy, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { AnswerPart, ChatLine, answerParts, citedSources, newLine } from '../../core/chat-line';
import { AskSource } from '../../core/models';

/** Thư mời nhận token từ trang cha (hệ thống khách). Chỉ tin message do chính trang cha gửi; ai được làm trang cha đã bị `frame-ancestors` quyết định ở server. */
const MSG_TOKEN = 'kv:token';
const MSG_READY = 'kv:ready';
const MSG_NEED_TOKEN = 'kv:need-token';
const TOKEN_WAIT_MS = 8000;
const HEX_COLOR = /^#?([0-9a-f]{3}|[0-9a-f]{6})$/i;

/** Trang chat gọn để nhúng vào hệ thống khác bằng iframe: không menu, không phiên cũ, chỉ hỏi đáp có nguồn. */
@Component({
  selector: 'app-embed',
  imports: [FormsModule],
  template: `
    <div class="embed">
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
        </div>
      </div>

      <footer class="composer-wrap">
        @if (error()) { <p class="error">{{ error() }}</p> }
        <div class="composer">
          <textarea rows="1" [ngModel]="question()" (ngModelChange)="question.set($event)" (keydown)="onKey($event)"
                    [disabled]="!ready()" placeholder="Nhập câu hỏi… (Enter để gửi)"></textarea>
          @if (asking()) {
            <button type="button" class="btn secondary" (click)="stop()">Dừng</button>
          } @else {
            <button type="button" class="btn" [disabled]="!canSubmit()" (click)="ask()">Gửi</button>
          }
        </div>
      </footer>
    </div>
  `,
  styles: `
    :host { display: block; height: 100vh; }
    .embed { display: flex; flex-direction: column; height: 100%; min-height: 0; background: var(--kv-embed-bg, transparent); }
    .scroll { flex: 1; min-height: 0; overflow-y: auto; }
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
  private sessionId: number | null = null;

  protected readonly canSubmit = computed(() => this.ready() && this.question().trim().length > 0);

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

  protected async ask(): Promise<void> {
    if (!this.canSubmit() || this.asking()) return;
    this.error.set('');
    this.asking.set(true);
    if (!(await this.ensureToken())) {
      this.error.set('Phiên đã hết hạn và chưa làm mới được. Hãy tải lại trang.');
      this.asking.set(false);
      return;
    }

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
