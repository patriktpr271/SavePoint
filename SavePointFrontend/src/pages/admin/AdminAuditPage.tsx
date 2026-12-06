import React, { useEffect, useState } from 'react';
import { adminApi, AdminAuditEntry, AdminAuditPage as AuditPage } from '../../lib/adminApi';
import Pagination from '../../components/Pagination';

/** The server stores UTC without a zone marker; read it as UTC. */
const formatDateTime = (value: string) =>
  new Date(/[zZ]|[+-]\d\d:\d\d$/.test(value) ? value : `${value}Z`).toLocaleString('en-GB', {
    day: 'numeric',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  });

const describe = (entry: AdminAuditEntry) => {
  const target = entry.targetUserName ?? 'an account';
  switch (entry.action) {
    case 'GrantAdmin':
      return `made ${target} an admin`;
    case 'RevokeAdmin':
      return `removed admin access from ${target}`;
    case 'Suspend':
      return `suspended ${target}`;
    case 'Restore':
      return `restored ${target}`;
    case 'Delete':
      return `deleted the account ${target}`;
    case 'DeleteList':
      return `deleted a list by ${target}`;
    case 'DismissListReports':
      return `dismissed the reports on a list by ${target}`;
    default:
      return `${entry.action} ${target}`;
  }
};

/** Who did what in the admin area, newest first. Entries can't be edited or removed from here. */
const AdminAuditPage: React.FC = () => {
  const [page, setPage] = useState(1);
  const [data, setData] = useState<AuditPage | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    setError(null);
    adminApi
      .audit(page)
      .then((result) => !cancelled && setData(result))
      .catch((e: Error) => !cancelled && setError(e.message));
    return () => {
      cancelled = true;
    };
  }, [page]);

  if (error) {
    return <p role="alert" className="text-error">The audit log couldn’t be loaded. {error}</p>;
  }
  if (!data) {
    return <span className="loading loading-spinner loading-md" aria-label="Loading audit log" />;
  }

  return (
    <section aria-labelledby="audit-heading">
      <h2 id="audit-heading" className="text-xl sm:text-2xl">Audit log</h2>
      <p className="mt-1 text-sm text-muted">
        Every change made in the admin area: admin access, suspensions, account deletions and list moderation.
      </p>

      {data.items.length === 0 ? (
        <p className="mt-5 border-l-2 border-base-300 py-1 pl-4 text-sm text-base-content/75">
          Nothing yet. Actions on the Users tab show up here.
        </p>
      ) : (
        <>
          <ol className="mt-5 divide-y divide-base-300 rounded-[var(--radius-box)] border border-base-300 bg-base-100 text-sm">
            {data.items.map((entry) => (
              <li key={entry.id} className="flex flex-col gap-1 px-4 py-3 sm:flex-row sm:items-baseline sm:gap-6">
                <time className="w-44 shrink-0 tabular-nums text-muted" dateTime={entry.createdAt}>
                  {formatDateTime(entry.createdAt)}
                </time>
                <span>
                  <span className="font-medium">{entry.actorUserName}</span> {describe(entry)}
                  {entry.details && <span className="text-muted"> ({entry.details})</span>}
                </span>
              </li>
            ))}
          </ol>
          {data.totalPages > 1 && (
            <div className="mt-6">
              <Pagination
                currentPage={data.pageNumber}
                totalPages={data.totalPages}
                onPageChange={setPage}
                hasNextPage={data.pageNumber < data.totalPages}
                hasPreviousPage={data.pageNumber > 1}
              />
            </div>
          )}
        </>
      )}
    </section>
  );
};

export default AdminAuditPage;
