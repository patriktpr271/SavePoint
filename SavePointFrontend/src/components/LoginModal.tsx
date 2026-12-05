import React, { useState } from 'react';
import { Eye, EyeOff, AlertCircle } from 'lucide-react';
import { useAuth } from '../contexts/AuthContext';
import { postJson, errorText } from '../lib/accountApi';
import Modal from './ui/Modal';
import BrandMark from './ui/BrandMark';

interface LoginModalProps {
  isOpen: boolean;
  onClose: () => void;
  onLoginSuccess?: (user: unknown) => void;
  onSwitchToRegister?: () => void;
}

/** password → (code, if two-step sign-in is on); or the "forgot password" detour. */
type Step = 'password' | 'code' | 'forgot' | 'forgot-sent';

const initialFormState = {
  emailOrUsername: '',
  password: '',
  rememberMe: false,
};

const ErrorBox: React.FC<{ errors: string[] }> = ({ errors }) =>
  errors.length === 0 ? null : (
    <div role="alert" className="flex gap-3 rounded-field border border-error/40 bg-error/10 p-3 text-sm text-error">
      <AlertCircle size={18} className="mt-0.5 shrink-0" aria-hidden="true" />
      <ul className="space-y-1">
        {errors.map((error, index) => (
          <li key={index}>{error}</li>
        ))}
      </ul>
    </div>
  );

const SubmitButton: React.FC<{ loading: boolean; busyLabel: string; children: React.ReactNode }> = ({ loading, busyLabel, children }) => (
  <button type="submit" className="btn btn-primary w-full" disabled={loading}>
    {loading ? (
      <>
        <span className="loading loading-spinner loading-sm" aria-hidden="true" />
        {busyLabel}
      </>
    ) : (
      children
    )}
  </button>
);

