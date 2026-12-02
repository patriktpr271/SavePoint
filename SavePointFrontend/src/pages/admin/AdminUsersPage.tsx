import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { MoreHorizontal, Search, ShieldCheck, ShieldOff, Ban, RotateCcw, Trash2 } from 'lucide-react';
import { useAuth } from '../../contexts/AuthContext';
import { useConfirm } from '../../contexts/ConfirmContext';
import { adminApi, AdminUser, AdminUserPage, UserFilter } from '../../lib/adminApi';

const filters: { value: UserFilter; label: string }[] = [
  { value: 'all', label: 'Everyone' },
  { value: 'admins', label: 'Admins' },
  { value: 'suspended', label: 'Suspended' },
];

const toFilter = (value: string | null): UserFilter =>
  value === 'admins' || value === 'suspended' ? value : 'all';

/** One row's action menu. Self and admin rows get fewer actions; the server enforces the same rules. */
const RowActions: React.FC<{
  target: AdminUser;
  isSelf: boolean;
  busy: boolean;
  onAction: (action: 'promote' | 'demote' | 'suspend' | 'restore' | 'delete', user: AdminUser) => void;
}> = ({ target, isSelf, busy, onAction }) => {
  const ref = useRef<HTMLDetailsElement>(null);
  // The table scrolls sideways on small screens, which would clip an absolutely placed menu,
  // so the open menu is pinned to the viewport next to its button instead.
  const [menuStyle, setMenuStyle] = useState<React.CSSProperties>();

  useEffect(() => {
    const close = (e: Event) => {
      const el = ref.current;
      if (el?.open && !(e.type === 'click' && el.contains(e.target as Node))) el.open = false;
    };
    document.addEventListener('click', close);
    window.addEventListener('resize', close);
    window.addEventListener('scroll', close, true);
    return () => {
      document.removeEventListener('click', close);
      window.removeEventListener('resize', close);
      window.removeEventListener('scroll', close, true);
    };
  }, []);

  const onToggle = () => {
    const el = ref.current;
    if (!el?.open) return;
    const rect = el.getBoundingClientRect();
    const right = window.innerWidth - rect.right;
    const openUp = rect.bottom + 190 > window.innerHeight;
    setMenuStyle(
      openUp
        ? { position: 'fixed', right, bottom: window.innerHeight - rect.top + 4, top: 'auto' }
        : { position: 'fixed', right, top: rect.bottom + 4 },
    );
  };

  const run = (action: Parameters<typeof onAction>[0]) => {
    if (ref.current) ref.current.open = false;
    onAction(action, target);
  };

  if (isSelf) {
    return <span className="whitespace-nowrap text-xs text-muted">You</span>;
  }

  return (
    <details ref={ref} className="dropdown dropdown-end" onToggle={onToggle}>
      <summary
        className={`btn btn-ghost btn-square btn-sm list-none [&::-webkit-details-marker]:hidden ${busy ? 'btn-disabled' : ''}`}
        aria-label={`Actions for ${target.displayName || target.userName}`}
      >
        {busy ? <span className="loading loading-spinner loading-xs" /> : <MoreHorizontal size={18} aria-hidden="true" />}
      </summary>
      <ul style={menuStyle} className="menu dropdown-content z-40 w-56 rounded-[var(--radius-box)] border border-base-300 bg-base-100 p-1.5 shadow-xl">
        {target.isAdmin ? (
          <li>
            <button type="button" onClick={() => run('demote')}>
              <ShieldOff size={16} aria-hidden="true" /> Remove admin access
            </button>
          </li>
        ) : (
          !target.isSuspended && (
            <li>
              <button type="button" onClick={() => run('promote')}>
                <ShieldCheck size={16} aria-hidden="true" /> Make admin
              </button>
            </li>
          )
        )}
        {!target.isAdmin &&
          (target.isSuspended ? (
            <li>
              <button type="button" onClick={() => run('restore')}>
                <RotateCcw size={16} aria-hidden="true" /> Restore account
              </button>
            </li>
          ) : (
            <li>
              <button type="button" onClick={() => run('suspend')}>
                <Ban size={16} aria-hidden="true" /> Suspend account
              </button>
            </li>
          ))}
        {!target.isAdmin && (
          <li className="mt-1 border-t border-base-300 pt-1">
            <button type="button" className="text-error" onClick={() => run('delete')}>
              <Trash2 size={16} aria-hidden="true" /> Delete account
            </button>
          </li>
        )}
      </ul>
    </details>
  );
};

