import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { AlertCircle, CheckCircle } from 'lucide-react';
import GameCard from '../components/GameCard';
import BlurredCoversBackdrop, { GRID } from '../components/BlurredCoversBackdrop';
import SignInToConnect from '../components/SignInToConnect';
import { useAuth } from '../contexts/AuthContext';
import { errorText, postJson } from '../lib/accountApi';
import {
  LINK_OUTCOMES,
  SteamImportResult,
  SteamLibraryEntry,
  SteamStatus,
  achievementPercent,
  formatHours,
  formatPlaytime,
  parseUtc,
} from '../lib/steamApi';
import { apiUrl } from '../services/apiBase';

type Notice = { ok: boolean; text: string };

/** After an import, background jobs add missing games and achievement counts: look again at these moments (ms). */
const RECHECK_AFTER = [20_000, 60_000, 150_000];

const RECENT_LIMIT = 6;

type SortKey = 'recent' | 'playtime' | 'name' | 'achievements';

const SORTS: { key: SortKey; label: string }[] = [
  { key: 'recent', label: 'Recently played' },
  { key: 'playtime', label: 'Most played' },
  { key: 'achievements', label: 'Achievements completed' },
  { key: 'name', label: 'Name (A–Z)' },
];

const lastPlayed = (e: SteamLibraryEntry) => (e.lastPlayedAt ? parseUtc(e.lastPlayedAt).getTime() : 0);
const byName = (a: SteamLibraryEntry, b: SteamLibraryEntry) => a.game.name.localeCompare(b.game.name);

const sortEntries = (entries: SteamLibraryEntry[], key: SortKey): SteamLibraryEntry[] => {
  const list = [...entries];
  switch (key) {
    case 'playtime':
      return list.sort((a, b) => b.playtimeMinutes - a.playtimeMinutes || byName(a, b));
    case 'name':
      return list.sort(byName);
    case 'achievements':
      // Games without achievements (or not read yet) go last.
      return list.sort((a, b) => {
        const pa = achievementPercent(a.achievementsUnlocked, a.achievementsTotal) ?? -1;
        const pb = achievementPercent(b.achievementsUnlocked, b.achievementsTotal) ?? -1;
        return pb - pa || b.playtimeMinutes - a.playtimeMinutes || byName(a, b);
      });
    default:
      return list.sort((a, b) => lastPlayed(b) - lastPlayed(a) || b.playtimeMinutes - a.playtimeMinutes || byName(a, b));
  }
};

/** Card line under the title: playtime, plus achievements when the game has them. */
const cardDetail = (e: SteamLibraryEntry, recent = false) => {
  const time = recent ? `${formatHours(e.playtime2WeeksMinutes)} past 2 weeks` : formatPlaytime(e.playtimeMinutes);
  const pct = achievementPercent(e.achievementsUnlocked, e.achievementsTotal);
  return pct == null ? time : `${time} · ${pct}% achievements`;
};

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
const ConnectSteam: React.FC<{ notice: Notice | null }> = ({ notice }) => (
  <BlurredCoversBackdrop>
    <h2 className="text-2xl font-bold [font-stretch:80%]">Connect your Steam account</h2>
    <p className="mt-2 text-sm text-base-content/75">
      Your Steam games show up here with your playtime, and Play starts them on this computer. SavePoint only
      gets your public Steam ID, never your password.
    </p>
    {notice && <div className="mt-4"><NoticeBox notice={notice} /></div>}
    <a href={apiUrl('/api/steam/link')} className="btn btn-primary mt-5">
      Sign in through Steam
    </a>
  </BlurredCoversBackdrop>
);

