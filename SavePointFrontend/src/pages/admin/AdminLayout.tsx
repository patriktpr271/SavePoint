import React from 'react';
import { Link, NavLink, Outlet } from 'react-router-dom';
import { ExternalLink } from 'lucide-react';
import { useAuth } from '../../contexts/AuthContext';
import { hangfireUrl } from '../../lib/adminApi';

const tabClass = ({ isActive }: { isActive: boolean }) =>
  `-mb-px border-b-2 px-1 pb-3 text-[15px] font-medium transition-colors ${
    isActive ? 'border-base-content text-base-content' : 'border-transparent text-base-content/65 hover:text-base-content'
  }`;

/** Shell for /admin: checks the role, then shows the tab row and the active tab. */
const AdminLayout: React.FC = () => {
  const { user, isAdmin, loading } = useAuth();

  if (loading) {
    return (
      <div className="flex min-h-[60vh] items-center justify-center">
        <span className="loading loading-spinner loading-lg" aria-label="Checking access" />
      </div>
    );
  }

  if (!user || !isAdmin) {
    return (
      <div className="mx-auto flex max-w-xl flex-col items-start gap-3 px-6 py-24">
        <h1 className="text-3xl">Admins only</h1>
        <p className="text-base-content/70">
          {user
            ? 'Your account doesn’t have admin access. Ask an existing admin to grant it.'
            : 'Sign in with an admin account to manage SavePoint.'}
        </p>
      </div>
    );
  }

  // The admin API refuses admins whose sign-in didn't use two-step sign-in; explain instead of failing.
  if (user.adminNeedsTwoFactor) {
    return (
      <div className="mx-auto flex max-w-xl flex-col items-start gap-3 px-6 py-24">
        <h1 className="text-3xl">Two-step sign-in needed</h1>
        <p className="text-base-content/70">
          {user.twoFactorEnabled
            ? 'This session was opened without a code. Sign out, then sign in again with your authenticator app.'
            : 'Admin accounts must use two-step sign-in. Turn it on on your profile page; the admin area opens as soon as it’s on.'}
        </p>
        {!user.twoFactorEnabled && (
          <Link to="/profile" className="btn btn-primary mt-2">
            Go to your profile
          </Link>
        )}
      </div>
    );
  }

  return (
    <div className="mx-auto max-w-[1320px] px-4 py-8 sm:px-6 sm:py-10 lg:px-8">
      <h1 className="text-3xl sm:text-4xl">Admin</h1>

      <div className="mt-6 flex flex-wrap items-end justify-between gap-x-8 gap-y-3 border-b border-base-300">
        <nav aria-label="Admin sections" className="flex gap-6">
          <NavLink to="/admin" end className={tabClass}>
            Overview
          </NavLink>
          <NavLink to="/admin/users" className={tabClass}>
            Users
          </NavLink>
          <NavLink to="/admin/audit" className={tabClass}>
            Audit log
          </NavLink>
        </nav>
        <a
          href={hangfireUrl}
          target="_blank"
          rel="noreferrer"
          className="mb-2.5 inline-flex items-center gap-1.5 text-sm font-medium text-base-content/70 underline-offset-4 hover:text-base-content hover:underline"
        >
          Background jobs (Hangfire)
          <ExternalLink size={14} aria-hidden="true" />
          <span className="sr-only">(opens in a new tab)</span>
        </a>
      </div>

      <div className="pt-8">
        <Outlet />
      </div>
    </div>
  );
};

export default AdminLayout;
