import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthService } from './auth.service';
import {
  AskEvent, AuditPage, DocumentAclEntry, LibraryTree, ChatSessionDetail, ChatSessionItem, Connector, ConnectorRun, ConnectorSyncResult, CreatedConnector, DocumentDetail, DocumentPage, DocumentTree,
  DocumentVersion, RelatedDocuments, SearchFilterValue, SearchResult, Tenant, TrashList, UploadResult, UserPrincipals, ConnectorType,
} from './models';

/** Lấy thông báo lỗi tiếng Việt từ response `{ error }` của server. */
export function errorMessage(e: unknown): string {
  const err = e as { error?: { error?: string; errors?: Record<string, string[]> }; status?: number; message?: string };
  if (err?.error?.error) return err.error.error;
  const first = err?.error?.errors ? Object.values(err.error.errors).flat()[0] : null;
  if (first) return first;
  if (err?.status === 403) return 'Bạn không có quyền thực hiện thao tác này.';
  if (err?.status === 0) return 'Không kết nối được máy chủ.';
  return err?.message ?? 'Có lỗi xảy ra.';
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);

  search(query: string, filter: SearchFilterValue, page = 1, pageSize = 10): Promise<SearchResult> {
    return firstValueFrom(this.http.post<SearchResult>('/api/search', { query, page, pageSize, ...filter }));
  }

  /** Gửi một file để tìm tài liệu liên quan trong phạm vi quyền; file không được lưu vào kho. */
  searchByFile(file: File, question = '', sessionId: number | null = null): Promise<RelatedDocuments> {
    const form = new FormData();
    form.append('file', file);
    if (question.trim()) form.append('question', question.trim());
    if (sessionId !== null) form.append('sessionId', String(sessionId));
    return firstValueFrom(this.http.post<RelatedDocuments>('/api/search/by-file', form));
  }

  /** Hỏi đáp có streaming (SSE qua fetch vì EventSource không gửi được header Authorization). */
  async askStream(question: string, filter: SearchFilterValue, sessionId: number | null,
                  onEvent: (e: AskEvent) => void, signal: AbortSignal): Promise<void> {
    const res = await fetch('/api/ask/stream', {
      method: 'POST',
      signal,
      headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${this.auth.token}` },
      body: JSON.stringify({ question, sessionId, ...filter }),
    });
    if (!res.ok || !res.body) {
      const body = await res.json().catch(() => null);
      throw new Error(body?.error ?? `Không hỏi được (${res.status}).`);
    }

    const reader = res.body.pipeThrough(new TextDecoderStream()).getReader();
    let buffer = '';
    for (;;) {
      const { done, value } = await reader.read();
      if (done) break;
      buffer += value;
      let sep: number;
      while ((sep = buffer.indexOf('\n\n')) >= 0) {
        const block = buffer.slice(0, sep);
        buffer = buffer.slice(sep + 2);
        const data = block.split('\n').find(l => l.startsWith('data: '))?.slice(6);
        if (data) onEvent(JSON.parse(data) as AskEvent);
      }
    }
  }

  listChats(): Promise<ChatSessionItem[]> {
    return firstValueFrom(this.http.get<ChatSessionItem[]>('/api/chats'));
  }

  getChat(id: number): Promise<ChatSessionDetail> {
    return firstValueFrom(this.http.get<ChatSessionDetail>(`/api/chats/${id}`));
  }

  renameChat(id: number, title: string): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/chats/${id}`, { title }));
  }

  deleteChat(id: number): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/chats/${id}`));
  }

  /** Mở file gốc trong tab mới (cần header Authorization nên tải blob rồi mở). #page=N áp dụng cho PDF. */
  async openDocument(id: number, page?: number | null): Promise<void> {
    const tab = window.open('', '_blank'); // mở trước để không bị chặn popup
    try {
      const res = await fetch(`/api/documents/${id}/file`, { headers: { Authorization: `Bearer ${this.auth.token}` } });
      if (!res.ok) {
        throw new Error(res.status === 403 ? 'Bạn không có quyền xem tài liệu này.'
          : res.status === 404 ? 'Không tìm thấy tài liệu.' : `Không mở được tài liệu (${res.status}).`);
      }
      const blob = await res.blob();
      const url = URL.createObjectURL(blob) + (page && blob.type === 'application/pdf' ? `#page=${page}` : '');
      if (tab) tab.location.href = url; else window.open(url, '_blank');
      setTimeout(() => URL.revokeObjectURL(url), 60_000);
    } catch (e) {
      tab?.close();
      throw e;
    }
  }

  listDocuments(p: { status?: number | null; connectorId?: number | null; title?: string; page: number; pageSize: number }): Promise<DocumentPage> {
    let params = new HttpParams().set('page', p.page).set('pageSize', p.pageSize);
    if (p.status !== null && p.status !== undefined) params = params.set('status', p.status);
    if (p.connectorId) params = params.set('connectorId', p.connectorId);
    if (p.title?.trim()) params = params.set('title', p.title.trim());
    return firstValueFrom(this.http.get<DocumentPage>('/api/documents', { params }));
  }

  getDocument(id: number): Promise<DocumentDetail> {
    return firstValueFrom(this.http.get<DocumentDetail>(`/api/documents/${id}`));
  }

  /** Chỉ gửi đề nghị; tài liệu chỉ vào thùng rác khi người có quyền duyệt. */
  requestTrash(id: number, reason: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/documents/${id}/trash-request`, { reason }));
  }

  approveTrash(id: number): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/documents/${id}/trash-approve`, {}));
  }

  rejectTrash(id: number): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/documents/${id}/trash-reject`, {}));
  }

  restoreDocument(id: number): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/documents/${id}/restore`, {}));
  }

  listTrash(): Promise<TrashList> {
    return firstValueFrom(this.http.get<TrashList>('/api/documents/trash'));
  }

  listVersions(id: number): Promise<DocumentVersion[]> {
    return firstValueFrom(this.http.get<DocumentVersion[]>(`/api/documents/${id}/versions`));
  }

  reprocessDocument(id: number): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/documents/${id}/reprocess`, {}));
  }

  uploadDocument(file: File, acl: string[], externalId?: string, path?: string): Promise<UploadResult> {
    const form = new FormData();
    form.append('file', file);
    if (path?.trim()) form.append('path', path.trim());
    acl.forEach(a => form.append('acl', a));
    if (externalId?.trim()) form.append('externalId', externalId.trim());
    return firstValueFrom(this.http.post<UploadResult>('/api/documents', form));
  }

  listConnectors(): Promise<Connector[]> {
    return firstValueFrom(this.http.get<Connector[]>('/api/connectors'));
  }

  createConnector(name: string, type: ConnectorType, configJson: string | null, webhookUrl: string | null): Promise<CreatedConnector> {
    return firstValueFrom(this.http.post<CreatedConnector>('/api/connectors', { name, type, configJson, webhookUrl }));
  }

  setConnectorEnabled(id: number, isEnabled: boolean): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/connectors/${id}/enabled`, { isEnabled }));
  }

  updateConnector(id: number, name: string, configJson: string | null, webhookUrl: string | null): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/connectors/${id}`, { name, configJson, webhookUrl }));
  }

  deleteConnector(id: number): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/connectors/${id}`));
  }

  listConnectorRuns(id: number): Promise<ConnectorRun[]> {
    return firstValueFrom(this.http.get<ConnectorRun[]>(`/api/connectors/${id}/runs`));
  }

  testConnector(id: number): Promise<{ message: string }> {
    return firstValueFrom(this.http.post<{ message: string }>(`/api/connectors/${id}/test`, {}));
  }

  syncConnector(id: number): Promise<ConnectorSyncResult[]> {
    return firstValueFrom(this.http.post<ConnectorSyncResult[]>(`/api/connectors/${id}/sync`, {}));
  }

  rotateApiKey(id: number): Promise<{ apiKey: string }> {
    return firstValueFrom(this.http.post<{ apiKey: string }>(`/api/connectors/${id}/api-key`, {}));
  }

  listUserPrincipals(userKey?: string): Promise<UserPrincipals[]> {
    let params = new HttpParams();
    if (userKey?.trim()) params = params.set('userKey', userKey.trim());
    return firstValueFrom(this.http.get<UserPrincipals[]>('/api/acl/user-principals', { params }));
  }

  replaceUserPrincipals(userKey: string, principals: string[]): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/acl/user-principals/${encodeURIComponent(userKey)}`, { principals }));
  }

  getDocumentTree(): Promise<DocumentTree> {
    return firstValueFrom(this.http.get<DocumentTree>('/api/documents/tree'));
  }

  getLibraryTree(): Promise<LibraryTree> {
    return firstValueFrom(this.http.get<LibraryTree>('/api/folders/tree'));
  }

  createFolder(parentId: number | null, name: string): Promise<{ id: number }> {
    return firstValueFrom(this.http.post<{ id: number }>('/api/folders', { parentId, name, kind: 0 }));
  }

  setFolderAcl(folderId: number, principals: string[], confirmEveryone: boolean): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/folders/${folderId}/acl`, { principals, confirmEveryone }));
  }

  moveDocument(documentId: number, folderId: number | null): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/documents/${documentId}/move`, { folderId }));
  }

  getDocumentAcl(documentId: number): Promise<DocumentAclEntry[]> {
    return firstValueFrom(this.http.get<DocumentAclEntry[]>(`/api/documents/${documentId}/acl`));
  }

  shareDocument(documentId: number, principals: string[], confirmEveryone: boolean): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/documents/${documentId}/shares`, { principals, confirmEveryone }));
  }

  unshareDocument(documentId: number, principals: string[]): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/documents/${documentId}/shares`, { body: { principals } }));
  }

  listTenants(): Promise<Tenant[]> {
    return firstValueFrom(this.http.get<Tenant[]>('/api/tenants'));
  }

  createTenant(code: string, name: string): Promise<unknown> {
    return firstValueFrom(this.http.post('/api/tenants', { code, name }));
  }

  setTenantActive(id: number, isActive: boolean): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/tenants/${id}/active`, { isActive }));
  }

  getEmbedOrigins(tenantId: number): Promise<string[]> {
    return firstValueFrom(this.http.get<string[]>(`/api/tenants/${tenantId}/embed-origins`));
  }

  setEmbedOrigins(tenantId: number, origins: string[]): Promise<string[]> {
    return firstValueFrom(this.http.put<string[]>(`/api/tenants/${tenantId}/embed-origins`, { origins }));
  }

  listAudit(p: { userKey?: string; action?: string; page: number; pageSize: number }): Promise<AuditPage> {
    let params = new HttpParams().set('page', p.page).set('pageSize', p.pageSize);
    if (p.userKey?.trim()) params = params.set('userKey', p.userKey.trim());
    if (p.action) params = params.set('action', p.action);
    return firstValueFrom(this.http.get<AuditPage>('/api/audit', { params }));
  }
}
