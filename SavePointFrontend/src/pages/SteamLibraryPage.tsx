import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { AlertCircle, CheckCircle } from 'lucide-react';
import GameCard from '../components/GameCard';
import { useAuth } from '../contexts/AuthContext';
import { GameCardDto, PagedResult } from '../interfaces/types';
import { errorText, postJson } from '../lib/accountApi';
import { LINK_OUTCOMES, SteamImportResult, SteamLibraryEntry, SteamStatus, formatPlaytime, parseUtc } from '../lib/steamApi';
import { apiUrl } from '../services/apiBase';

type Notice = { ok: boolean; text: string };

const GRID = 'grid grid-cols-2 gap-x-4 gap-y-8 sm:grid-cols-3 md:grid-cols-4 xl:grid-cols-5 2xl:grid-cols-6';

/** After an import that left games for the background job, look again at these moments (ms). */
const RECHECK_AFTER = [20_000, 60_000, 150_000];

const formatWhen = (iso: string) =>
  parseUtc(iso).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' });

const NoticeBox: React.FC<{ notice: Notice }> = ({ notice }) => (
  <div
    role={notice.ok ? 'status' : 'alert'}
    className={`flex gap-3 rounded-field border p-3 text-sm ${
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
);

/** Not linked: real covers, blurred, behind the one thing to do here. */
const ConnectSteam: React.FC<{ notice: Notice | null }> = ({ notice }) => {
  const [covers, setCovers] = useState<GameCardDto[]>([]);

  useEffect(() => {
    fetch('/api/game/popular/1?pageNumber=1&pageSize=18')
      .then((r) => (r.ok ? r.json() : null))
      .then((data: PagedResult<GameCardDto> | null) => data && setCovers(data.items))
      .catch(() => undefined);
  }, []);

  return (
    <div className="relative mt-8 min-h-[560px] overflow-hidden">
      <div aria-hidden="true" className={`${GRID} pointer-events-none select-none opacity-45 blur-[5px] [mask-image:linear-gradient(to_bottom,black_55%,transparent)]`}>
        {(covers.length > 0 ? covers : Array.from({ length: 18 }, () => null)).map((game, i) => (
          <div key={game?.id ?? i}>
            <div className="aspect-[3/4] overflow-hidden rounded-[3px] bg-base-300">
              {game?.coverUrl && <img src={game.coverUrl} alt="" className="h-full w-full object-cover" />}
            </div>
            <div className="mt-2.5 h-3 w-3/4 rounded-[2px] bg-base-300" />
            <div className="mt-1.5 h-2.5 w-1/3 rounded-[2px] bg-base-300" />
          </div>
        ))}
      </div>

      <div className="absolute inset-x-0 top-24 flex justify-center px-4">
        <div className="w-full max-w-md rounded-box border border-base-300 bg-base-100 p-6 shadow-xl">
          <h2 className="text-2xl font-bold [font-stretch:80%]">Connect your Steam account</h2>
          <p className="mt-2 text-sm text-base-content/75">
            Your Steam games show up here with your playtime, and Play starts them on this computer. SavePoint only
            gets your public Steam ID, never your password.
          </p>
          {notice && <div className="mt-4"><NoticeBox notice={notice} /></div>}
          <a href={apiUrl('/api/steam/link')} className="btn btn-primary mt-5">
            Sign in through Steam
          </a>
        </div>
      </div>
    </div>
  );
};

const SteamLibraryPage: React.FC = () => {
  const { user, loading: authLoading } = useAuth();
  const [searchParams, setSearchParams] = useSearchParams();
  const [status, setStatus] = useState<SteamStatus | null>(null);
  const [library, setLibrary] = useState<SteamLibraryEntry[] | null>(null);
  const [notice, setNotice] = useState<Notice | null>(null);
  const [busy, setBusy] = useState(false);
  const rechecks = useRef<number[]>([]);

  const loadStatus = useCallback(async () => {
    const response = await fetch('/api/steam', { credentials: 'include' });
    if (!response.ok) return null;
    const next: SteamStatus = await response.json();
    setStatus(next);
    return next;
  }, []);

  const loadLibrary = useCallback(async () => {
    const response = await fetch('/api/steam/library', { credentials: 'include' });
    if (response.ok) setLibrary(await response.json());
  }, []);

  useEffect(() => {
    if (!user) return;
    loadStatus().then((s) => (s?.linked ? loadLibrary() : setLibrary([])));
  }, [user, loadStatus, loadLibrary]);

  useEffect(() => () => rechecks.current.forEach((t) => window.clearTimeout(t)), []);

  // Back from Steam: say how it went once, then drop ?steam= so a reload doesn't repeat it.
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
      const result = await postJson<SteamImportResult>('/api/steam/import');
      if (!result.ok) {
        setNotice({ ok: false, text: errorText(result, 'The import didn’t work. Try again.')[0] });
        return;
      }
      const { owned, matched, added, lookingUp } = result.data;
      setNotice({
        ok: true,
        text:
          `${owned} ${owned === 1 ? 'game' : 'games'} on Steam, ${matched} found on SavePoint` +
          (added > 0 ? `, ${added} new here.` : '.') +
          (lookingUp > 0
            ? ` Looking up the other ${lookingUp} on IGDB and the Steam store; they appear here in a minute or two. ` +
              'Tools, demos and soundtracks are skipped.'
            : ''),
      });
      await Promise.all([loadStatus(), loadLibrary()]);
      rechecks.current.forEach((t) => window.clearTimeout(t));
      rechecks.current = lookingUp > 0 ? RECHECK_AFTER.map((ms) => window.setTimeout(loadLibrary, ms)) : [];
    });

  const unlink = () =>
    run(async () => {
      const response = await fetch('/api/steam/link', { method: 'DELETE', credentials: 'include' });
      if (!response.ok) {
        setNotice({ ok: false, text: 'Couldn’t unlink Steam. Try again.' });
        return;
      }
      setLibrary([]);
      await loadStatus();
      setNotice({ ok: true, text: 'Steam unlinked and your library removed from SavePoint.' });
    });

  if (authLoading || (user && !status)) {
    return (
      <div className="flex min-h-[60vh] w-full items-center justify-center px-4">
        <span className="loading loading-spinner loading-lg" aria-label="Loading your Steam library" />
      </div>
    );
  }

  if (!user) {
    return (
      <div className="mx-auto flex max-w-xl flex-col items-start gap-3 px-6 py-24">
        <h1 className="text-3xl font-bold">Sign in to see your Steam library</h1>
        <p className="text-base-content/70">Link Steam to your SavePoint account and your games show up here.</p>
      </div>
    );
  }

  const linked = status?.linked ?? false;
  const games = library ?? [];

  return (
    <div className="mx-auto max-w-[1320px] px-4 py-10 sm:px-6 lg:px-8">
      <div className="flex flex-wrap items-end justify-between gap-x-8 gap-y-4">
        <div>
          <h1 className="text-4xl sm:text-5xl">Steam library</h1>
          {linked && (
            <p className="mt-2 text-sm text-base-content/70">
              {games.length} {games.length === 1 ? 'game' : 'games'}
              {status?.lastImportAt ? ` · last import ${formatWhen(status.lastImportAt)}` : ' · not imported yet'}
              {status?.profileUrl && (
                <>
                  {' · '}
                  <a href={status.profileUrl} target="_blank" rel="noreferrer noopener" className="link">
                    Steam profile
                  </a>
                </>
              )}
            </p>
          )}
        </div>
        {linked && (
          <div className="flex flex-wrap gap-2">
            {status?.importAvailable && (
              <button type="button" className="btn btn-primary btn-sm h-9" onClick={importLibrary} disabled={busy}>
                {busy ? 'Importing…' : status.lastImportAt ? 'Import again' : 'Import library'}
              </button>
            )}
            <button type="button" className="btn btn-ghost btn-sm h-9" onClick={unlink} disabled={busy}>
              Unlink Steam
            </button>
          </div>
        )}
      </div>

      {!linked ? (
        <ConnectSteam notice={notice} />
      ) : (
        <>
          {notice && <div className="mt-6 max-w-2xl"><NoticeBox notice={notice} /></div>}
          {!status?.importAvailable && (
            <p className="mt-6 text-sm text-muted">Library import isn’t set up on this server yet.</p>
          )}

          {games.length > 0 ? (
            <ul className={`mt-8 ${GRID}`}>
              {games.map((entry) => (
                <li key={entry.game.id}>
                  <GameCard game={entry.game} playAppId={entry.steamAppId} detail={formatPlaytime(entry.playtimeMinutes)} />
                </li>
              ))}
            </ul>
          ) : (
            <div className="mt-8 flex max-w-xl flex-col items-start gap-2 border-l-2 border-base-300 py-2 pl-5">
              <p className="text-xl font-bold [font-stretch:75%]">No games here yet</p>
              <p className="text-sm text-muted">
                {status?.importAvailable
                  ? 'Import your library to bring in your Steam games. Steam only shares them if your profile’s “Game details” privacy setting is Public.'
                  : 'Once import is set up on the server, your Steam games can be brought in here.'}
              </p>
            </div>
          )}
        </>
      )}
    </div>
  );
};

export default SteamLibraryPage;
