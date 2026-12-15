import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, errorMessage } from '../../core/api.service';
import { PrincipalEdge, UserPrincipals } from '../../core/models';

@Component({
  selector: 'app-acl',
  imports: [FormsModule],
  template: `
    <div class="page">
      <div class="page-head"><h1>Phân quyền</h1></div>
      <p class="muted">
        Danh sách principal quyết định người dùng xem được tài liệu nào. Mỗi principal có dạng
        <span class="mono">loại:giá-trị</span> với loại tuỳ hệ thống của bạn, ví dụ <span class="mono">user:tên</span>,
        <span class="mono">group:kế-toán</span>, <span class="mono">role:admin</span>, <span class="mono">department:hn</span>.
      </p>
      @if (error()) { <p class="error">{{ error() }}</p> }
      @if (message()) { <p class="ok">{{ message() }}</p> }

      <div class="card">
        <h2>Đặt quyền cho người dùng</h2>
        <div class="row">
          <input class="grow" placeholder="Tên người dùng" [ngModel]="userKey()" (ngModelChange)="userKey.set($event)" />
          <input class="grow" placeholder="Principal, cách nhau bởi dấu phẩy" [ngModel]="principals()" (ngModelChange)="principals.set($event)" />
          <button type="button" class="btn" [disabled]="!userKey().trim()" (click)="save()">Lưu (thay toàn bộ)</button>
        </div>
      </div>

      <div class="card">
        <table>
          <thead><tr><th>Người dùng</th><th>Principal</th><th></th></tr></thead>
          <tbody>
            @for (u of users(); track u.userKey) {
              <tr>
                <td>{{ u.userKey }}</td>
                <td class="mono">{{ u.principals.join(', ') || '—' }}</td>
                <td><button type="button" class="link" (click)="edit(u)">Sửa</button></td>
              </tr>
            } @empty {
              <tr><td colspan="3" class="muted">Chưa có ánh xạ nào.</td></tr>
            }
          </tbody>
        </table>
      </div>

      <div class="card">
        <h2>Cây phân quyền (con thuộc cha)</h2>
        <p class="muted">
          Mỗi dòng <span class="mono">con &gt; cha</span>: thành viên của nhóm con đương nhiên có quyền của nhóm cha.
          Ví dụ <span class="mono">group:ke-toan-hn &gt; group:ke-toan</span>. Lưu sẽ thay toàn bộ cây của hệ thống này.
        </p>
        <textarea rows="6" class="grow" placeholder="group:ke-toan-hn > group:ke-toan" [ngModel]="edgesText()" (ngModelChange)="edgesText.set($event)"></textarea>
        <div class="row end"><button type="button" class="btn" (click)="saveEdges()">Lưu cây phân quyền</button></div>
      </div>
    </div>
  `,
})
export class AclPage implements OnInit {
  private readonly api = inject(ApiService);

  protected readonly users = signal<UserPrincipals[]>([]);
  protected readonly userKey = signal('');
  protected readonly principals = signal('');
  protected readonly edgesText = signal('');
  protected readonly error = signal('');
  protected readonly message = signal('');

  ngOnInit(): void {
    void this.reload();
  }

  private async reload(): Promise<void> {
    try {
      this.users.set(await this.api.listUserPrincipals());
      this.edgesText.set((await this.api.listPrincipalEdges()).map(e => `${e.child} > ${e.parent}`).join('\n'));
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected edit(u: UserPrincipals): void {
    this.userKey.set(u.userKey);
    this.principals.set(u.principals.join(', '));
  }

  protected async save(): Promise<void> {
    this.error.set('');
    this.message.set('');
    try {
      const list = this.principals().split(',').map(p => p.trim()).filter(Boolean);
      await this.api.replaceUserPrincipals(this.userKey().trim(), list);
      this.message.set(`Đã lưu quyền cho ${this.userKey().trim()}.`);
      await this.reload();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  protected async saveEdges(): Promise<void> {
    this.error.set('');
    this.message.set('');
    const edges: PrincipalEdge[] = [];
    for (const line of this.edgesText().split('\n').map(l => l.trim()).filter(Boolean)) {
      const [child, parent, ...rest] = line.split('>').map(p => p.trim());
      if (!child || !parent || rest.length) {
        this.error.set(`Dòng "${line}" sai định dạng, cần "con > cha".`);
        return;
      }
      edges.push({ child, parent });
    }
    try {
      const saved = await this.api.replacePrincipalEdges(edges);
      this.edgesText.set(saved.map(e => `${e.child} > ${e.parent}`).join('\n'));
      this.message.set(`Đã lưu cây phân quyền (${saved.length} quan hệ).`);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }
}
