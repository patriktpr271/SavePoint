import React, { useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { AlertCircle, Check, Circle } from 'lucide-react';
import { errorText, postJson, readLinkFragment } from '../../lib/accountApi';
import { passwordRules } from '../../lib/passwordRules';
import { requestSignIn } from '../../lib/signInPrompt';

/** Opened from the reset email (/reset-password#uid=..&code=..). */
const ResetPasswordPage: React.FC = () => {
  const location = useLocation();
  const navigate = useNavigate();
  const link = readLinkFragment(location.hash);
  const [password, setPassword] = useState('');
  const [confirm, setConfirm] = useState('');
  const [errors, setErrors] = useState<string[]>([]);
  const [loading, setLoading] = useState(false);
  const [done, setDone] = useState(false);

  const submit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!link) return;
    const problems: string[] = [];
    if (password !== confirm) problems.push("The two passwords don't match.");
    const unmet = passwordRules.filter((r) => !r.test(password));
    if (unmet.length > 0) problems.push(`Your password still needs: ${unmet.map((r) => r.label.toLowerCase()).join(', ')}.`);
    setErrors(problems);
    if (problems.length > 0) return;

    setLoading(true);
    try {
      const result = await postJson('/api/auth/reset-password', { userId: link.uid, code: link.code, newPassword: password });
      if (result.ok) setDone(true);
      else setErrors(errorText(result, "Your password couldn't be changed."));
    } catch {
      setErrors(["Couldn't reach SavePoint. Check your connection and try again."]);
    } finally {
      setLoading(false);
    }
  };

  const signIn = () => {
    navigate('/', { replace: true });
    requestSignIn();
  };

  if (!link) {
    return (
      <div className="mx-auto flex max-w-xl flex-col items-start gap-3 px-6 py-24">
        <h1 className="text-3xl">That link didn’t work</h1>
        <p className="text-base-content/70">
          It’s incomplete. Open it straight from the email, or ask for a new one with “Forgot password?” in the sign-in window.
        </p>
      </div>
    );
  }

  if (done) {
    return (
      <div className="mx-auto flex max-w-xl flex-col items-start gap-3 px-6 py-24">
        <h1 className="text-3xl">Password changed</h1>
        <p className="text-base-content/70" role="status">
          You’ve been signed out on your other devices. Sign in with your new password.
        </p>
        <button type="button" className="btn btn-primary mt-2" onClick={signIn}>
          Sign in
        </button>
      </div>
    );
  }

  return (
    <div className="mx-auto max-w-md px-6 py-24">
      <h1 className="text-3xl">Choose a new password</h1>
      <form onSubmit={submit} className="mt-8 space-y-5">
        <div>
          <label htmlFor="new-password" className="mb-1.5 block text-sm font-medium">New password</label>
          <input
            id="new-password"
            type="password"
            autoComplete="new-password"
            className="input w-full"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            aria-describedby="new-password-rules"
            required
          />
          <ul id="new-password-rules" className="mt-2 grid grid-cols-2 gap-x-4 gap-y-1 text-xs text-muted">
            {passwordRules.map((rule) => {
              const met = rule.test(password);
              return (
                <li key={rule.label} className={`flex items-center gap-1.5 ${met ? 'text-base-content' : ''}`}>
                  {met ? <Check size={12} aria-hidden="true" /> : <Circle size={12} aria-hidden="true" />}
                  {rule.label}
                </li>
              );
            })}
          </ul>
        </div>
        <div>
          <label htmlFor="confirm-password" className="mb-1.5 block text-sm font-medium">Type it again</label>
          <input
            id="confirm-password"
            type="password"
            autoComplete="new-password"
            className="input w-full"
            value={confirm}
            onChange={(e) => setConfirm(e.target.value)}
            required
          />
        </div>

        {errors.length > 0 && (
          <div role="alert" className="flex gap-3 rounded-field border border-error/40 bg-error/10 p-3 text-sm text-error">
            <AlertCircle size={18} className="mt-0.5 shrink-0" aria-hidden="true" />
            <ul className="space-y-1">
              {errors.map((error) => (
                <li key={error}>{error}</li>
              ))}
            </ul>
          </div>
        )}

        <button type="submit" className="btn btn-primary w-full" disabled={loading}>
          {loading && <span className="loading loading-spinner loading-sm" aria-hidden="true" />}
          Change password
        </button>
      </form>
    </div>
  );
};

export default ResetPasswordPage;
