import React, { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { ExternalLink } from 'lucide-react';
import { adminApi, AdminImportRun, AdminOverview, hangfireUrl } from '../../lib/adminApi';

const number = new Intl.NumberFormat('en-US');

const formatDateTime = (value: string) =>
  new Date(value).toLocaleString('en-GB', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });

const formatDuration = (run: AdminImportRun) => {
  if (!run.completedAt) return 'Still running';
  const seconds = Math.max(0, Math.round((Date.parse(run.completedAt) - Date.parse(run.startedAt)) / 1000));
  return seconds < 60 ? `${seconds}s` : `${Math.floor(seconds / 60)}m ${seconds % 60}s`;
};

/** Words for job types, as the scheduler stores them in code form. */
const jobName = (jobType: string) =>
  jobType
    .replace(/([a-z])([A-Z])/g, '$1 $2')
    .replace(/_/g, ' ')
    .replace(/^\w/, (c) => c.toUpperCase());

const statusClass: Record<string, string> = {
  Completed: 'text-success',
  Failed: 'text-error',
  Cancelled: 'text-muted',
};

const AdminOverviewPage: React.FC = () => {
  const [overview, setOverview] = useState<AdminOverview | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    adminApi.overview().then(setOverview).catch((e: Error) => setError(e.message));
  }, []);

  if (error) {
    return <p role="alert" className="text-error">The overview couldn’t be loaded. {error}</p>;
  }

  if (!overview) {
    return <span className="loading loading-spinner loading-md" aria-label="Loading overview" />;
  }

  const figures = [
    { label: 'Users', value: overview.userCount, to: '/admin/users' },
    { label: 'Admins', value: overview.adminCount, to: '/admin/users?filter=admins' },
    { label: 'Suspended', value: overview.suspendedCount, to: '/admin/users?filter=suspended' },
    { label: 'Games', value: overview.gameCount },
    { label: 'Reviews', value: overview.reviewCount },
    { label: 'Custom lists', value: overview.listCount, to: '/admin/lists?tab=all' },
    { label: 'Reported lists', value: overview.openReportCount, to: '/admin/lists' },
  ];

  return (
    <div className="flex flex-col gap-12">
      <dl className="grid grid-cols-2 gap-x-8 gap-y-6 sm:grid-cols-3 lg:grid-cols-7">
        {figures.map((f) => (
          <div key={f.label} className="border-l-2 border-base-300 pl-4">
            <dt className="text-sm text-muted">{f.label}</dt>
            <dd className="score text-4xl">
              {f.to ? (
                <Link to={f.to} className="underline-offset-4 hover:underline">
                  {number.format(f.value)}
                </Link>
              ) : (
                number.format(f.value)
              )}
            </dd>
          </div>
        ))}
      </dl>

      <div className="grid gap-12 lg:grid-cols-[1fr_320px]">
        <section aria-labelledby="recent-imports">
          <h2 id="recent-imports" className="text-xl sm:text-2xl">Recent imports</h2>
          <p className="mt-1 text-sm text-muted">The last runs of the IGDB game import.</p>

          {overview.recentImports.length === 0 ? (
            <p className="mt-5 border-l-2 border-base-300 py-1 pl-4 text-sm text-base-content/75">
              No import has run yet. Start one from the Hangfire dashboard under Recurring jobs.
            </p>
          ) : (
            <div className="mt-5 overflow-x-auto rounded-[var(--radius-box)] border border-base-300 bg-base-100">
              <table className="table table-sm">
                <thead>
                  <tr className="text-muted">
                    <th scope="col">Job</th>
                    <th scope="col">Started</th>
                    <th scope="col">Took</th>
                    <th scope="col">Result</th>
                    <th scope="col" className="text-right">Added</th>
                    <th scope="col" className="text-right">Updated</th>
                    <th scope="col" className="text-right">Failed</th>
                  </tr>
                </thead>
                <tbody>
                  {overview.recentImports.map((run) => (
                    <tr key={`${run.jobType}-${run.startedAt}`}>
                      <td className="font-medium">{jobName(run.jobType)}</td>
                      <td className="whitespace-nowrap">{formatDateTime(run.startedAt)}</td>
                      <td className="whitespace-nowrap">{formatDuration(run)}</td>
                      <td className={`font-medium ${statusClass[run.status] ?? ''}`} title={run.errorMessage ?? undefined}>
                        {run.status}
                      </td>
                      <td className="text-right tabular-nums">{number.format(run.recordsAdded)}</td>
                      <td className="text-right tabular-nums">{number.format(run.recordsUpdated)}</td>
                      <td className={`text-right tabular-nums ${run.recordsFailed > 0 ? 'text-error' : ''}`}>
                        {number.format(run.recordsFailed)}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        <aside aria-labelledby="background-jobs" className="self-start rounded-[var(--radius-box)] border border-base-300 bg-base-100 p-5">
          <h2 id="background-jobs" className="text-xl">Background jobs</h2>
          <p className="mt-2 text-sm text-base-content/75">
            Game imports and popularity updates run on a schedule in Hangfire. Open it to start a job now,
            retry a failed one, or see what’s queued.
          </p>
          <a href={hangfireUrl} target="_blank" rel="noreferrer" className="btn btn-primary btn-sm mt-4">
            Open Hangfire
            <ExternalLink size={14} aria-hidden="true" />
            <span className="sr-only">(opens in a new tab)</span>
          </a>
        </aside>
      </div>
    </div>
  );
};

export default AdminOverviewPage;
