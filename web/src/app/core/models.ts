export enum DocumentStatus { Pending = 0, Processing = 1, Done = 2, Failed = 3 }
export enum ConnectorType { Manual = 0, WatchFolder = 1, Rest = 2, Imap = 3, DbView = 4, Csv = 5 }

export interface Session {
  token: string;
  expiresAt: string;
  userKey: string;
  principals: string[];
  isAdmin: boolean;
  isSuperAdmin: boolean;
  tenantId: number;
}

export interface SearchHit {
  chunkId: number; documentId: number; documentTitle: string;
  pageNumber: number | null; ordinal: number; snippet: string; score: number;
}
export interface SearchResult { page: number; pageSize: number; total: number; items: SearchHit[]; }
/** Kết quả tìm tài liệu liên quan tới file; `reply` và `sources` là lượt đã được server lưu vào phiên chat `sessionId`. */
export interface RelatedDocuments {
  fileName: string; keywords: string[]; items: SearchHit[]; sessionId: number | null; reply: string; sources: AskSource[];
}
export interface SearchFilterValue { connectorId?: number | null; mimeType?: string | null; from?: string | null; to?: string | null; }

export interface AskSource {
  index: number; documentId: number; documentTitle: string; pageNumber: number | null; ordinal: number; chunkId: number; snippet: string;
}
export type AskEvent =
  | { type: 'session'; sessionId: number; text: string }
  | { type: 'rewrite'; text: string }
  | { type: 'mode'; text: string }
  | { type: 'sources'; sources: AskSource[] }
  | { type: 'token'; text: string }
  | { type: 'cited'; cited: number[] }
  | { type: 'error'; text: string }
  | { type: 'done' };

export interface DocumentListItem {
  id: number; title: string; mimeType: string; fileSize: number; status: DocumentStatus; version: number;
  connectorId: number; externalId: string | null; createdAt: string;
  trashRequestedBy?: string | null; trashRequestedAt?: string | null; trashReason?: string | null;
}
export interface DocumentVersion { id: number; version: number; isCurrent: boolean; fileSize: number; createdAt: string; }
/** Một dòng ở thùng rác: yêu cầu xoá đang chờ duyệt (trashedAt = null) hoặc tài liệu đã vào thùng rác. */
export interface TrashItem {
  id: number; title: string; version: number; versionCount: number;
  requestedBy: string | null; requestedAt: string | null; reason: string | null;
  trashedBy: string | null; trashedAt: string | null; purgeAt: string | null;
}
export interface TrashList { pending: TrashItem[]; trashed: TrashItem[]; }
export interface DocumentPage { page: number; pageSize: number; total: number; items: DocumentListItem[]; }
export interface DocumentDetail {
  id: number; title: string; mimeType: string; fileSize: number; status: DocumentStatus; version: number; isCurrent: boolean;
  chunkCount: number; lowConfidenceChunkCount: number; error: string | null;
}
export interface UploadResult { documentId: number; status: DocumentStatus; alreadyExisted: boolean; version: number; }

export interface Connector {
  id: number; name: string; type: ConnectorType; isEnabled: boolean; lastSyncAt: string | null;
  configJson: string | null; webhookUrl: string | null; hasApiKey: boolean;
}
export interface CreatedConnector { id: number; apiKey: string | null; }
export interface ConnectorSyncResult {
  connectorId: number; scanned: number; ingested: number; skipped: number; failed: number; error: string | null;
}

export interface ConnectorRun {
  id: number; startedAt: string; finishedAt: string; scanned: number; ingested: number; skipped: number; failed: number; error: string | null;
}

export interface Tenant { id: number; code: string; name: string; isActive: boolean; }

export interface UserPrincipals { userKey: string; principals: string[]; }

export interface AuditLog { id: number; at: string; userKey: string; action: string; query: string | null; chunkIds: string; documentIds: string; }
export interface AuditPage { page: number; pageSize: number; total: number; items: AuditLog[]; }

export interface ChatSessionItem { id: number; title: string; lastActivityAt: string; }
export interface ChatMessageItem {
  id: number; role: 'user' | 'assistant'; content: string; sources: AskSource[]; isChat: boolean; createdAt: string;
}
export interface ChatSessionDetail { id: number; title: string; messages: ChatMessageItem[]; }

export interface DocumentTreeNode { principal: string; name: string; parentPrincipal: string | null; }
export interface DocumentTreeItem { id: number; title: string; status: number; version: number; departments: string[]; }
export interface DocumentTree { nodes: DocumentTreeNode[]; documents: DocumentTreeItem[]; truncated: boolean; }

/** Kho = thư mục gốc (parentId null). acl chỉ có với quản trị. */
export interface LibraryFolder { id: number; parentId: number | null; name: string; kind: number; acl: string[]; }
export interface LibraryDocument { id: number; title: string; status: number; version: number; folderId: number | null; }
export interface LibraryTree { folders: LibraryFolder[]; documents: LibraryDocument[]; truncated: boolean; }
/** source: 0 thủ công, 1 connector, 2 chia sẻ, 3 kế thừa từ thư mục. */
export interface DocumentAclEntry { principal: string; source: number; }
