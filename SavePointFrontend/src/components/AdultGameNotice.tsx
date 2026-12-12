import React from 'react';
import { Link } from 'react-router-dom';
import { EyeOff } from 'lucide-react';
import { requestSignIn } from '../lib/signInPrompt';

interface AdultGameNoticeProps {
  titleId: string;
  signedIn: boolean;
  /** Load this one game anyway (signed-in users only). */
  onShowAnyway: () => void;
}

/** Shown in the game dialog instead of an adult game's details when the viewer hasn't turned on adult games. */
const AdultGameNotice: React.FC<AdultGameNoticeProps> = ({ titleId, signedIn, onShowAnyway }) => (
  <div className="flex flex-col items-start gap-4 p-6 pt-12 sm:p-10 sm:pt-14" data-testid="adult-game-notice">
    <EyeOff size={28} className="text-subtle" aria-hidden="true" />
    <h2 id={titleId} className="text-3xl">Adult content</h2>
    <p className="max-w-[55ch] text-base-content/80">
      This game is marked as adult (sexual) content, so SavePoint hides it unless you turn adult games on.
    </p>
    {signedIn ? (
      <div className="flex flex-wrap gap-2">
        <button type="button" className="btn btn-primary btn-sm" onClick={onShowAnyway}>
          Show this game
        </button>
        <Link to="/profile#adult-content" className="btn btn-ghost btn-sm">
          Turn on adult games
        </Link>
      </div>
    ) : (
      <div className="flex flex-col items-start gap-2">
        <p className="text-sm text-muted">Sign in and turn on adult games on your profile to see it.</p>
        <button type="button" className="btn btn-primary btn-sm" onClick={() => requestSignIn()}>
          Sign in
        </button>
      </div>
    )}
  </div>
);

export default AdultGameNotice;
