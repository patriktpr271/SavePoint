import React, { useCallback, useEffect, useState } from 'react';
import QRCode from 'qrcode';
import { AlertCircle, ShieldCheck } from 'lucide-react';
import { useAuth } from '../contexts/AuthContext';
import { AuthenticatorSetup, TwoFactorStatus, errorText, postJson } from '../lib/accountApi';

type View = 'status' | 'setup' | 'codes' | 'confirm-disable' | 'confirm-new-codes';

const CodeInput: React.FC<{ id: string; value: string; onChange: (v: string) => void }> = ({ id, value, onChange }) => (
  <input
    id={id}
    type="text"
    inputMode="numeric"
    autoComplete="one-time-code"
    maxLength={7}
    className="input score w-40 text-lg tracking-[0.2em]"
    placeholder="123456"
    value={value}
    onChange={(e) => onChange(e.target.value)}
    required
  />
);

/**
 * Two-step sign-in (authenticator app) on the profile page. Admin accounts need it for the admin area
 * and can't turn it off.
 */
const TwoFactorSection: React.FC = () => {
  const { isAdmin, checkAuth } = useAuth();
  const [status, setStatus] = useState<TwoFactorStatus | null>(null);
  const [view, setView] = useState<View>('status');
  const [setup, setSetup] = useState<AuthenticatorSetup | null>(null);
  const [qr, setQr] = useState<string | null>(null);
  const [code, setCode] = useState('');
  const [recoveryCodes, setRecoveryCodes] = useState<string[]>([]);
  const [errors, setErrors] = useState<string[]>([]);
  const [busy, setBusy] = useState(false);

  const loadStatus = useCallback(async () => {
    const response = await fetch('/api/auth/2fa', { credentials: 'include' });
    if (response.ok) setStatus(await response.json());
  }, []);

  useEffect(() => {
    loadStatus();
  }, [loadStatus]);

  useEffect(() => {
    if (!setup) {
      setQr(null);
      return;
    }
    QRCode.toDataURL(setup.authenticatorUri, { margin: 1, width: 192 }).then(setQr, () => setQr(null));
  }, [setup]);

  const act = async (action: () => Promise<void>) => {
    setBusy(true);
    setErrors([]);
    try {
      await action();
    } catch {
      setErrors(["Couldn't reach SavePoint. Check your connection and try again."]);
    } finally {
      setBusy(false);
    }
  };

  const startSetup = () =>
    act(async () => {
      const result = await postJson<AuthenticatorSetup>('/api/auth/2fa/authenticator');
      if (!result.ok) return setErrors(errorText(result, 'Setup couldn’t start.'));
      setSetup(result.data);
      setCode('');
      setView('setup');
    });

  const enable = (e: React.FormEvent) => {
    e.preventDefault();
    return act(async () => {
      const result = await postJson<{ recoveryCodes: string[] }>('/api/auth/2fa/enable', { code });
      if (!result.ok) return setErrors(errorText(result, 'That code didn’t work.'));
      setRecoveryCodes(result.data.recoveryCodes);
      setSetup(null);
      setCode('');
      setView('codes');
      await Promise.all([loadStatus(), checkAuth()]);
    });
  };

  const newCodes = (e: React.FormEvent) => {
    e.preventDefault();
    return act(async () => {
      const result = await postJson<{ recoveryCodes: string[] }>('/api/auth/2fa/recovery-codes', { code });
      if (!result.ok) return setErrors(errorText(result, 'That code didn’t work.'));
      setRecoveryCodes(result.data.recoveryCodes);
      setCode('');
      setView('codes');
      await loadStatus();
    });
  };

  const disable = (e: React.FormEvent) => {
    e.preventDefault();
    return act(async () => {
      const result = await postJson('/api/auth/2fa/disable', { code });
      if (!result.ok) return setErrors(errorText(result, 'That code didn’t work.'));
      setCode('');
      setView('status');
      await Promise.all([loadStatus(), checkAuth()]);
    });
  };

  const downloadCodes = () => {
    const blob = new Blob([`SavePoint recovery codes\nEach code works once.\n\n${recoveryCodes.join('\n')}\n`], { type: 'text/plain' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = 'savepoint-recovery-codes.txt';
    a.click();
    URL.revokeObjectURL(url);
  };

  const cancel = () => {
    setView('status');
    setSetup(null);
    setCode('');
    setErrors([]);
  };

  if (!status) return null;

  const errorBox = errors.length > 0 && (
    <div role="alert" className="mt-4 flex gap-3 rounded-field border border-error/40 bg-error/10 p-3 text-sm text-error">
      <AlertCircle size={18} className="mt-0.5 shrink-0" aria-hidden="true" />
      <ul className="space-y-1">
        {errors.map((error) => (
          <li key={error}>{error}</li>
        ))}
      </ul>
    </div>
  );

  return (
    <section aria-labelledby="profile-2fa" className="mt-10">
      <h2 id="profile-2fa" className="mb-5 text-xl font-bold sm:text-2xl">Two-step sign-in</h2>
      <div className="rounded-box border border-base-300 bg-base-100 p-5 text-sm">
        {view === 'status' && (
          <>
            {status.enabled ? (
              <p className="flex items-start gap-2">
                <ShieldCheck size={18} className="mt-0.5 shrink-0 text-success" aria-hidden="true" />
                <span>
                  On. Signing in asks for a code from your authenticator app.{' '}
                  <span className="text-muted">{status.recoveryCodesLeft} recovery codes left.</span>
                </span>
              </p>
            ) : (
              <p className="text-base-content/75">
                Off. Turn it on to ask for a code from an authenticator app (Google Authenticator, Microsoft
                Authenticator, 2FAS, Aegis…) whenever you sign in.
                {isAdmin && ' Admin accounts need it to open the admin area.'}
              </p>
            )}
            {errorBox}
            <div className="mt-4 flex flex-wrap gap-2">
              {status.enabled ? (
                <>
                  <button type="button" className="btn btn-outline btn-sm" onClick={() => { setErrors([]); setView('confirm-new-codes'); }}>
                    New recovery codes
                  </button>
                  {!isAdmin && (
                    <button type="button" className="btn btn-ghost btn-sm" onClick={() => { setErrors([]); setView('confirm-disable'); }}>
                      Turn off
                    </button>
                  )}
                </>
              ) : (
                <button type="button" className="btn btn-primary btn-sm" onClick={startSetup} disabled={busy}>
                  Turn on
                </button>
              )}
            </div>
            {status.enabled && isAdmin && (
              <p className="mt-3 text-xs text-muted">Admin accounts can’t turn it off.</p>
            )}
          </>
        )}

        {view === 'setup' && setup && (
          <form onSubmit={enable}>
            <ol className="list-decimal space-y-4 pl-5">
              <li>
                Scan this code with your authenticator app.
                <div className="mt-3 flex flex-wrap items-center gap-5">
                  {qr && <img src={qr} alt="QR code for your authenticator app" width={160} height={160} className="rounded-field border border-base-300 bg-white p-1" />}
                  <div className="text-xs text-muted">
                    Can’t scan it? Enter this key:
                    <code className="score mt-1 block select-all text-sm text-base-content">{setup.sharedKey}</code>
                  </div>
                </div>
              </li>
              <li>
                <label htmlFor="tfa-enable-code">Type the 6-digit code the app shows.</label>
                <div className="mt-2">
                  <CodeInput id="tfa-enable-code" value={code} onChange={setCode} />
                </div>
              </li>
            </ol>
            {errorBox}
            <div className="mt-5 flex gap-2">
              <button type="submit" className="btn btn-primary btn-sm" disabled={busy}>Turn on</button>
              <button type="button" className="btn btn-ghost btn-sm" onClick={cancel}>Cancel</button>
            </div>
          </form>
        )}

        {view === 'codes' && (
          <div role="status">
            <p className="font-medium">Save your recovery codes</p>
            <p className="mt-1 text-base-content/75">
              If you lose your phone, each of these lets you sign in once. They won’t be shown again.
            </p>
            <ul className="score mt-4 grid grid-cols-2 gap-x-6 gap-y-1 rounded-field bg-base-200 p-4 text-sm sm:w-fit">
              {recoveryCodes.map((c) => (
                <li key={c} className="select-all">{c}</li>
              ))}
            </ul>
            <div className="mt-4 flex gap-2">
              <button type="button" className="btn btn-outline btn-sm" onClick={downloadCodes}>Download</button>
              <button type="button" className="btn btn-primary btn-sm" onClick={() => { setRecoveryCodes([]); setView('status'); }}>
                I’ve saved them
              </button>
            </div>
          </div>
        )}

        {(view === 'confirm-disable' || view === 'confirm-new-codes') && (
          <form onSubmit={view === 'confirm-disable' ? disable : newCodes}>
            <label htmlFor="tfa-confirm-code" className="block text-base-content/75">
              {view === 'confirm-disable'
                ? 'Enter a code from your authenticator app to turn two-step sign-in off.'
                : 'Enter a code from your authenticator app. Your old recovery codes stop working.'}
            </label>
            <div className="mt-3">
              <CodeInput id="tfa-confirm-code" value={code} onChange={setCode} />
            </div>
            {errorBox}
            <div className="mt-4 flex gap-2">
              <button type="submit" className="btn btn-primary btn-sm" disabled={busy}>
                {view === 'confirm-disable' ? 'Turn off' : 'Make new codes'}
              </button>
              <button type="button" className="btn btn-ghost btn-sm" onClick={cancel}>Cancel</button>
            </div>
          </form>
        )}
      </div>
    </section>
  );
};

export default TwoFactorSection;
