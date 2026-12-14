import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { Connector, ConnectorRun, ConnectorType } from '../../core/models';

const TYPE_LABEL: Record<number, string> = { 0: 'Thủ công', 1: 'Thư mục theo dõi', 2: 'REST (API key)', 3: 'IMAP', 4: 'View CSDL', 5: 'CSV' };
const WATCH_FOLDER_SAMPLE = JSON.stringify(
  { path: 'D:\\Inbox', stableSeconds: 5, defaultAcl: ['role:admin'], folderAcl: { KeToan: ['group:ke-toan'] } }, null, 2);

@Component({
  selector: 'app-connectors',
  imports: [FormsModule, DatePipe],
  template: `
    <div class="page">
      <div class="page-head"><h1>Nguồn nạp tài liệu</h1><p class="muted">Thư mục theo dõi và cổng REST đưa tài liệu vào kho.</p></div>
      @if (error()) { <p class="error">{{ error() }}</p> }
      @if (message()) { <p class="ok">{{ message() }}</p> }

      @if (newKey()) {
        <div class="card key">
          <strong>API key (chỉ hiển thị một lần, hãy lưu lại ngay):</strong>
          <div class="mono">{{ newKey() }}</div>
          <button type="button" class="btn secondary" (click)="newKey.set('')">Đã lưu, đóng</button>
        </div>
      }

      <div class="card">
        <table>
          <thead><tr><th>Tên</th><th>Loại</th><th>Trạng thái</th><th>Quét gần nhất</th><th></th></tr></thead>
          <tbody>
            @for (c of connectors(); track c.id) {
              <tr>
                <td>{{ c.name }}@if (c.webhookUrl) { <div class="muted mono">webhook: {{ c.webhookUrl }}</div> }</td>
                <td>{{ typeLabel(c.type) }}</td>
                <td>{{ c.isEnabled ? 'Đang bật' : 'Đã tắt' }}</td>
                <td>{{ c.lastSyncAt ? (c.lastSyncAt | date: 'dd/MM/yyyy HH:mm') : '—' }}</td>
                <td class="actions">
                  <button type="button" class="link" (click)="test(c)">Thử kết nối</button>
                  @if (c.type === types.WatchFolder) { <button type="button" class="link" (click)="sync(c)">Quét ngay</button> }
                  @if (c.type === types.Rest) { <button type="button" class="link" (click)="rotate(c)">Cấp lại API key</button> }
                  @if (c.type !== types.Manual) {
                    <button type="button" class="link" (click)="toggle(c)">{{ c.isEnabled ? 'Tắt' : 'Bật' }}</button>
                    <button type="button" class="link" (click)="edit(c)">Sửa</button>
                    <button type="button" class="link danger" (click)="remove(c)">Xoá</button>
                  }
                  <button type="button" class="link" (click)="toggleRuns(c)">Lịch sử chạy</button>
                </td>
              </tr>
              @if (runsFor()?.id === c.id) {
                <tr class="detail">
                  <td colspan="5">
                    @if (runs().length === 0) { <span class="muted">Chưa có lần chạy nào.</span> }
                    @else {
                      <table>
                        <thead><tr><th>Bắt đầu</th><th>Quét</th><th>Nạp</th><th>Bỏ qua</th><th>Lỗi</th><th>Ghi chú</th></tr></thead>
                        <tbody>
                          @for (r of runs(); track r.id) {
                            <tr>
                              <td>{{ r.startedAt | date: 'dd/MM/yyyy HH:mm:ss' }}</td>
                              <td>{{ r.scanned }}</td><td>{{ r.ingested }}</td><td>{{ r.skipped }}</td><td>{{ r.failed }}</td>
                              <td>@if (r.error) { <span class="error">{{ r.error }}</span> }</td>
                            </tr>
                          }
                        </tbody>
                      </table>
                    }
                  </td>
                </tr>
              }
            }
          </tbody>
        </table>
      </div>

      <div class="card">
        <h2>{{ editing() ? 'Sửa nguồn #' + editing()!.id : 'Thêm nguồn' }}</h2>
        <div class="field">
          <label for="name">Tên</label>
          <input id="name" [ngModel]="name()" (ngModelChange)="name.set($event)" />
        </div>
        <div class="field">
          <label for="type">Loại</label>
          <select id="type" [disabled]="!!editing()" [ngModel]="type()" (ngModelChange)="onType($event)">
            <option [ngValue]="types.WatchFolder">{{ typeLabel(types.WatchFolder) }}</option>
            <option [ngValue]="types.Rest">{{ typeLabel(types.Rest) }}</option>
          </select>
        </div>
        @if (type() === types.WatchFolder) {
          <div class="field">
            <label for="cfg">Cấu hình JSON (path, stableSeconds, defaultAcl, folderAcl)</label>
            <textarea id="cfg" rows="8" [ngModel]="config()" (ngModelChange)="config.set($event)"></textarea>
          </div>
        } @else {
          <div class="field">
            <label for="hook">Địa chỉ webhook (tuỳ chọn; chỉ hoạt động khi máy chủ bật Webhook:Enabled)</label>
            <input id="hook" [ngModel]="webhook()" (ngModelChange)="webhook.set($event)" placeholder="https://..." />
          </div>
        }
        <button type="button" class="btn" [disabled]="!name().trim() || creating()" [class.loading]="creating()" (click)="submit()">{{ editing() ? 'Lưu thay đổi' : 'Tạo nguồn' }}</button>
        @if (editing()) { <button type="button" class="btn secondary" (click)="cancelEdit()">Huỷ sửa</button> }
      </div>
    </div>
  `,
  styles: `
    .key { border-color: var(--kv-primary); background: var(--kv-primary-soft); word-break: break-all; }
  `,
})
export class ConnectorsPage implements OnInit {
  private readonly api = inject(ApiService);