const SteamLibraryPage: React.FC = () => {
  const { user, loading: authLoading } = useAuth();
  const [searchParams, setSearchParams] = useSearchParams();
  const [status, setStatus] = useState<SteamStatus | null>(null);
  const [library, setLibrary] = useState<SteamLibraryEntry[] | null>(null);
  const [notice, setNotice] = useState<Notice | null>(null);
  const [busy, setBusy] = useState(false);
  const [statusFailed, setStatusFailed] = useState(false);
  const rechecks = useRef<number[]>([]);
  const sortParam = searchParams.get('sort');
  const sort: SortKey = SORTS.some((o) => o.key === sortParam) ? (sortParam as SortKey) : 'recent';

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

  const startLoad = useCallback(async () => {
    setStatusFailed(false);
    try {
      const s = await loadStatus();
      if (!s) {
        setStatusFailed(true);
        return;
      }
      if (s.linked) await loadLibrary();
      else setLibrary([]);
    } catch {
      setStatusFailed(true);
    }
  }, [loadStatus, loadLibrary]);

  useEffect(() => {
    if (!user) return;
    void startLoad();
  }, [user, startLoad]);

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
      rechecks.current = RECHECK_AFTER.map((ms) => window.setTimeout(loadLibrary, ms));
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

  const games = useMemo(() => library ?? [], [library]);
  const sorted = useMemo(() => sortEntries(games, sort), [games, sort]);
  const recent = useMemo(
    () =>
      games
        .filter((e) => e.playtime2WeeksMinutes > 0)
        .sort((a, b) => b.playtime2WeeksMinutes - a.playtime2WeeksMinutes)
        .slice(0, RECENT_LIMIT),
    [games],
  );
  // Steam sends 0 minutes for everything when "Always keep my total playtime private" is ticked.
  const playtimeHidden = games.length > 0 && games.every((e) => e.playtimeMinutes === 0);

  const setSort = (key: SortKey) => {
    const next = new URLSearchParams(searchParams);
    if (key === 'recent') next.delete('sort');
    else next.set('sort', key);
    setSearchParams(next, { replace: true });
  };

  if (user && !status && statusFailed) {
    return (
      <div className="mx-auto flex min-h-[60vh] max-w-[1320px] flex-col items-center justify-center gap-4 px-4 text-center">
        <p role="alert" className="text-lg">Steam isn't available right now.</p>
        <button type="button" className="btn btn-primary" onClick={() => void startLoad()}>
          Try again
        </button>
      </div>
    );
  }

  if (authLoading || (user && !status)) {
    return (
      <div className="flex min-h-[60vh] w-full items-center justify-center px-4">
        <span className="loading loading-spinner loading-lg" aria-label="Loading your Steam library" />
      </div>
    );
  }

  if (!user) {
    return (
      <div className="mx-auto max-w-[1320px] px-4 py-10 sm:px-6 lg:px-8">
        <BlurredCoversBackdrop>
          <SignInToConnect platform="Steam" />
        </BlurredCoversBackdrop>
      </div>
    );
  }

  const linked = status?.linked ?? false;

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

          {playtimeHidden && status?.lastImportAt && (
            <p className="mt-6 max-w-2xl text-sm text-base-content/75">
              Steam reported no playtime for any of your games. If you’ve played them, open Steam’s privacy settings and
              untick “Always keep my total playtime private” under Game details, then import again.
            </p>
          )}

          {recent.length > 0 && (
            <section aria-labelledby="steam-recent" className="mt-10">
              <h2 id="steam-recent" className="mb-5 text-xl font-bold sm:text-2xl">Recently played</h2>
              <ul className={GRID}>
                {recent.map((entry) => (
                  <li key={entry.game.id}>
                    <GameCard game={entry.game} playAppId={entry.steamAppId} detail={cardDetail(entry, true)} />
                  </li>
                ))}
              </ul>
            </section>
          )}

          {games.length > 0 ? (
            <section aria-labelledby="steam-all" className="mt-12">
              <div className="mb-5 flex flex-wrap items-end justify-between gap-3">
                <h2 id="steam-all" className="text-xl font-bold sm:text-2xl">All games</h2>
                <label className="flex items-center gap-2 text-sm">
                  <span className="text-muted">Sort by</span>
                  <select
                    className="select select-sm w-auto"
                    value={sort}
                    onChange={(e) => setSort(e.target.value as SortKey)}
                  >
                    {SORTS.map((o) => (
                      <option key={o.key} value={o.key}>
                        {o.label}
                      </option>
                    ))}
                  </select>
                </label>
              </div>
              <ul className={GRID}>
                {sorted.map((entry) => (
                  <li key={entry.game.id}>
                    <GameCard game={entry.game} playAppId={entry.steamAppId} detail={cardDetail(entry)} />
                  </li>
                ))}
              </ul>
            </section>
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
