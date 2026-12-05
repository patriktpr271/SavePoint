import React, { useEffect, useState } from 'react';
import { Lock } from 'lucide-react';
import { SteamGameStats, achievementPercent, formatHours, formatPlaytime, parseUtc } from '../lib/steamApi';

const COLLAPSED_COUNT = 8;

const formatDate = (iso: string) => parseUtc(iso).toLocaleDateString(undefined, { dateStyle: 'medium' });

/**
 * Game details window: the signed-in user's Steam playtime and achievements for this game.
 * Renders nothing unless Steam is linked and they own the game.
 */
const SteamStatsSection: React.FC<{ gameId: string }> = ({ gameId }) => {
  const [stats, setStats] = useState<SteamGameStats | null>(null);
  const [showAll, setShowAll] = useState(false);

  useEffect(() => {
    let cancelled = false;
    setStats(null);
    setShowAll(false);
    fetch(`/api/steam/games/${gameId}`, { credentials: 'include' })
      .then((r) => (r.ok ? r.json() : null))
      .then((data: SteamGameStats | null) => !cancelled && setStats(data))
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, [gameId]);

  if (!stats?.inLibrary) return null;

  const pct = achievementPercent(stats.achievementsUnlocked, stats.achievementsTotal);
  const shown = showAll ? stats.achievements : stats.achievements.slice(0, COLLAPSED_COUNT);

  return (
    <section aria-labelledby={`steam-stats-${gameId}`} className="mt-10 border-t border-base-300 pt-8">
      <h3 id={`steam-stats-${gameId}`} className="text-2xl font-bold [font-stretch:80%]">Your Steam stats</h3>

      <dl className="mt-4 flex flex-wrap gap-x-10 gap-y-3 text-sm">
        <div>
          <dt className="text-muted">Playtime</dt>
          <dd className="mt-0.5 font-medium">{formatPlaytime(stats.playtimeMinutes)}</dd>
        </div>
        {stats.playtime2WeeksMinutes > 0 && (
          <div>
            <dt className="text-muted">Past 2 weeks</dt>
            <dd className="mt-0.5 font-medium">{formatHours(stats.playtime2WeeksMinutes)}</dd>
          </div>
        )}
        {stats.lastPlayedAt && (
          <div>
            <dt className="text-muted">Last played</dt>
            <dd className="mt-0.5 font-medium">{formatDate(stats.lastPlayedAt)}</dd>
          </div>
        )}
        {pct != null && (
          <div className="min-w-48">
            <dt className="text-muted">Achievements</dt>
            <dd className="mt-0.5 font-medium">
              {stats.achievementsUnlocked} of {stats.achievementsTotal} · {pct}%
              <span className="mt-1.5 block h-1.5 w-full overflow-hidden rounded-[2px] bg-base-300" aria-hidden="true">
                <span className="block h-full bg-success" style={{ width: `${pct}%` }} />
              </span>
            </dd>
          </div>
        )}
      </dl>

      {stats.achievementsUnavailable && (
        <p className="mt-4 text-sm text-muted">
          Steam didn’t share achievements for this game. They need your profile’s “Game details” to be Public.
        </p>
      )}

      {stats.achievements.length > 0 && (
        <>
          <ul className="mt-6 grid gap-x-8 gap-y-3 sm:grid-cols-2">
            {shown.map((a, i) => (
              <li key={`${a.name}-${i}`} className={`flex items-center gap-3 ${a.unlocked ? '' : 'opacity-60'}`}>
                {a.iconUrl ? (
                  <img src={a.iconUrl} alt="" width={40} height={40} loading="lazy" className="size-10 shrink-0 rounded-[3px] bg-base-300" />
                ) : (
                  <span className="grid size-10 shrink-0 place-items-center rounded-[3px] bg-base-300 text-subtle" aria-hidden="true">
                    <Lock size={16} />
                  </span>
                )}
                <div className="min-w-0 flex-1">
                  <p className="truncate text-sm font-semibold" title={a.name}>{a.name}</p>
                  {a.description && <p className="truncate text-xs text-muted" title={a.description}>{a.description}</p>}
                </div>
                <div className="shrink-0 text-right text-xs">
                  {a.unlocked && a.unlockedAt ? (
                    <span className="block font-medium">{formatDate(a.unlockedAt)}</span>
                  ) : (
                    <span className="block text-muted">{a.unlocked ? 'Unlocked' : 'Locked'}</span>
                  )}
                  {a.globalPercent != null && <span className="block text-muted">{a.globalPercent}% of players</span>}
                </div>
              </li>
            ))}
          </ul>
          {stats.achievements.length > COLLAPSED_COUNT && (
            <button type="button" className="btn btn-ghost btn-sm mt-4" onClick={() => setShowAll((v) => !v)}>
              {showAll ? 'Show fewer' : `Show all ${stats.achievements.length} achievements`}
            </button>
          )}
        </>
      )}
    </section>
  );
};

export default SteamStatsSection;
