import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { AlertCircle, CheckCircle } from 'lucide-react';
import GameCard from '../components/GameCard';
import BlurredCoversBackdrop, { GRID } from '../components/BlurredCoversBackdrop';
import SignInToConnect from '../components/SignInToConnect';
import { useAuth } from '../contexts/AuthContext';
import { errorText, postJson } from '../lib/accountApi';
import {
  PsnLibraryCard,
  PsnSort,
  PsnStatus,
  SORT_LABELS,
  availableSorts,
  cardDetail,
  platformLabel,
  recentlyPlayed,
  sortPsnCards,
} from '../lib/psnApi';

type Notice = { ok: boolean; text: string };

/** After linking or a refresh, the import runs in the background: look again at these moments (ms). */
const RECHECK_AFTER = [20_000, 60_000, 150_000];

const RECENT_LIMIT = 6;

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

const platformsText = (card: PsnLibraryCard) => card.platforms.map(platformLabel).join(' / ');

/** Matched games open the details window; titles not in the catalogue show PSN's square icon and do nothing. */
const PsnCard: React.FC<{ card: PsnLibraryCard }> = ({ card }) => {
  const detail = cardDetail(card) || platformsText(card);
  if (card.game) return <GameCard game={card.game} detail={detail} />;

  return (
    <div>
      <div className="grid aspect-[3/4] place-items-center rounded-[3px] bg-base-200 ring-1 ring-black/10">
        {card.iconUrl ? (
          <img src={card.iconUrl} alt="" loading="lazy" className="aspect-square w-3/4 rounded-[2px] object-cover" />
        ) : (
          <span className="aspect-square w-3/4 rounded-[2px] bg-base-300" aria-hidden="true" />
        )}
      </div>
      <p className="mt-2.5 line-clamp-2 text-sm font-semibold leading-snug" title={card.name}>
        {card.name}
      </p>
      <p className="mt-0.5 text-xs text-muted">{detail}</p>
      <p className="mt-0.5 text-xs text-subtle">Not in the SavePoint catalogue</p>
    </div>
  );
};

/** Unmatched cards have no id and may share name and platforms, so their key includes the list position. */
const cardKey = (card: PsnLibraryCard, index: number) =>
  card.gameId ?? `${card.name}|${card.platforms.join(',')}|${index}`;

const ConnectPlayStation: React.FC<{
  importAvailable: boolean;
  busy: boolean;
  error: string | null;
  notice: Notice | null;
  onLink: (onlineId: string) => void;
}> = ({ importAvailable, busy, error, notice, onLink }) => {
  const [onlineId, setOnlineId] = useState('');

  return (
    <BlurredCoversBackdrop>
      <h2 className="text-2xl font-bold [font-stretch:80%]">Connect PlayStation</h2>
      {notice && <div className="mt-4"><NoticeBox notice={notice} /></div>}
      <form
        className="mt-5"
        onSubmit={(e) => {
          e.preventDefault();
          if (onlineId.trim()) onLink(onlineId.trim());
        }}
      >
        <label htmlFor="psn-online-id" className="text-sm font-medium">
          PSN online ID
        </label>
        <input
          id="psn-online-id"
          type="text"
          className={`input mt-1.5 w-full ${error ? 'input-error' : ''}`}
          value={onlineId}
          onChange={(e) => setOnlineId(e.target.value)}
          autoComplete="off"
          spellCheck={false}
          disabled={!importAvailable || busy}
          aria-invalid={error ? true : undefined}
          aria-describedby={error ? 'psn-online-id-error' : undefined}
        />
        {error && (
          <p id="psn-online-id-error" role="alert" className="mt-1.5 text-sm text-error">
            {error}
          </p>
        )}
        <button
          type="submit"
          className="btn btn-primary mt-4"
          disabled={!importAvailable || busy || !onlineId.trim()}
        >
          {busy ? 'Looking…' : 'Find my profile'}
        </button>
      </form>
      <p className="mt-4 text-sm text-base-content/75">
        {importAvailable
          ? 'Your trophies or game history need to be visible to Anyone in PlayStation privacy settings.'
          : "PlayStation import isn't set up on this server yet."}
      </p>
    </BlurredCoversBackdrop>
  );
};