const LoginModal: React.FC<LoginModalProps> = ({ isOpen, onClose, onLoginSuccess, onSwitchToRegister }) => {
  const { login } = useAuth();
  const [step, setStep] = useState<Step>('password');
  const [formData, setFormData] = useState(initialFormState);
  const [code, setCode] = useState('');
  const [useRecoveryCode, setUseRecoveryCode] = useState(false);
  const [resetEmail, setResetEmail] = useState('');
  const [errors, setErrors] = useState<string[]>([]);
  const [notice, setNotice] = useState<string | null>(null);
  const [unconfirmed, setUnconfirmed] = useState(false);
  const [loading, setLoading] = useState(false);
  const [showPassword, setShowPassword] = useState(false);

  const reset = () => {
    setStep('password');
    setFormData(initialFormState);
    setCode('');
    setUseRecoveryCode(false);
    setResetEmail('');
    setErrors([]);
    setNotice(null);
    setUnconfirmed(false);
    setShowPassword(false);
  };

  const handleClose = () => {
    reset();
    onClose();
  };

  const finish = (user: unknown) => {
    login(user as Parameters<typeof login>[0]);
    handleClose();
    onLoginSuccess?.(user);
  };

  const handleInputChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const { name, value, type, checked } = e.target;
    setFormData((prev) => ({ ...prev, [name]: type === 'checkbox' ? checked : value }));
  };

  const run = async (action: () => Promise<void>) => {
    setLoading(true);
    setErrors([]);
    setNotice(null);
    try {
      await action();
    } catch (error) {
      console.error('Sign-in error:', error);
      setErrors(["Couldn't reach SavePoint. Check your connection and try again."]);
    } finally {
      setLoading(false);
    }
  };

  const submitPassword = (e: React.FormEvent) => {
    e.preventDefault();
    setUnconfirmed(false);
    return run(async () => {
      const result = await postJson<{ user?: unknown; requiresTwoFactor?: boolean; emailNotConfirmed?: boolean }>(
        '/api/auth/login',
        formData,
      );
      if (result.ok && result.data.requiresTwoFactor) {
        setStep('code');
      } else if (result.ok) {
        finish(result.data.user);
      } else {
        setUnconfirmed(Boolean(result.data.emailNotConfirmed));
        setErrors(errorText(result, 'Sign-in failed. Check your details and try again.'));
      }
    });
  };

  const submitCode = (e: React.FormEvent) => {
    e.preventDefault();
    return run(async () => {
      const result = await postJson<{ user?: unknown; restart?: boolean }>('/api/auth/login-2fa', {
        code,
        isRecoveryCode: useRecoveryCode,
        rememberMe: formData.rememberMe,
      });
      if (result.ok) {
        finish(result.data.user);
        return;
      }
      if (result.data.restart) {
        setStep('password');
        setFormData((prev) => ({ ...prev, password: '' }));
      }
      setCode('');
      setErrors(errorText(result, "That code didn't work. Try again."));
    });
  };

  const resendConfirmation = () =>
    run(async () => {
      const identifier = formData.emailOrUsername.trim();
      if (!identifier.includes('@')) {
        setErrors(['Enter the email address you signed up with, then ask for a new link.']);
        return;
      }
      const result = await postJson('/api/auth/resend-confirmation', { email: identifier });
      if (result.ok) {
        setUnconfirmed(false);
        setNotice('If that address has an unconfirmed account, a new link is on its way. Check your spam folder too.');
      } else {
        setErrors(errorText(result, "Couldn't send a new link. Try again in a moment."));
      }
    });

  const submitForgot = (e: React.FormEvent) => {
    e.preventDefault();
    return run(async () => {
      const result = await postJson('/api/auth/forgot-password', { email: resetEmail.trim() });
      if (result.ok) setStep('forgot-sent');
      else setErrors(errorText(result, "Couldn't send the reset link. Try again in a moment."));
    });
  };

  const titles: Record<Step, [string, string]> = {
    password: ['Continue where you left off', 'Sign in to your SavePoint account.'],
    code: [
      'Two-step sign-in',
      useRecoveryCode
        ? 'Enter one of the recovery codes you saved. Each one works once.'
        : 'Enter the 6-digit code from your authenticator app.',
    ],
    forgot: ['Reset your password', 'We’ll email you a link to choose a new one.'],
    'forgot-sent': ['Check your email', 'If that address has a SavePoint account, a reset link is on its way. It works for one hour.'],
  };

  return (
    <Modal open={isOpen} onClose={handleClose} labelledBy="login-title" className="max-w-md">
      <div className="p-6 sm:p-8">
        <BrandMark size={32} />
        <h2 id="login-title" className="mt-5 text-2xl font-bold">{titles[step][0]}</h2>
        <p className="mt-1.5 text-sm text-base-content/65">{titles[step][1]}</p>

        {step === 'password' && (
          <form onSubmit={submitPassword} className="mt-7 space-y-5">
            <div>
              <label htmlFor="login-identifier" className="mb-1.5 block text-sm font-medium">
                Email or username
              </label>
              <input
                id="login-identifier"
                data-autofocus
                type="text"
                name="emailOrUsername"
                autoComplete="username"
                value={formData.emailOrUsername}
                onChange={handleInputChange}
                className="input w-full"
                placeholder="you@example.com or username"
                required
              />
            </div>

            <div>
              <div className="mb-1.5 flex items-baseline justify-between">
                <label htmlFor="login-password" className="block text-sm font-medium">
                  Password
                </label>
                <button
                  type="button"
                  className="text-sm text-base-content/65 underline-offset-4 hover:text-base-content hover:underline"
                  onClick={() => {
                    setErrors([]);
                    setResetEmail(formData.emailOrUsername.includes('@') ? formData.emailOrUsername : '');
                    setStep('forgot');
                  }}
                >
                  Forgot password?
                </button>
              </div>
              <div className="relative">
                <input
                  id="login-password"
                  type={showPassword ? 'text' : 'password'}
                  name="password"
                  autoComplete="current-password"
                  value={formData.password}
                  onChange={handleInputChange}
                  className="input w-full pr-11"
                  placeholder="Your password"
                  required
                />
                <button
                  type="button"
                  onClick={() => setShowPassword((v) => !v)}
                  className="btn btn-ghost btn-xs btn-square absolute right-2 top-1/2 -translate-y-1/2 text-muted"
                  aria-label={showPassword ? 'Hide password' : 'Show password'}
                  aria-pressed={showPassword}
                >
                  {showPassword ? <EyeOff size={16} /> : <Eye size={16} />}
                </button>
              </div>
            </div>

            <label className="flex w-fit cursor-pointer items-center gap-2 text-sm">
              <input
                type="checkbox"
                name="rememberMe"
                checked={formData.rememberMe}
                onChange={handleInputChange}
                className="checkbox checkbox-primary checkbox-sm"
              />
              Keep me signed in
            </label>

            <ErrorBox errors={errors} />
            {unconfirmed && (
              <button type="button" className="btn btn-outline btn-sm w-full" onClick={resendConfirmation} disabled={loading}>
                Send the confirmation link again
              </button>
            )}
            {notice && (
              <p role="status" className="border-l-2 border-base-300 py-1 pl-3 text-sm text-base-content/75">
                {notice}
              </p>
            )}

            <SubmitButton loading={loading} busyLabel="Signing in…">Sign in</SubmitButton>
          </form>
        )}

        {step === 'code' && (
          <form onSubmit={submitCode} className="mt-7 space-y-5">
            <div>
              <label htmlFor="login-code" className="mb-1.5 block text-sm font-medium">
                {useRecoveryCode ? 'Recovery code' : 'Code'}
              </label>
              <input
                id="login-code"
                data-autofocus
                autoFocus
                type="text"
                name="code"
                autoComplete="one-time-code"
                inputMode={useRecoveryCode ? 'text' : 'numeric'}
                value={code}
                onChange={(e) => setCode(e.target.value)}
                className="input score w-full text-lg tracking-[0.2em]"
                placeholder={useRecoveryCode ? 'XXXXX-XXXXX' : '123456'}
                maxLength={useRecoveryCode ? 16 : 7}
                required
              />
            </div>

            <ErrorBox errors={errors} />
            <SubmitButton loading={loading} busyLabel="Checking…">Sign in</SubmitButton>

            <div className="flex justify-between text-sm">
              <button
                type="button"
                className="text-base-content/65 underline-offset-4 hover:text-base-content hover:underline"
                onClick={() => {
                  setUseRecoveryCode((v) => !v);
                  setCode('');
                  setErrors([]);
                }}
              >
                {useRecoveryCode ? 'Use the authenticator app' : 'Lost your phone? Use a recovery code'}
              </button>
              <button
                type="button"
                className="text-base-content/65 underline-offset-4 hover:text-base-content hover:underline"
                onClick={reset}
              >
                Start over
              </button>
            </div>
          </form>
        )}

        {step === 'forgot' && (
          <form onSubmit={submitForgot} className="mt-7 space-y-5">
            <div>
              <label htmlFor="reset-email" className="mb-1.5 block text-sm font-medium">
                Email address
              </label>
              <input
                id="reset-email"
                data-autofocus
                autoFocus
                type="email"
                autoComplete="email"
                value={resetEmail}
                onChange={(e) => setResetEmail(e.target.value)}
                className="input w-full"
                placeholder="you@example.com"
                required
              />
            </div>
            <ErrorBox errors={errors} />
            <SubmitButton loading={loading} busyLabel="Sending…">Send reset link</SubmitButton>
            <button type="button" className="btn btn-ghost btn-sm w-full" onClick={() => setStep('password')}>
              Back to sign in
            </button>
          </form>
        )}

        {step === 'forgot-sent' && (
          <button type="button" className="btn btn-primary mt-7 w-full" onClick={() => setStep('password')}>
            Back to sign in
          </button>
        )}

        {step === 'password' && onSwitchToRegister && (
          <p className="mt-6 text-center text-sm text-base-content/65">
            New to SavePoint?{' '}
            <button
              type="button"
              onClick={() => {
                handleClose();
                onSwitchToRegister();
              }}
              className="font-medium underline underline-offset-4"
            >
              Create an account
            </button>
          </p>
        )}
      </div>
    </Modal>
  );
};

export default LoginModal;