const AdminUsersPage: React.FC = () => {
  const { user: me } = useAuth();
  const confirm = useConfirm();
  const [params, setParams] = useSearchParams();
  const filter = toFilter(params.get('filter'));
  const page = Math.max(1, Number(params.get('page')) || 1);
  const search = params.get('q') ?? '';

  const [searchInput, setSearchInput] = useState(search);
  const [data, setData] = useState<AdminUserPage | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<{ text: string; tone: 'ok' | 'error' } | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);

  const updateParams = useCallback(
    (next: { filter?: UserFilter; page?: number; q?: string }) => {
      const merged = new URLSearchParams(params);
      const set = (key: string, value: string | undefined, fallback: string) =>
        !value || value === fallback ? merged.delete(key) : merged.set(key, value);
      if (next.filter !== undefined) set('filter', next.filter, 'all');
      if (next.q !== undefined) set('q', next.q, '');
      set('page', String(next.page ?? 1), '1');
      setParams(merged, { replace: true });
    },
    [params, setParams],
  );

  // Search as you type, after a short pause.
  useEffect(() => {
    if (searchInput.trim() === search) return;
    const id = window.setTimeout(() => updateParams({ q: searchInput.trim() }), 300);
    return () => window.clearTimeout(id);
  }, [searchInput, search, updateParams]);

  const load = useCallback(async () => {
    setLoading(true);
    try {
      setData(await adminApi.users({ search, filter, page }));
      setError(null);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setLoading(false);
    }
  }, [search, filter, page]);

  useEffect(() => {
    load();
  }, [load]);

  const handleAction = async (action: 'promote' | 'demote' | 'suspend' | 'restore' | 'delete', target: AdminUser) => {
    const name = target.displayName || target.userName;
    const dialogs = {
      promote: {
        title: `Make ${name} an admin?`,
        body: 'They will be able to manage every account, including yours, and open the Hangfire dashboard.',
        confirmLabel: 'Make admin',
      },
      demote: {
        title: `Remove admin access from ${name}?`,
        body: 'They keep their account, reviews and lists, but lose access to this area.',
        confirmLabel: 'Remove admin access',
      },
      suspend: {
        title: `Suspend ${name}?`,
        body: 'They are signed out within a minute and can’t sign in until you restore the account. Their reviews and lists stay visible.',
        confirmLabel: 'Suspend account',
        danger: true,
      },
      restore: null,
      delete: {
        title: `Delete ${name}’s account?`,
        body: `This removes the account with its ${target.reviewCount} reviews and all of its lists. It can’t be undone.`,
        confirmLabel: 'Delete account',
        danger: true,
      },
    } as const;

    const dialog = dialogs[action];
    if (dialog && !(await confirm(dialog))) return;

    setBusyId(target.id);
    setNotice(null);
    try {
      if (action === 'delete') {
        await adminApi.remove(target.id);
        setNotice({ text: `Deleted ${name}’s account.`, tone: 'ok' });
        await load();
        return;
      }

      const updated =
        action === 'promote' ? await adminApi.setAdmin(target.id, true)
        : action === 'demote' ? await adminApi.setAdmin(target.id, false)
        : action === 'suspend' ? await adminApi.suspend(target.id)
        : await adminApi.restore(target.id);

      const done = {
        promote: `${name} is now an admin.`,
        demote: `${name} is no longer an admin.`,
        suspend: `Suspended ${name}.`,
        restore: `Restored ${name}’s account.`,
      }[action];
      setNotice({ text: done, tone: 'ok' });

      // Drop the row if it no longer matches the active filter; otherwise update it in place.
      const stillMatches =
        filter === 'all' || (filter === 'admins' && updated.isAdmin) || (filter === 'suspended' && updated.isSuspended);
      if (stillMatches) {
        setData((d) => d && { ...d, items: d.items.map((u) => (u.id === updated.id ? updated : u)) });
      } else {
        await load();
      }
    } catch (e) {
      setNotice({ text: (e as Error).message, tone: 'error' });
    } finally {
      setBusyId(null);
    }
  };

  const from = data && data.totalCount > 0 ? (data.pageNumber - 1) * data.pageSize + 1 : 0;
  const to = data ? Math.min(data.pageNumber * data.pageSize, data.totalCount) : 0;

  return (
    <section aria-labelledby="users-heading">
      <h2 id="users-heading" className="sr-only">Users</h2>

      <div className="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
        <div role="group" aria-label="Show" className="join">
          {filters.map((f) => (
            <button
              key={f.value}
              type="button"
              aria-pressed={filter === f.value}
              onClick={() => updateParams({ filter: f.value })}
              className={`btn btn-sm join-item ${filter === f.value ? 'btn-primary' : 'border-base-300 bg-base-100 font-medium'}`}
            >
              {f.label}
            </button>
          ))}
        </div>

        <label className="input input-sm h-9 w-full border-base-300 bg-base-100 sm:w-80">
          <Search size={15} className="text-subtle" aria-hidden="true" />
          <span className="sr-only">Search users</span>
          <input
            type="search"
            placeholder="Name, username or email"
            value={searchInput}
            onChange={(e) => setSearchInput(e.target.value)}
          />
        </label>
      </div>

      <p role="status" className={`mt-4 min-h-5 text-sm ${notice?.tone === 'error' ? 'text-error' : 'text-base-content/80'}`}>
        {notice?.text}
      </p>

      {error ? (
        <p role="alert" className="mt-2 text-error">The user list couldn’t be loaded. {error}</p>
      ) : (
        <div className="mt-2 overflow-x-auto rounded-[var(--radius-box)] border border-base-300 bg-base-100">
          <table className={`table max-sm:table-sm ${loading ? 'opacity-60' : ''}`} aria-busy={loading}>
            <thead>
              <tr className="text-muted">
                <th scope="col">User</th>
                <th scope="col" className="hidden md:table-cell">Email</th>
                <th scope="col">Access</th>
                <th scope="col" className="hidden text-right sm:table-cell">Reviews</th>
                <th scope="col" className="hidden text-right sm:table-cell">Lists</th>
                <th scope="col"><span className="sr-only">Actions</span></th>
              </tr>
            </thead>
            <tbody>
              {data?.items.map((u) => (
                <tr key={u.id} className={u.isSuspended ? 'text-base-content/60' : undefined}>
                  <td>
                    <div className="flex items-center gap-3">
                      <span className="grid size-8 shrink-0 place-items-center rounded-full bg-base-300 text-sm font-bold" aria-hidden="true">
                        {(u.displayName || u.userName).trim().charAt(0).toUpperCase()}
                      </span>
                      <div className="min-w-0">
                        <div className="truncate font-semibold text-base-content">{u.displayName || u.userName}</div>
                        <div className="truncate text-xs text-muted">@{u.userName}</div>
                        <div className="truncate text-xs text-muted md:hidden">{u.email}</div>
                      </div>
                    </div>
                  </td>
                  <td className="hidden max-w-64 truncate md:table-cell">{u.email}</td>
                  <td className="whitespace-nowrap">
                    {u.isSuspended ? (
                      <span className="font-medium text-error">Suspended</span>
                    ) : u.isAdmin ? (
                      <span className="inline-flex items-center gap-1.5 font-semibold text-base-content">
                        <ShieldCheck size={15} aria-hidden="true" /> Admin
                      </span>
                    ) : (
                      'Member'
                    )}
                  </td>
                  <td className="hidden text-right tabular-nums sm:table-cell">{u.reviewCount}</td>
                  <td className="hidden text-right tabular-nums sm:table-cell">{u.listCount}</td>
                  <td className="text-right">
                    <RowActions target={u} isSelf={u.id === me?.id} busy={busyId === u.id} onAction={handleAction} />
                  </td>
                </tr>
              ))}
              {data && data.items.length === 0 && (
                <tr>
                  <td colSpan={6} className="py-10 text-center text-base-content/75">
                    {search
                      ? `No users match “${search}”.`
                      : filter === 'suspended'
                        ? 'No accounts are suspended.'
                        : 'No users here yet.'}
                  </td>
                </tr>
              )}
              {!data && loading && (
                <tr>
                  <td colSpan={6} className="py-10 text-center">
                    <span className="loading loading-spinner loading-md" aria-label="Loading users" />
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
            {from}–{to} of {data.totalCount} {data.totalCount === 1 ? 'user' : 'users'}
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

export default AdminUsersPage;
