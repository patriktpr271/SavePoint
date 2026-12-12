import React, { Fragment, useCallback, useEffect, useState } from 'react';
import { Link, useOutletContext, useSearchParams } from 'react-router-dom';
import { ChevronDown, ChevronRight, Search } from 'lucide-react';
import { useConfirm } from '../../contexts/ConfirmContext';
import {
  adminApi,
  reasonSummary,
  type AdminList,
  type AdminListPage,
  type AdminListReport,
  type ListVisibility,
} from '../../lib/adminApi';
import type { AdminOutletContext } from './AdminLayout';

type Tab = 'reported' | 'flagged' | 'all';

const tabs: { value: Tab; label: string }[] = [
  { value: 'reported', label: 'Reported' },
  { value: 'flagged', label: 'Flagged' },
  { value: 'all', label: 'All lists' },
];

const visibilities: { value: ListVisibility; label: string }[] = [
  { value: 'all', label: 'All' },
  { value: 'public', label: 'Public' },
  { value: 'private', label: 'Private' },
];

const toTab = (value: string | null): Tab => (value === 'all' || value === 'flagged' ? value : 'reported');
const toVisibility = (value: string | null): ListVisibility =>
  value === 'public' || value === 'private' ? value : 'all';

const dateTime = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' });

/** The open reports on one list, loaded when the admin expands its row. */
const ReportsRow: React.FC<{ listId: string; colSpan: number }> = ({ listId, colSpan }) => {
  const [reports, setReports] = useState<AdminListReport[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    adminApi.listReports(listId).then(setReports, (e: Error) => setError(e.message));
  }, [listId]);

  return (
    <tr className="bg-base-200/50">
      <td colSpan={colSpan}>
        {error ? (
          <p role="alert" className="text-sm text-error">The reports couldn’t be loaded. {error}</p>
        ) : !reports ? (
          <span className="loading loading-spinner loading-sm" aria-label="Loading reports" />
        ) : (
          <ul className="flex flex-col gap-3 py-1">
            {reports.map((r) => (
              <li key={r.id} className="text-sm">
                <span className="font-semibold">{r.reason}</span>
                <span className="text-muted"> · @{r.reporterUserName} · {dateTime.format(new Date(r.createdAt))}</span>
                {r.note && <p className="mt-0.5 max-w-3xl whitespace-pre-line text-base-content/85">{r.note}</p>}
              </li>
            ))}
          </ul>
        )}
      </td>
    </tr>
  );
};