const PlayStationLibraryPage: React.FC = () => {
  const { user, loading: authLoading } = useAuth();
  const [searchParams, setSearchParams] = useSearchParams();
  const [status, setStatus] = useState<PsnStatus | null>(null);
  const [library, setLibrary] = useState<PsnLibraryCard[] | null>(null);
  const [notice, setNotice] = useState<Notice | null>(null);
  const [linkError, setLinkError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [statusFailed, setStatusFailed] = useState(false);
  const rechecks = useRef<number[]>([]);

  const loadStatus = useCallback(async () => {
    const response = await fetch('/api/psn', { credentials: 'include' });
    if (!response.ok) return null;
    const next: PsnStatus = await response.json();
    setStatus(next);
    return next;
  }, []);

  const loadLibrary = useCallback(async () => {
    const response = await fetch('/api/psn/library', { credentials: 'include' });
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

  const recheckLater = () => {
    rechecks.current.forEach((t) => window.clearTimeout(t));
    rechecks.current = RECHECK_AFTER.map((ms) => window.setTimeout(() => void Promise.all([loadStatus(), loadLibrary()]), ms));
  };

  const run = async (action: () => Promise<void>) => {
    setBusy(true);
    setNotice(null);
    setLinkError(null);
    try {
      await action();
    } catch {
      setNotice({ ok: false, text: 'Couldn’t reach SavePoint. Check your connection and try again.' });
    } finally {
      setBusy(false);
    }
  };

  const link = (onlineId: string) =>
    run(async () => {
      const result = await postJson<PsnStatus>('/api/psn/link', { onlineId });
      if (!result.ok) {
        setLinkError(errorText(result, 'Couldn’t link that profile. Try again.')[0]);
        return;
      }
      setStatus(result.data);
      setNotice({ ok: true, text: 'PlayStation linked. Your games are coming in; this page fills in over the next minute or two.' });
      await loadLibrary();
      recheckLater();
    });

  const refresh = () =>
    run(async () => {
      const result = await postJson('/api/psn/import');
      if (!result.ok) {
        setNotice({ ok: false, text: result.data.message ?? errorText(result, 'The refresh didn’t start. Try again.')[0] });
        return;
      }
      setNotice({ ok: true, text: 'Refreshing from PlayStation. This page updates over the next minute or two.' });
      recheckLater();
    });

  const unlink = () =>
    run(async () => {
      const response = await fetch('/api/psn/link', { method: 'DELETE', credentials: 'include' });
      if (!response.ok) {
        setNotice({ ok: false, text: 'Couldn’t unlink PlayStation. Try again.' });
        return;
      }
      rechecks.current.forEach((t) => window.clearTimeout(t));
      setLibrary([]);
      await loadStatus();
      setNotice({ ok: true, text: 'PlayStation unlinked and your library removed from SavePoint.' });
    });

  const sorts = useMemo(() => (status ? availableSorts(status) : (['recent', 'name'] as PsnSort[])), [status]);
  const sortParam = searchParams.get('sort');
  const sort: PsnSort = sorts.includes(sortParam as PsnSort) ? (sortParam as PsnSort) : 'recent';

  const games = useMemo(() => library ?? [], [library]);
  const sorted = useMemo(() => sortPsnCards(games, sort), [games, sort]);
  const recent = useMemo(
    () =>
      status?.historyVisible
        ? recentlyPlayed(games, RECENT_LIMIT)
        : [],
    [games, status?.historyVisible],
  );

  const setSort = (key: PsnSort) => {
    const next = new URLSearchParams(searchParams);
    if (key === 'recent') next.delete('sort');
    else next.set('sort', key);
    setSearchParams(next, { replace: true });
  };

  if (user && !status && statusFailed) {
    return (
      <div className="mx-auto flex min-h-[60vh] max-w-[1320px] flex-col items-center justify-center gap-4 px-4 text-center">
        <p role="alert" className="text-lg">PlayStation isn't available right now.</p>
        <button type="button" className="btn btn-primary" onClick={() => void startLoad()}>
          Try again
        </button>
      </div>
    );
  }

  if (authLoading || (user && !status)) {
    return (
      <div className="flex min-h-[60vh] w-full items-center justify-center px-4">
        <span className="loading loading-spinner loading-lg" aria-label="Loading your PlayStation library" />
      </div>
    );
  }

  if (!user) {
    return (
      <div className="mx-auto max-w-[1320px] px-4 py-10 sm:px-6 lg:px-8">
        <h1 className="text-4xl sm:text-5xl">PlayStation library</h1>
        <BlurredCoversBackdrop>
          <SignInToConnect platform="PlayStation" />
        </BlurredCoversBackdrop>
      </div>
    );
  }

  if (!status?.linked) {
    return (
      <div className="mx-auto max-w-[1320px] px-4 py-10 sm:px-6 lg:px-8">
        <h1 className="text-4xl sm:text-5xl">PlayStation library</h1>
        <ConnectPlayStation
          importAvailable={status?.importAvailable ?? false}
          busy={busy}
          error={linkError}
          notice={notice}
          onLink={link}
        />
      </div>
    );
  }

  const counts = status.trophies?.earned;

  return (
    <div className="mx-auto max-w-[1320px] px-4 py-10 sm:px-6 lg:px-8">
      <h1 className="text-4xl sm:text-5xl">PlayStation library</h1>

      <div className="mt-6 flex flex-wrap items-end justify-between gap-x-8 gap-y-4 border-b border-base-300 pb-6">
        <div className="flex items-center gap-4">
          {status.avatarUrl ? (
            <img src={status.avatarUrl} alt="" width={64} height={64} className="size-16 shrink-0 rounded-[4px] bg-base-300" />
          ) : (
            <span className="size-16 shrink-0 rounded-[4px] bg-base-300" aria-hidden="true" />
          )}
          <div className="min-w-0">
            <p className="text-2xl font-bold [font-stretch:80%]">{status.onlineId}</p>
            {status.trophies && (
              <p className="mt-0.5 text-sm">
                <span className="font-medium">Trophy level {status.trophies.trophyLevel.toLocaleString()}</span>
                {counts && (
                  <span className="text-base-content/70">
                    {' · '}
                    {counts.platinum.toLocaleString()} platinum · {counts.gold.toLocaleString()} gold ·{' '}
                    {counts.silver.toLocaleString()} silver · {counts.bronze.toLocaleString()} bronze
                  </span>
                )}
              </p>
            )}
            <p className="mt-0.5 text-sm text-base-content/70">
              {status.games.toLocaleString()} {status.games === 1 ? 'game' : 'games'} ·{' '}
              {status.inCatalogue.toLocaleString()} in the catalogue
            </p>
          </div>
        </div>
        <div className="flex flex-wrap gap-2">
          {status.importAvailable && (
            <button type="button" className="btn btn-primary btn-sm h-9" onClick={refresh} disabled={busy}>
              {busy ? 'Working…' : 'Refresh'}
            </button>
          )}
          <button type="button" className="btn btn-ghost btn-sm h-9" onClick={unlink} disabled={busy}>
            Unlink
          </button>
        </div>
      </div>

      {notice && <div className="mt-6 max-w-2xl"><NoticeBox notice={notice} /></div>}
      {!status.trophiesVisible && (
        <p className="mt-6 max-w-2xl text-sm text-base-content/75">
          PlayStation isn’t sharing your trophies. Set Trophies to Anyone in PlayStation privacy settings, then refresh.
        </p>
      )}
      {!status.historyVisible && (
        <p className="mt-6 max-w-2xl text-sm text-base-content/75">
          PlayStation isn’t sharing your game history, so playtime and recently played are missing. Set Game history to
          Anyone in PlayStation privacy settings, then refresh.
        </p>
      )}

      {recent.length > 0 && (
        <section aria-labelledby="psn-recent" className="mt-10">
          <h2 id="psn-recent" className="mb-5 text-xl font-bold sm:text-2xl">Recently played</h2>
          <ul className={GRID}>
            {recent.map((card, i) => (
              <li key={cardKey(card, i)}>
                <PsnCard card={card} />
              </li>
            ))}
          </ul>
        </section>
      )}

      {games.length > 0 ? (
        <section aria-labelledby="psn-all" className="mt-12">
          <div className="mb-5 flex flex-wrap items-end justify-between gap-3">
            <h2 id="psn-all" className="text-xl font-bold sm:text-2xl">All games</h2>
            <label className="flex items-center gap-2 text-sm">
              <span className="text-muted">Sort by</span>
              <select className="select select-sm w-auto" value={sort} onChange={(e) => setSort(e.target.value as PsnSort)}>
                {sorts.map((key) => (
                  <option key={key} value={key}>
                    {SORT_LABELS[key]}
                  </option>
                ))}
              </select>
            </label>
          </div>
          <ul className={GRID}>
            {sorted.map((card, i) => (
              <li key={cardKey(card, i)}>
                <PsnCard card={card} />
              </li>
            ))}
          </ul>
        </section>
      ) : (
        <div className="mt-8 flex max-w-xl flex-col items-start gap-2 border-l-2 border-base-300 py-2 pl-5">
          <p className="text-xl font-bold [font-stretch:75%]">No games here yet</p>
          <p className="text-sm text-muted">
            {status.lastImportAt
              ? 'PlayStation didn’t share any games for this profile.'
              : 'Your PlayStation games appear here a minute or two after linking.'}
          </p>
        </div>
      )}
    </div>
  );
};

export default PlayStationLibraryPage;
