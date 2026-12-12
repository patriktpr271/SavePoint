import { useEffect, useState } from 'react';
import { IgdbSearchHit, searchIgdb, shouldSearchIgdb } from '../lib/igdbFallback';

/**
 * IGDB games for a search that found few local games. localTotal is null while the local search is loading.
 * A newer term cancels the older request, so a late answer never replaces a newer one. Failures show nothing.
 */
export function useIgdbFallback(term: string, localTotal: number | null, enabled: boolean) {
  const [games, setGames] = useState<IgdbSearchHit[]>([]);
  const [loading, setLoading] = useState(false);

  const active = enabled && localTotal !== null && shouldSearchIgdb(term, localTotal);
  const query = term.trim();

  useEffect(() => {
    setGames([]);
    if (!active) {
      setLoading(false);
      return;
    }

    const controller = new AbortController();
    setLoading(true);
    searchIgdb(query, controller.signal)
      .then((found) => {
        if (!controller.signal.aborted) setGames(found);
      })
      .catch(() => {
        // Aborted, rate-limited or IGDB down: the extra section just doesn't appear.
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [active, query]);

  return { games, loading };
}