const AdminListsPage: React.FC = () => {
  const confirm = useConfirm();
  const { refreshReportCount } = useOutletContext<AdminOutletContext>();
  const [params, setParams] = useSearchParams();
  const tab = toTab(params.get('tab'));
  const visibility = toVisibility(params.get('visibility'));
  const page = Math.max(1, Number(params.get('page')) || 1);
  const search = params.get('q') ?? '';

  const [searchInput, setSearchInput] = useState(search);
  const [data, setData] = useState<AdminListPage | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<{ text: string; tone: 'ok' | 'error' } | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [expandedId, setExpandedId] = useState<string | null>(null);

  const updateParams = useCallback(
    (next: { tab?: Tab; visibility?: ListVisibility; page?: number; q?: string }) => {
      const merged = new URLSearchParams(params);
      const set = (key: string, value: string | undefined, fallback: string) =>
        !value || value === fallback ? merged.delete(key) : merged.set(key, value);
      if (next.tab !== undefined) set('tab', next.tab, 'reported');
      if (next.visibility !== undefined) set('visibility', next.visibility, 'all');
      if (next.q !== undefined) set('q', next.q, '');
      set('page', String(next.page ?? 1), '1');
      setParams(merged, { replace: true });
    },
    [params, setParams],
  );

  useEffect(() => {
    if (searchInput.trim() === search) return;
    const id = window.setTimeout(() => updateParams({ q: searchInput.trim() }), 300);
    return () => window.clearTimeout(id);
  }, [searchInput, search, updateParams]);

  const load = useCallback(async () => {
    setLoading(true);
    try {
      setData(
        tab === 'reported'
          ? await adminApi.reportedLists(page)
          : tab === 'flagged'
            ? await adminApi.flaggedLists(page)
            : await adminApi.lists({ search, visibility, page }),
      );
      setError(null);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setLoading(false);
    }
  }, [tab, search, visibility, page]);

  useEffect(() => {
    setExpandedId(null);
    load();
  }, [load]);

  const handleDelete = async (list: AdminList) => {
    const ok = await confirm({
      title: `Delete “${list.name}” by @${list.ownerUserName}?`,
      body: list.isDefault
        ? `This is one of their built-in lists. Its ${list.gameCount} games and description are removed, and it comes back empty the next time they use it. This can’t be undone.`
        : `The list and its ${list.gameCount} games are removed for good. This can’t be undone.`,
      confirmLabel: 'Delete list',
      danger: true,
    });
    if (!ok) return;
    await act(list, () => adminApi.deleteList(list.id), `Deleted “${list.name}”.`);
  };

  const handleDismiss = (list: AdminList) =>
    act(list, () => adminApi.dismissListReports(list.id), `Dismissed the reports on “${list.name}”.`);

  const handleClearFlag = (list: AdminList) =>
    act(list, () => adminApi.clearListFlag(list.id), `Marked “${list.name}” as fine.`);

  const act = async (list: AdminList, run: () => Promise<void>, done: string) => {
    setBusyId(list.id);
    setNotice(null);
    try {
      await run();
      setNotice({ text: done, tone: 'ok' });
      await load();
      refreshReportCount();
    } catch (e) {
      setNotice({ text: (e as Error).message, tone: 'error' });
    } finally {
      setBusyId(null);
    }
  };

  const from = data && data.totalCount > 0 ? (data.pageNumber - 1) * data.pageSize + 1 : 0;
  const to = data ? Math.min(data.pageNumber * data.pageSize, data.totalCount) : 0;
  const colSpan = 5;

  return (
    <section aria-labelledby="lists-heading">
      <h2 id="lists-heading" className="sr-only">Lists</h2>

      <div className="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
        <div role="group" aria-label="Show" className="join">
          {tabs.map((t) => (
            <button
              key={t.value}
              type="button"
              aria-pressed={tab === t.value}
              onClick={() => updateParams({ tab: t.value })}
              className={`btn btn-sm join-item ${tab === t.value ? 'btn-primary' : 'border-base-300 bg-base-100 font-medium'}`}
            >
              {t.label}
            </button>
          ))}
        </div>

        {tab === 'all' && (
          <div className="flex flex-col gap-3 sm:flex-row sm:items-center">
            <div role="group" aria-label="Visibility" className="join">
              {visibilities.map((v) => (
                <button
                  key={v.value}
                  type="button"
                  aria-pressed={visibility === v.value}
                  onClick={() => updateParams({ visibility: v.value })}
                  className={`btn btn-sm join-item ${visibility === v.value ? 'btn-neutral' : 'border-base-300 bg-base-100 font-medium'}`}
                >
                  {v.label}
                </button>
              ))}
            </div>
            <label className="input input-sm h-9 w-full border-base-300 bg-base-100 sm:w-72">
              <Search size={15} className="text-subtle" aria-hidden="true" />
              <span className="sr-only">Search lists</span>
              <input
                type="search"
                placeholder="Name, description or owner"
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
              />
            </label>
          </div>
        )}
      </div>

      <p role="status" className={`mt-4 min-h-5 text-sm ${notice?.tone === 'error' ? 'text-error' : 'text-base-content/80'}`}>
        {notice?.text}
      </p>

      {error ? (
        <p role="alert" className="mt-2 text-error">The lists couldn’t be loaded. {error}</p>
      ) : (
        <div className="mt-2 overflow-x-auto rounded-[var(--radius-box)] border border-base-300 bg-base-100">
          <table className={`table max-sm:table-sm ${loading ? 'opacity-60' : ''}`} aria-busy={loading}>
            <thead>
              <tr className="text-muted">
                <th scope="col">List</th>
                <th scope="col">Reports</th>
                <th scope="col" className="hidden text-right sm:table-cell">Games</th>
                <th scope="col" className="hidden sm:table-cell">Visibility</th>
                <th scope="col"><span className="sr-only">Actions</span></th>
              </tr>
            </thead>
            <tbody>
              {data?.items.map((l) => {
                const expanded = expandedId === l.id;
                return (
                  <Fragment key={l.id}>
                    <tr>
                      <td className="max-w-md">
                        <div className="flex items-baseline gap-2">
                          <Link to={`/lists/${l.id}`} className="truncate font-semibold text-base-content underline-offset-4 hover:underline">
                            {l.name}
                          </Link>
                          {l.isDefault && <span className="shrink-0 text-xs text-muted">built-in</span>}
                        </div>
                        <div className="truncate text-xs text-muted">by @{l.ownerUserName}</div>
                        {l.description && <p className="mt-1 line-clamp-2 text-sm text-base-content/80">{l.description}</p>}
                        {l.moderationFlag && (
                          <p className="mt-1 text-xs text-base-content/80">
                            <span className="badge badge-warning badge-sm mr-1.5">Flagged</span>
                            {l.moderationFlag}
                          </p>
                        )}
                      </td>
                      <td className="whitespace-nowrap">
                        {l.openReportCount > 0 ? (
                          <button
                            type="button"
                            className="inline-flex items-start gap-1 text-left"
                            aria-expanded={expanded}
                            aria-label={`${expanded ? 'Hide' : 'Show'} ${l.openReportCount} ${l.openReportCount === 1 ? 'report' : 'reports'} on “${l.name}”`}
                            onClick={() => setExpandedId(expanded ? null : l.id)}
                          >
                            {expanded ? <ChevronDown size={15} className="mt-0.5" aria-hidden="true" /> : <ChevronRight size={15} className="mt-0.5" aria-hidden="true" />}
                            <span>
                              <span className="font-semibold tabular-nums">{l.openReportCount}</span>
                              <span className="block text-xs text-muted">{reasonSummary(l.openReportsByReason)}</span>
                            </span>
                          </button>
                        ) : (
                          <span className="text-muted">—</span>
                        )}
                      </td>
                      <td className="hidden text-right tabular-nums sm:table-cell">{l.gameCount}</td>
                      <td className="hidden sm:table-cell">{l.isPublic ? 'Public' : 'Private'}</td>
                      <td className="whitespace-nowrap text-right">
                        {l.openReportCount > 0 && (
                          <button type="button" className="btn btn-ghost btn-sm" disabled={busyId === l.id} onClick={() => handleDismiss(l)}>
                            Dismiss
                          </button>
                        )}
                        {l.moderationFlag && (
                          <button type="button" className="btn btn-ghost btn-sm" disabled={busyId === l.id} onClick={() => handleClearFlag(l)}>
                            Mark as fine
                          </button>
                        )}
                        <button type="button" className="btn btn-ghost btn-sm text-error" disabled={busyId === l.id} onClick={() => handleDelete(l)}>
                          Delete
                        </button>
                      </td>
                    </tr>
                    {expanded && <ReportsRow listId={l.id} colSpan={colSpan} />}
                  </Fragment>
                );
              })}
              {data && data.items.length === 0 && (
                <tr>
                  <td colSpan={colSpan} className="py-10 text-center text-base-content/75">
                    {tab === 'reported'
                      ? 'Nothing reported right now.'
                      : tab === 'flagged'
                        ? 'Nothing flagged by the content check.'
                        : search ? `No lists match “${search}”.` : 'No lists here yet.'}
                  </td>
                </tr>
              )}
              {!data && loading && (
                <tr>
                  <td colSpan={colSpan} className="py-10 text-center">
                    <span className="loading loading-spinner loading-md" aria-label="Loading lists" />
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      )}

      {data && data.totalCount > 0 && (
        <div className="mt-4 flex flex-wrap items-center justify-between gap-3 text-sm text-muted">
          <span>
            {from}–{to} of {data.totalCount} {data.totalCount === 1 ? 'list' : 'lists'}
          </span>
          {data.totalPages > 1 && (
            <div className="join">
              <button
                type="button"
                className="btn btn-sm join-item border-base-300 bg-base-100"
                disabled={page <= 1}
                onClick={() => updateParams({ page: page - 1 })}
              >
                Previous
              </button>
              <button
                type="button"
                className="btn btn-sm join-item border-base-300 bg-base-100"
                disabled={page >= data.totalPages}
                onClick={() => updateParams({ page: page + 1 })}
              >
                Next
              </button>
            </div>
          )}
        </div>
      )}
    </section>
  );
};

export default AdminListsPage;
