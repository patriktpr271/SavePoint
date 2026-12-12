import { afterEach, describe, expect, it, vi } from 'vitest';
import { adminApi, reasonSummary } from './adminApi';

const okJson = (body: unknown) =>
  Promise.resolve(new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } }));

describe('adminApi list moderation', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('lists() sends search, visibility and paging', async () => {
    const fetchMock = vi.fn(() => okJson({ items: [], totalCount: 0, pageNumber: 2, pageSize: 25, totalPages: 0 }));
    vi.stubGlobal('fetch', fetchMock);

    await adminApi.lists({ search: 'x', visibility: 'private', page: 2 });

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/admin/lists?search=x&visibility=private&page=2&pageSize=25',
      expect.objectContaining({ credentials: 'include' }),
    );
  });

  it('reportedLists() asks for the given page', async () => {
    const fetchMock = vi.fn(() => okJson({ items: [], totalCount: 0, pageNumber: 3, pageSize: 25, totalPages: 0 }));
    vi.stubGlobal('fetch', fetchMock);

    await adminApi.reportedLists(3);

    expect(fetchMock).toHaveBeenCalledWith('/api/admin/lists/reported?page=3&pageSize=25', expect.anything());
  });

  it('deleteList() sends DELETE to the list', async () => {
    const fetchMock = vi.fn(() => Promise.resolve(new Response(null, { status: 204 })));
    vi.stubGlobal('fetch', fetchMock);

    await adminApi.deleteList('abc');

    expect(fetchMock).toHaveBeenCalledWith('/api/admin/lists/abc', expect.objectContaining({ method: 'DELETE' }));
  });

  it('dismissListReports() posts to dismiss-reports', async () => {
    const fetchMock = vi.fn(() => Promise.resolve(new Response(null, { status: 204 })));
    vi.stubGlobal('fetch', fetchMock);

    await adminApi.dismissListReports('abc');

    expect(fetchMock).toHaveBeenCalledWith('/api/admin/lists/abc/dismiss-reports', expect.objectContaining({ method: 'POST' }));
  });
});

describe('reasonSummary', () => {
  it('lists reasons by count, most first', () => {
    expect(reasonSummary({ Spam: 1, Offensive: 3 })).toBe('offensive ×3 · spam ×1');
  });

  it('is empty without reports', () => {
    expect(reasonSummary({})).toBe('');
  });
});
