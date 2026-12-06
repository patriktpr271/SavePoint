import React, { useEffect, useState } from 'react';
import { Lock } from 'lucide-react';
import { PsnGameTrophies, PsnTrophyList, platformLabel } from '../lib/psnApi';
import { parseUtc } from '../lib/steamApi';

const COLLAPSED_COUNT = 8;

const formatDate = (iso: string) => parseUtc(iso).toLocaleDateString(undefined, { dateStyle: 'medium' });

/** "4.2%", "37%". */
const formatRate = (rate: number) => `${rate < 10 ? rate.toFixed(1).replace(/\.0$/, '') : Math.round(rate)}%`;

const gradeWord = (grade: string) => grade.charAt(0).toUpperCase() + grade.slice(1).toLowerCase();

const TrophyList: React.FC<{ list: PsnTrophyList; id: string }> = ({ list, id }) => {
  const [showAll, setShowAll] = useState(false);
  const shown = showAll ? list.trophies : list.trophies.slice(0, COLLAPSED_COUNT);
  const label = platformLabel(list.platform);

  return (
    <div className="mt-6">
      <div className="flex flex-wrap items-baseline justify-between gap-x-6 gap-y-1">
        <h4 id={id} className="text-lg font-bold [font-stretch:85%]">{label}</h4>
        {list.progress != null && <span className="text-sm text-muted">{list.progress}% earned</span>}
      </div>
      {list.progress != null && (
        <span className="mt-1.5 block h-1.5 w-full max-w-md overflow-hidden rounded-[2px] bg-base-300" aria-hidden="true">
          <span className="block h-full bg-success" style={{ width: `${list.progress}%` }} />
        </span>
      )}

      {list.unavailable ? (
        <p className="mt-4 text-sm text-muted">PlayStation didn’t share this trophy list just now. Try again later.</p>
      ) : (
        list.trophies.length > 0 && (
          <>
            <ul className="mt-5 grid gap-x-8 gap-y-3 sm:grid-cols-2" aria-labelledby={id}>
              {shown.map((t) => (
                <li key={t.id} className={`flex items-center gap-3 ${t.earned ? '' : 'opacity-60'}`}>
                  {t.iconUrl ? (
                    <img src={t.iconUrl} alt="" width={40} height={40} loading="lazy" className="size-10 shrink-0 rounded-[3px] bg-base-300" />
                  ) : (
                    <span className="grid size-10 shrink-0 place-items-center rounded-[3px] bg-base-300 text-subtle" aria-hidden="true">
                      <Lock size={16} />
                    </span>
                  )}
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-semibold" title={t.name}>{t.name}</p>
                    {t.description && <p className="truncate text-xs text-muted" title={t.description}>{t.description}</p>}
                  </div>
                  <div className="shrink-0 text-right text-xs">
                    {t.earned ? (
                      <span className="block font-medium">{t.earnedAt ? formatDate(t.earnedAt) : 'Earned'}</span>
                    ) : (
                      <span className="block text-muted">Locked</span>
                    )}
                    <span className="block text-muted">
                      {gradeWord(t.grade)}
                      {t.earnedRate != null && ` · ${formatRate(t.earnedRate)} of players`}
                    </span>
                  </div>
                </li>
              ))}
            </ul>
            {list.trophies.length > COLLAPSED_COUNT && (
              <button type="button" className="btn btn-ghost btn-sm mt-4" onClick={() => setShowAll((v) => !v)}>
                {showAll ? 'Show fewer' : `Show all ${list.trophies.length} trophies`}
              </button>
            )}
          </>
        )
      )}
    </div>
  );
};

/**
 * Game details window: the signed-in user's PlayStation trophies for this game, one block per platform.
 * Renders nothing unless PlayStation is linked and the game is in their PlayStation library.
 */
const PsnTrophiesSection: React.FC<{ gameId: string }> = ({ gameId }) => {
  const [data, setData] = useState<PsnGameTrophies | null>(null);

  useEffect(() => {
    let cancelled = false;
    setData(null);
    fetch(`/api/psn/games/${gameId}`, { credentials: 'include' })
      .then((r) => (r.ok ? r.json() : null))
      .then((next: PsnGameTrophies | null) => !cancelled && setData(next))
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, [gameId]);

  if (!data?.inLibrary) return null;

  return (
    <section aria-labelledby={`psn-trophies-${gameId}`} className="mt-10 border-t border-base-300 pt-8">
      <h3 id={`psn-trophies-${gameId}`} className="text-2xl font-bold [font-stretch:80%]">Your PlayStation trophies</h3>
      {data.lists.length === 0 ? (
        <p className="mt-4 text-sm text-muted">PlayStation has no trophies for this game on your profile.</p>
      ) : (
        data.lists.map((list, i) => (
          <TrophyList key={`${list.platform}-${i}`} list={list} id={`psn-trophies-${gameId}-${i}`} />
        ))
      )}
    </section>
  );
};

export default PsnTrophiesSection;
