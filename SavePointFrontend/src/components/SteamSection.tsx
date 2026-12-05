import React, { useCallback, useEffect, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { AlertCircle, CheckCircle } from 'lucide-react';
import { errorText, postJson } from '../lib/accountApi';
import { apiUrl } from '../services/apiBase';

interface SteamStatus {
  linked: boolean;
  steamId: string | null;
  profileUrl: string | null;
  lastImportAt: string | null;
  libraryListId: string | null;
  importAvailable: boolean;
}

interface ImportResult {
  owned: number;
  matched: number;
  added: number;
  lookingUp: number;
  listId: string;
}

/** What the server's ?steam=... after "Sign in through Steam" means. */
const LINK_OUTCOMES: Record<string, { ok: boolean; text: string }> = {
  linked: { ok: true, text: 'Steam account linked. Import your library to fill your Steam library list.' },
  cancelled: { ok: false, text: 'Steam sign-in was cancelled. Nothing changed.' },
  expired: { ok: false, text: 'That Steam sign-in took too long or came from another session. Try again.' },
  failed: { ok: false, text: 'Steam didn’t confirm the sign-in. Try again.' },
  taken: { ok: false, text: 'That Steam account is already linked to another SavePoint account.' },
  unavailable: { ok: false, text: 'Couldn’t reach Steam. Try again in a moment.' },
  'signed-out': { ok: false, text: 'You were signed out of SavePoint. Sign in and try again.' },
};

const formatWhen = (iso: string) =>
  new Date(iso.endsWith('Z') ? iso : `${iso}Z`).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' });

/** Profile page: link a Steam account and import its games into the "Steam library" list. */
const SteamSection: React.FC = () => {
  const [searchParams, setSearchParams] = useSearchParams();
  const [status, setStatus] = useState<SteamStatus | null>(null);
  const [notice, setNotice] = useState<{ ok: boolean; text: string } | null>(null);
  const [busy, setBusy] = useState(false);

  const loadStatus = useCallback(async () => {
    const response = await fetch('/api/steam', { credentials: 'include' });
    if (response.ok) setStatus(await response.json());
  }, []);

  useEffect(() => {
    loadStatus();
  }, [loadStatus]);

  // Back from Steam: show how it went once, then drop ?steam= so a reload doesn't repeat it.
  useEffect(() => {
    const outcome = searchParams.get('steam');
    if (!outcome) return;
    setNotice(LINK_OUTCOMES[outcome] ?? LINK_OUTCOMES.failed);
    const next = new URLSearchParams(searchParams);
    next.delete('steam');
    setSearchParams(next, { replace: true });
  }, [searchParams, setSearchParams]);

  const run = async (action: () => Promise<void>) => {
    setBusy(true);
    setNotice(null);
    try {
      await action();
    } catch {
      setNotice({ ok: false, text: 'Couldn’t reach SavePoint. Check your connection and try again.' });
    } finally {
      setBusy(false);
    }
  };

  const importLibrary = () =>
    run(async () => {
      const result = await postJson<ImportResult>('/api/steam/import');
      if (!result.ok) {
        setNotice({ ok: false, text: errorText(result, 'The import didn’t work. Try again.')[0] });
        return;
      }
      const { owned, matched, added, lookingUp } = result.data;
      setNotice({
        ok: true,
        text:
          `${owned} ${owned === 1 ? 'game' : 'games'} on Steam, ${matched} found on SavePoint, ` +
          `${added} new in your Steam library list.` +
          (lookingUp > 0
            ? ` Looking up the other ${lookingUp} on IGDB now: the ones it knows join the list in a minute or two. ` +
              'Tools, demos and soundtracks usually aren’t there.'
            : ''),
      });
      await loadStatus();
    });

  const unlink = () =>
    run(async () => {
      const response = await fetch('/api/steam/link', { method: 'DELETE', credentials: 'include' });
      if (!response.ok) {
        setNotice({ ok: false, text: 'Couldn’t unlink Steam. Try again.' });
        return;
      }
      setNotice({ ok: true, text: 'Steam unlinked. Your Steam library list stays until you delete its games.' });
      await loadStatus();
    });

  if (!status) return null;

  return (
    <section aria-labelledby="profile-steam" className="mt-10">
      <h2 id="profile-steam" className="mb-5 text-xl font-bold sm:text-2xl">Steam</h2>
      <div className="rounded-box border border-base-300 bg-base-100 p-5 text-sm">
        {status.linked ? (
          <>
            <p>
              Linked to{' '}
              <a href={status.profileUrl ?? undefined} target="_blank" rel="noreferrer noopener" className="link font-medium">
                this Steam profile
              </a>
              .{' '}
              <span className="text-muted">
                {status.lastImportAt ? `Last import ${formatWhen(status.lastImportAt)}.` : 'Library not imported yet.'}
              </span>
            </p>
            {status.libraryListId && (
              <p className="mt-2">
                <Link to={`/lists/${status.libraryListId}`} className="link">Open your Steam library list</Link>
              </p>
            )}
            {!status.importAvailable && (
              <p className="mt-2 text-muted">Library import isn’t set up on this server yet.</p>
            )}
          </>
        ) : (
          <p className="text-base-content/75">
            Link your Steam account to import the games you own into a private “Steam library” list. SavePoint only
            gets your public Steam ID, never your password.
          </p>
        )}

        {notice && (
          <div
            role={notice.ok ? 'status' : 'alert'}
            className={`mt-4 flex gap-3 rounded-field border p-3 ${
              notice.ok ? 'border-success/40 bg-success/10' : 'border-error/40 bg-error/10 text-error'
            }`}
          >
            {notice.ok ? (
              <CheckCircle size={18} className="mt-0.5 shrink-0 text-success" aria-hidden="true" />
            ) : (
              <AlertCircle size={18} className="mt-0.5 shrink-0" aria-hidden="true" />
            )}
            <span>{notice.text}</span>
          </div>
        )}

        <div className="mt-4 flex flex-wrap gap-2">
          {status.linked ? (
            <>
              {status.importAvailable && (
                <button type="button" className="btn btn-primary btn-sm" onClick={importLibrary} disabled={busy}>
                  {busy ? 'Importing…' : status.lastImportAt ? 'Import again' : 'Import library'}
                </button>
              )}
              <button type="button" className="btn btn-ghost btn-sm" onClick={unlink} disabled={busy}>
                Unlink
              </button>
            </>
          ) : (
            // A real navigation: the server sends the browser on to Steam's sign-in page.
            <a href={apiUrl('/api/steam/link')} className="btn btn-primary btn-sm">
              Sign in through Steam
            </a>
          )}
        </div>
        {status.linked && status.importAvailable && (
          <p className="mt-3 text-xs text-muted">
            Steam only shares your games if your profile’s “Game details” privacy setting is Public.
          </p>
        )}
      </div>
    </section>
  );
};

export default SteamSection;