  protected readonly types = ConnectorType;
  protected readonly connectors = signal<Connector[]>([]);
  protected readonly error = signal('');
  protected readonly message = signal('');
  protected readonly newKey = signal('');

  protected readonly name = signal('');
  protected readonly type = signal<ConnectorType>(ConnectorType.WatchFolder);
  protected readonly config = signal(WATCH_FOLDER_SAMPLE);
  protected readonly webhook = signal('');
  protected readonly creating = signal(false);
  protected readonly editing = signal<Connector | null>(null);
  protected readonly runsFor = signal<Connector | null>(null);
  protected readonly runs = signal<ConnectorRun[]>([]);

  ngOnInit(): void {
    void this.reload();
  }

  protected typeLabel(t: number): string { return TYPE_LABEL[t] ?? String(t); }

  protected onType(t: ConnectorType): void {
    this.type.set(t);
  }

  private async reload(): Promise<void> {
    try {
      this.connectors.set(await this.api.listConnectors());
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  /** Chạy một thao tác, báo kết quả/lỗi chung và nạp lại danh sách. */
  private async run(action: () => Promise<string | void>): Promise<void> {
    this.error.set('');
    this.message.set('');
    try {
      const msg = await action();
      if (msg) this.message.set(msg);
      await this.reload();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected submit(): Promise<void> {
    return this.editing() ? this.update() : this.create();
  }

  protected edit(c: Connector): void {
    this.editing.set(c);
    this.name.set(c.name);
    this.type.set(c.type);
    this.config.set(c.configJson ?? '');
    this.webhook.set(c.webhookUrl ?? '');
  }

  protected cancelEdit(): void {
    this.editing.set(null);
    this.name.set('');
    this.type.set(ConnectorType.WatchFolder);
    this.config.set(WATCH_FOLDER_SAMPLE);
    this.webhook.set('');
  }

  private update(): Promise<void> {
    const c = this.editing()!;
    this.creating.set(true);
    return this.run(async () => {
      try {
        const isRest = c.type === ConnectorType.Rest;
        await this.api.updateConnector(c.id, this.name().trim(), isRest ? null : this.config(), isRest ? (this.webhook().trim() || null) : null);
        this.cancelEdit();
        return `Đã lưu nguồn #${c.id}.`;
      } finally {
        this.creating.set(false);
      }
    });
  }

  protected async remove(c: Connector): Promise<void> {
    if (!confirm(`Xoá nguồn "${c.name}"? Nguồn sẽ ngừng quét và API key mất hiệu lực; tài liệu đã nạp vẫn giữ nguyên.`)) return;
    await this.run(async () => {
      await this.api.deleteConnector(c.id);
      if (this.editing()?.id === c.id) this.cancelEdit();
      if (this.runsFor()?.id === c.id) this.runsFor.set(null);
      return `Đã xoá nguồn ${c.name}.`;
    });
  }

  protected async toggleRuns(c: Connector): Promise<void> {
    if (this.runsFor()?.id === c.id) { this.runsFor.set(null); return; }
    try {
      this.runs.set(await this.api.listConnectorRuns(c.id));
      this.runsFor.set(c);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected create(): Promise<void> {
    this.creating.set(true);
    return this.run(async () => {
      try {
        const isRest = this.type() === ConnectorType.Rest;
        const r = await this.api.createConnector(
          this.name().trim(), this.type(), isRest ? null : this.config(), isRest ? (this.webhook().trim() || null) : null);
        if (r.apiKey) this.newKey.set(r.apiKey);
        this.name.set('');
        return `Đã tạo nguồn #${r.id}.`;
      } finally {
        this.creating.set(false);
      }
    });
  }

  protected toggle(c: Connector): Promise<void> {
    return this.run(async () => { await this.api.setConnectorEnabled(c.id, !c.isEnabled); });
  }

  protected test(c: Connector): Promise<void> {
    return this.run(async () => `${c.name}: ${(await this.api.testConnector(c.id)).message}`);
  }

  protected sync(c: Connector): Promise<void> {
    return this.run(async () => {
      const r = (await this.api.syncConnector(c.id))[0];
      if (!r) return 'Không có gì để quét.';
      return r.error ?? `Quét xong: ${r.scanned} file, nạp ${r.ingested}, bỏ qua ${r.skipped}, lỗi ${r.failed}.`;
    });
  }

  protected async rotate(c: Connector): Promise<void> {
    if (!confirm(`Cấp lại API key cho "${c.name}"? Key cũ sẽ mất hiệu lực ngay.`)) return;
    await this.run(async () => {
      this.newKey.set((await this.api.rotateApiKey(c.id)).apiKey);
      return `Đã cấp key mới cho ${c.name}.`;
    });
  }
}
