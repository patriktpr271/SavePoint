import { apiUrl } from '../services/apiBase';

export interface AdminUser {
  id: string;
  userName: string;
  email: string;
  displayName: string;
  isAdmin: boolean;
  isSuspended: boolean;
  emailConfirmed: boolean;
  reviewCount: number;
  listCount: number;
}

export interface AdminUserPage {
  items: AdminUser[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
}

export interface AdminImportRun {
  jobType: string;
  status: string;
  startedAt: string;
  completedAt: string | null;
  recordsAdded: number;
  recordsUpdated: number;
  recordsFailed: number;
  errorMessage: string | null;
}

export interface AdminOverview {
  userCount: number;
  adminCount: number;
  suspendedCount: number;
  gameCount: number;
  reviewCount: number;
  listCount: number;
  /** Lists with at least one open report. */
  openReportCount: number;
  recentImports: AdminImportRun[];
}

export interface AdminAuditEntry {
  id: number;
  createdAt: string;
  actorUserName: string;
  action: 'GrantAdmin' | 'RevokeAdmin' | 'Suspend' | 'Restore' | 'Delete' | 'DeleteList' | 'DismissListReports' | string;
  targetUserName: string | null;
  details: string | null;
}

export interface AdminAuditPage {
  items: AdminAuditEntry[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
}

export type UserFilter = 'all' | 'admins' | 'suspended';

export interface AdminList {
  id: string;
  name: string;
  description: string;
  ownerId: string;
  ownerUserName: string;
  isPublic: boolean;
  /** A built-in list (Want to play / Finished). */
  isDefault: boolean;
  gameCount: number;
  openReportCount: number;
  openReportsByReason: Record<string, number>;
  latestReportAt: string | null;
  /** Why the automatic content check flagged the list (e.g. "name: blocked word"), or null. */
  moderationFlag: string | null;
}

export interface AdminListPage {
  items: AdminList[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
}

export interface AdminListReport {
  id: string;
  reason: string;
  note: string | null;
  reporterUserName: string;
  createdAt: string;
}

export type ListVisibility = 'all' | 'public' | 'private';

/** "offensive ×3 · spam ×1", most reported reason first. */
export function reasonSummary(byReason: Record<string, number>): string {
  return Object.entries(byReason)
    .sort(([, a], [, b]) => b - a)
    .map(([reason, count]) => `${reason.toLowerCase()} ×${count}`)
    .join(' · ');
}

/** The Hangfire dashboard is served by the backend, next to the API. */
export const hangfireUrl = apiUrl('/hangfire');

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, {
    credentials: 'include',
    ...init,
    headers: { 'Content-Type': 'application/json', ...init?.headers },
  });

  if (!response.ok) {
    let message = `The server answered ${response.status}.`;
    if (response.status === 401) message = 'Your session has ended. Sign in again.';
    if (response.status === 403) message = 'Your account no longer has admin access, or this session needs two-step sign-in.';
    try {
      const body = await response.json();
      if (body?.message) message = body.message;
    } catch {
      // Body was not JSON; keep the status-based message.
    }
    throw new Error(message);
  }

  return response.status === 204 ? (undefined as T) : response.json();
}

export const adminApi = {
  overview: () => request<AdminOverview>('/api/admin/overview'),

  users: (params: { search: string; filter: UserFilter; page: number; pageSize?: number }) => {
    const query = new URLSearchParams({
      search: params.search,
      filter: params.filter,
      page: String(params.page),
      pageSize: String(params.pageSize ?? 25),
    });
    return request<AdminUserPage>(`/api/admin/users?${query}`);
  },

  setAdmin: (id: string, isAdmin: boolean) =>
    request<AdminUser>(`/api/admin/users/${encodeURIComponent(id)}/admin`, {
      method: 'PUT',
      body: JSON.stringify({ isAdmin }),
    }),

  suspend: (id: string) =>
    request<AdminUser>(`/api/admin/users/${encodeURIComponent(id)}/suspend`, { method: 'POST' }),

  restore: (id: string) =>
    request<AdminUser>(`/api/admin/users/${encodeURIComponent(id)}/restore`, { method: 'POST' }),

  audit: (page: number, pageSize = 50) =>
    request<AdminAuditPage>(`/api/admin/audit?page=${page}&pageSize=${pageSize}`),

  remove: (id: string) =>
    request<void>(`/api/admin/users/${encodeURIComponent(id)}`, { method: 'DELETE' }),

  reportedLists: (page: number, pageSize = 25) =>
    request<AdminListPage>(`/api/admin/lists/reported?page=${page}&pageSize=${pageSize}`),

  lists: (params: { search: string; visibility: ListVisibility; page: number; pageSize?: number }) => {
    const query = new URLSearchParams({
      search: params.search,
      visibility: params.visibility,
      page: String(params.page),
      pageSize: String(params.pageSize ?? 25),
    });
    return request<AdminListPage>(`/api/admin/lists?${query}`);
  },

  listReports: (id: string) =>
    request<AdminListReport[]>(`/api/admin/lists/${encodeURIComponent(id)}/reports`),

  deleteList: (id: string) =>
    request<void>(`/api/admin/lists/${encodeURIComponent(id)}`, { method: 'DELETE' }),

  dismissListReports: (id: string) =>
    request<void>(`/api/admin/lists/${encodeURIComponent(id)}/dismiss-reports`, { method: 'POST' }),

  flaggedLists: (page: number, pageSize = 25) =>
    request<AdminListPage>(`/api/admin/lists/flagged?page=${page}&pageSize=${pageSize}`),

  clearListFlag: (id: string) =>
    request<void>(`/api/admin/lists/${encodeURIComponent(id)}/clear-flag`, { method: 'POST' }),
};
