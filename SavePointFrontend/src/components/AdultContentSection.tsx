import React, { useEffect, useState } from 'react';
import { useLocation } from 'react-router-dom';
import { AlertCircle } from 'lucide-react';
import { useAuth } from '../contexts/AuthContext';
import { saveShowAdultGames } from '../lib/adultContent';

/**
 * "Show adult games" on the profile page. Off by default; turning it on needs the 18+ confirmation.
 * Adult means sexual content (IGDB theme "Erotic", ESRB AO, Steam's adult-only descriptors), not violence.
 */
const AdultContentSection: React.FC = () => {
  const { user, checkAuth } = useAuth();
  const [confirming, setConfirming] = useState(false);
  const [confirmed, setConfirmed] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const { hash } = useLocation();

  // Linked from the adult game notice (/profile#adult-content).
  useEffect(() => {
    if (hash === '#adult-content') document.getElementById('adult-content')?.scrollIntoView({ block: 'center' });
  }, [hash, user]);

  if (!user) return null;
  const on = Boolean(user.showAdultGames);

  const save = async (show: boolean) => {
    setBusy(true);
    setError(null);
    const result = await saveShowAdultGames(show, show && confirmed);
    if (result.ok) {
      setConfirming(false);
      setConfirmed(false);
      await checkAuth();
    } else {
      setError(result.message ?? null);
    }
    setBusy(false);
  };

  return (
    <section id="adult-content" aria-labelledby="adult-content-title" className="mt-10">
      <h2 id="adult-content-title" className="mb-2 text-xl font-bold sm:text-2xl">Adult games</h2>
      <p className="text-sm text-base-content/75">
        Games with sexual content are hidden from search, lists and game pages. Games rated 18+ only for violence are always shown.
      </p>

      <div className="mt-4 flex items-center justify-between gap-4 rounded-box border border-base-300 bg-base-100 p-4">
        <span className="text-sm font-medium">{on ? 'Adult games are shown' : 'Adult games are hidden'}</span>
        {on ? (
          <button type="button" className="btn btn-sm" disabled={busy} onClick={() => save(false)}>
            Hide adult games
          </button>
        ) : !confirming ? (
          <button type="button" className="btn btn-sm" onClick={() => setConfirming(true)}>
            Show adult games
          </button>
        ) : null}
      </div>

      {!on && confirming && (
        <div className="mt-3 rounded-box border border-base-300 bg-base-100 p-4">
          <label className="flex items-start gap-3 text-sm">
            <input
              type="checkbox"
              className="checkbox checkbox-sm mt-0.5"
              checked={confirmed}
              onChange={(e) => setConfirmed(e.target.checked)}
            />
            <span>I am 18 or older and want to see games with sexual content.</span>
          </label>
          <div className="mt-4 flex justify-end gap-2">
            <button type="button" className="btn btn-ghost btn-sm" onClick={() => { setConfirming(false); setConfirmed(false); }}>
              Cancel
            </button>
            <button type="button" className="btn btn-primary btn-sm" disabled={!confirmed || busy} onClick={() => save(true)}>
              Show adult games
            </button>
          </div>
        </div>
      )}

      {error && (
        <p role="alert" className="mt-3 flex items-center gap-2 text-sm text-error">
          <AlertCircle size={14} aria-hidden="true" /> {error}
        </p>
      )}
    </section>
  );
};

export default AdultContentSection;
