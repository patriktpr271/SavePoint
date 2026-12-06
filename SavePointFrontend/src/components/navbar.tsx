import React, { useEffect, useRef, useState } from 'react';
import { Link, NavLink, useLocation, useNavigate } from 'react-router-dom';
import { Menu, X, Search, LogOut, User as UserIcon, ListChecks, ChevronDown, ShieldCheck } from 'lucide-react';
import RegisterModal from './RegisterModal';
import LoginModal from './LoginModal';
import BrandMark from './ui/BrandMark';
import ThemeToggle from './ui/ThemeToggle';
import { useAuth } from '../contexts/AuthContext';
import { OPEN_LOGIN_EVENT } from '../lib/authEvents';
import { onRegisterRequested, onSignInRequested } from '../lib/signInPrompt';

const navLinks = [
  { to: '/videogames', label: 'Games' },
  { to: '/lists', label: 'Lists' },
];

const desktopLinkClass = ({ isActive }: { isActive: boolean }) =>
  `text-[15px] font-medium underline-offset-[6px] decoration-2 transition-colors ${
    isActive ? 'text-base-content underline' : 'text-base-content/65 hover:text-base-content'
  }`;

const mobileLinkClass = ({ isActive }: { isActive: boolean }) =>
  `rounded-[var(--radius-field)] px-3 py-2.5 font-medium ${isActive ? 'bg-base-300 text-base-content' : 'text-base-content/75'}`;

const isTypingTarget = (el: EventTarget | null) =>
  el instanceof HTMLElement && (el.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(el.tagName));

const SearchForm: React.FC<{ onDone?: () => void; className?: string; inputId: string; showHint?: boolean }> = ({
  onDone,
  className = '',
  inputId,
  showHint = false,
}) => {
  const navigate = useNavigate();
  const location = useLocation();
  const [query, setQuery] = useState('');

  // Mirror the games page's search; clear the box elsewhere.
  useEffect(() => {
    setQuery(location.pathname === '/videogames' ? new URLSearchParams(location.search).get('search') ?? '' : '');
  }, [location.pathname, location.search]);

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    const q = query.trim();
    navigate(q ? `/videogames?search=${encodeURIComponent(q)}` : '/videogames');
    onDone?.();
    (document.activeElement as HTMLElement | null)?.blur();
  };

  return (
    <form role="search" onSubmit={submit} className={className}>
      <label className="input input-sm h-9 w-full border-base-300 bg-base-100">
        <Search size={15} className="text-subtle" aria-hidden="true" />
        <span className="sr-only">Search games</span>
        <input
          id={inputId}
          type="search"
          placeholder="Search games"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
        />
        {showHint && !query && (
          <kbd className="kbd kbd-xs border-base-300 bg-base-200 text-muted" aria-hidden="true" title="Press / to search">
            /
          </kbd>
        )}
      </label>
    </form>
  );
};

