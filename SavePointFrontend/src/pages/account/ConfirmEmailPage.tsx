import React, { useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { errorText, postJson, readLinkFragment } from '../../lib/accountApi';
import { requestSignIn } from '../../lib/signInPrompt';

type State = 'ready' | 'working' | 'done' | 'failed';

/**
 * Opened from the confirmation email (/confirm-email#uid=..&code=..). Confirms on a click rather than
 * on load, so mail scanners that open links don't confirm on the user's behalf.
 */
const ConfirmEmailPage: React.FC = () => {
  const location = useLocation();
  const navigate = useNavigate();
  const link = readLinkFragment(location.hash);
  const [state, setState] = useState<State>(link ? 'ready' : 'failed');
  const [message, setMessage] = useState(link ? '' : 'This link is incomplete. Open it straight from the email, or ask for a new one from the sign-in window.');

  const confirm = async () => {
    if (!link) return;
    setState('working');
    try {
      const result = await postJson('/api/auth/confirm-email', { userId: link.uid, code: link.code });
      setMessage(result.ok ? result.data.message ?? 'Email address confirmed.' : errorText(result, 'This link didn’t work.')[0]);
      setState(result.ok ? 'done' : 'failed');
    } catch {
      setMessage("Couldn't reach SavePoint. Check your connection and try again.");
      setState('ready');
    }
  };

  const signIn = () => {
    navigate('/', { replace: true });
    requestSignIn();
  };

  return (
    <div className="mx-auto flex max-w-xl flex-col items-start gap-4 px-6 py-24">
      <h1 className="text-3xl">
        {state === 'done' ? 'You’re all set' : state === 'failed' ? 'That link didn’t work' : 'Confirm your email address'}
      </h1>
      <p className="text-base-content/70" role={state === 'ready' ? undefined : 'status'}>
        {message || 'One click and your account is ready to use.'}
      </p>
      {(state === 'ready' || state === 'working') && (
        <button type="button" className="btn btn-primary mt-2" onClick={confirm} disabled={state === 'working'}>
          {state === 'working' && <span className="loading loading-spinner loading-sm" aria-hidden="true" />}
          Confirm email address
        </button>
      )}
      {state === 'done' && (
        <button type="button" className="btn btn-primary mt-2" onClick={signIn}>
          Sign in
        </button>
      )}
      {state === 'failed' && (
        <p className="text-sm text-muted">
          Links work for 24 hours. To get a new one, open the sign-in window, enter your email address and password,
          and choose “Send the confirmation link again”.
        </p>
      )}
    </div>
  );
};

export default ConfirmEmailPage;