export default function Navbar() {
  const [isOpen, setIsOpen] = useState(false);
  const [isRegisterModalOpen, setIsRegisterModalOpen] = useState(false);
  const [isLoginModalOpen, setIsLoginModalOpen] = useState(false);
  const { user, logout, loading, isAdmin } = useAuth();
  // Library tabs are open to everyone; signed-out visitors get a sign-in prompt on the page.
  const visibleLinks = [...navLinks, { to: '/steam', label: 'Steam library' }];
  const userMenuRef = useRef<HTMLDetailsElement>(null);
  const location = useLocation();

  useEffect(() => {
    setIsOpen(false);
    if (userMenuRef.current) userMenuRef.current.open = false;
  }, [location.pathname]);

  // Other parts of the app (e.g. "Want to play" while signed out) can ask for the sign-in dialog.
  useEffect(() => {
    const offSignIn = onSignInRequested(() => openLogin());
    const offRegister = onRegisterRequested(() => openRegister());
    return () => {
      offSignIn();
      offRegister();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // Pages can ask for the sign-in window through a window event (see lib/authEvents).
  useEffect(() => {
    const open = () => openLogin();
    window.addEventListener(OPEN_LOGIN_EVENT, open);
    return () => window.removeEventListener(OPEN_LOGIN_EVENT, open);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // "/" jumps to search, as on many sites with a search box.
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key !== '/' || e.ctrlKey || e.metaKey || e.altKey || isTypingTarget(e.target)) return;
      if (document.querySelector('dialog[open]')) return;
      const desktop = document.getElementById('nav-search');
      if (desktop && desktop.offsetParent !== null) {
        e.preventDefault();
        desktop.focus();
      } else {
        e.preventDefault();
        setIsOpen(true);
        setTimeout(() => document.getElementById('mobile-search')?.focus(), 0);
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, []);

  // Close the account menu when clicking elsewhere.
  useEffect(() => {
    const onClick = (e: MouseEvent) => {
      const menu = userMenuRef.current;
      if (menu?.open && !menu.contains(e.target as Node)) menu.open = false;
    };
    document.addEventListener('click', onClick);
    return () => document.removeEventListener('click', onClick);
  }, []);

  const handleLogout = async () => {
    if (userMenuRef.current) userMenuRef.current.open = false;
    await logout();
    setIsOpen(false);
  };

  function openLogin() {
    setIsOpen(false);
    setIsRegisterModalOpen(false);
    setIsLoginModalOpen(true);
  }

  function openRegister() {
    setIsOpen(false);
    setIsLoginModalOpen(false);
    setIsRegisterModalOpen(true);
  }

  const initial = user?.displayName?.trim().charAt(0).toUpperCase() || '?';

  return (
    <header className="sticky top-0 z-50 border-b border-base-300 bg-base-200">
      <div className="mx-auto flex h-[60px] max-w-[1320px] items-center gap-8 px-4 sm:px-6 lg:px-8">
        <Link to="/" className="flex shrink-0 items-center gap-1.5" aria-label="SavePoint home">
          <BrandMark size={22} />
          <span className="text-[22px] font-extrabold leading-none tracking-tight [font-stretch:72%]">SavePoint</span>
        </Link>

        <nav aria-label="Main" className="hidden items-center gap-6 md:flex">
          {visibleLinks.map((link) => (
            <NavLink key={link.to} to={link.to} className={desktopLinkClass}>
              {link.label}
            </NavLink>
          ))}
        </nav>

        <div className="ml-auto hidden items-center gap-3 md:flex">
          <SearchForm inputId="nav-search" className="w-64 lg:w-80" showHint />
          <ThemeToggle />
          {loading ? (
            <span className="loading loading-spinner loading-sm text-subtle" aria-label="Checking sign-in" />
          ) : user ? (
            <details ref={userMenuRef} className="dropdown dropdown-end">
              <summary
                className="btn btn-ghost btn-sm h-9 list-none gap-2 pl-1.5 pr-2 [&::-webkit-details-marker]:hidden"
                aria-label={`Account menu for ${user.displayName}`}
              >
                <span className="grid size-7 place-items-center rounded-full bg-base-300 text-sm font-bold" aria-hidden="true">
                  {initial}
                </span>
                <span className="max-w-32 truncate text-sm font-medium">{user.displayName}</span>
                <ChevronDown size={14} className="text-muted" aria-hidden="true" />
              </summary>
              <ul className="menu dropdown-content z-50 mt-2 w-52 rounded-[var(--radius-box)] border border-base-300 bg-base-100 p-1.5 shadow-xl">
                <li>
                  <Link to="/profile"><UserIcon size={16} /> Profile</Link>
                </li>
                <li>
                  <Link to="/lists"><ListChecks size={16} /> My lists</Link>
                </li>
                {isAdmin && (
                  <li>
                    <Link to="/admin"><ShieldCheck size={16} /> Admin</Link>
                  </li>
                )}
                <li className="mt-1 border-t border-base-300 pt-1">
                  <button type="button" onClick={handleLogout}><LogOut size={16} /> Sign out</button>
                </li>
              </ul>
            </details>
          ) : (
            <>
              <button type="button" className="btn btn-ghost btn-sm h-9" onClick={openLogin}>
                Sign in
              </button>
              <button type="button" className="btn btn-primary btn-sm h-9" onClick={openRegister}>
                Create account
              </button>
            </>
          )}
        </div>

        <div className="ml-auto flex items-center gap-1 md:hidden">
          <ThemeToggle />
          <button
            type="button"
            onClick={() => setIsOpen((v) => !v)}
            className="btn btn-ghost btn-square btn-sm"
            aria-label={isOpen ? 'Close menu' : 'Open menu'}
            aria-expanded={isOpen}
            aria-controls="mobile-menu"
          >
            {isOpen ? <X size={22} /> : <Menu size={22} />}
          </button>
        </div>
      </div>

      {isOpen && (
        <div id="mobile-menu" className="border-t border-base-300 bg-base-200 px-4 pb-5 pt-3 md:hidden">
          <SearchForm inputId="mobile-search" onDone={() => setIsOpen(false)} />
          <nav aria-label="Main mobile" className="mt-3 flex flex-col">
            {visibleLinks.map((link) => (
              <NavLink key={link.to} to={link.to} className={mobileLinkClass}>
                {link.label}
              </NavLink>
            ))}
            {user && (
              <NavLink to="/profile" className={mobileLinkClass}>
                Profile
              </NavLink>
            )}
            {isAdmin && (
              <NavLink to="/admin" className={mobileLinkClass}>
                Admin
              </NavLink>
            )}
          </nav>
          <div className="mt-4 border-t border-base-300 pt-4">
            {user ? (
              <div className="flex items-center justify-between gap-3">
                <span className="truncate text-sm text-base-content/70">Signed in as {user.displayName}</span>
                <button type="button" className="btn btn-ghost btn-sm" onClick={handleLogout}>
                  <LogOut size={16} /> Sign out
                </button>
              </div>
            ) : (
              <div className="grid grid-cols-2 gap-2">
                <button type="button" className="btn" onClick={openLogin}>Sign in</button>
                <button type="button" className="btn btn-primary" onClick={openRegister}>Create account</button>
              </div>
            )}
          </div>
        </div>
      )}

      <RegisterModal
        isOpen={isRegisterModalOpen}
        onClose={() => setIsRegisterModalOpen(false)}
        onSwitchToLogin={openLogin}
      />
      <LoginModal
        isOpen={isLoginModalOpen}
        onClose={() => setIsLoginModalOpen(false)}
        onSwitchToRegister={openRegister}
      />
    </header>
  );
}
