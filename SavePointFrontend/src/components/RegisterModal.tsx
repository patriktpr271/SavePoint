import React, { useState } from 'react';
import { Eye, EyeOff, AlertCircle, Check, Circle } from 'lucide-react';
import Modal from './ui/Modal';
import BrandMark from './ui/BrandMark';
import { passwordRules } from '../lib/passwordRules';

interface RegisterModalProps {
  isOpen: boolean;
  onClose: () => void;
  onSwitchToLogin?: () => void;
}

const initialFormState = {
  username: '',
  displayName: '',
  email: '',
  password: '',
  confirmPassword: '',
};

const Field: React.FC<{
  id: string;
  label: string;
  hint?: string;
  children: React.ReactNode;
}> = ({ id, label, hint, children }) => (
  <div>
    <label htmlFor={id} className="mb-1.5 block text-sm font-medium">
      {label}
    </label>
    {children}
    {hint && <p id={`${id}-hint`} className="mt-1.5 text-xs text-muted">{hint}</p>}
  </div>
);

const RegisterModal: React.FC<RegisterModalProps> = ({ isOpen, onClose, onSwitchToLogin }) => {
  const [formData, setFormData] = useState(initialFormState);
  const [errors, setErrors] = useState<string[]>([]);
  const [loading, setLoading] = useState(false);
  const [showPassword, setShowPassword] = useState(false);
  const [created, setCreated] = useState(false);
  const [needsConfirmation, setNeedsConfirmation] = useState(false);

  const handleClose = () => {
    setFormData(initialFormState);
    setErrors([]);
    setShowPassword(false);
    setCreated(false);
    onClose();
  };

  const handleInputChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const { name, value } = e.target;
    setFormData((prev) => ({ ...prev, [name]: value }));
    setErrors([]);
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();

    const newErrors: string[] = [];
    if (Object.values(formData).some((v) => !v)) newErrors.push('Fill in every field to create your account.');
    if (formData.password !== formData.confirmPassword) newErrors.push("The two passwords don't match.");
    const unmet = passwordRules.filter((r) => !r.test(formData.password));
    if (formData.password && unmet.length > 0) {
      newErrors.push(`Your password still needs: ${unmet.map((r) => r.label.toLowerCase()).join(', ')}.`);
    }
    if (newErrors.length > 0) {
      setErrors(newErrors);
      return;
    }

    setLoading(true);
    try {
      const response = await fetch('/api/auth/register', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        credentials: 'include',
        body: JSON.stringify({
          userName: formData.username,
          displayName: formData.displayName,
          email: formData.email,
          password: formData.password,
        }),
      });

      const data = await response.json().catch(() => ({}));
      if (response.ok) {
        setNeedsConfirmation(Boolean(data.confirmationRequired));
        setCreated(true);
        return;
      }
      if (response.status === 429) {
        setErrors(['Too many attempts. Wait a minute, then try again.']);
        return;
      }

      if (data.errors) {
        const modelStateErrors: string[] = [];
        Object.values(data.errors).forEach((errorArray) => {
          if (Array.isArray(errorArray)) modelStateErrors.push(...errorArray);
        });
        setErrors(modelStateErrors);
      } else if (data.message) {
        setErrors([data.message]);
      } else {
        setErrors(["Your account couldn't be created. Try again in a moment."]);
      }
    } catch (err) {
      console.error('Registration error:', err);
      setErrors(["Couldn't reach SavePoint. Check your connection and try again."]);
    } finally {
      setLoading(false);
    }
  };

  return (
    <Modal open={isOpen} onClose={handleClose} labelledBy="register-title" className="max-w-md">
      <div className="p-6 sm:p-8">
        <BrandMark size={32} />

        {created ? (
          <div role="status">
            <h2 id="register-title" className="mt-5 text-2xl font-bold">
              {needsConfirmation ? 'Check your email' : 'Account created'}
            </h2>
            {needsConfirmation ? (
              <p className="mt-2 text-sm text-base-content/70">
                We sent a link to <span className="font-medium text-base-content">{formData.email}</span>. Open it to
                confirm your address, then sign in. The link works for 24 hours; an account that isn’t confirmed
                within two days is removed.
              </p>
            ) : (
              <p className="mt-2 text-sm text-base-content/70">
                Welcome to SavePoint, {formData.displayName}. Sign in to start building your lists.
              </p>
            )}
            <button
              type="button"
              className="btn btn-primary mt-7 w-full"
              onClick={() => {
                handleClose();
                onSwitchToLogin?.();
              }}
            >
              Sign in
            </button>
          </div>
        ) : (
          <>
            <h2 id="register-title" className="mt-5 text-2xl font-bold">Create your save file</h2>
            <p className="mt-1.5 text-sm text-base-content/65">
              Track what you want to play, what you've finished, and what you thought of it.
            </p>

            <form onSubmit={handleSubmit} className="mt-7 space-y-4">
              <div className="grid gap-4 sm:grid-cols-2">
                <Field id="reg-username" label="Username" hint="Used to sign in">
                  <input
                    id="reg-username"
                    data-autofocus
                    name="username"
                    autoComplete="username"
                    value={formData.username}
                    onChange={handleInputChange}
                    className="input w-full"
                    placeholder="player_one"
                    aria-describedby="reg-username-hint"
                    required
                  />
                </Field>
                <Field id="reg-display" label="Display name" hint="Shown on your reviews">
                  <input
                    id="reg-display"
                    name="displayName"
                    autoComplete="nickname"
                    value={formData.displayName}
                    onChange={handleInputChange}
                    className="input w-full"
                    placeholder="Player One"
                    aria-describedby="reg-display-hint"
                    required
                  />
                </Field>
              </div>

              <Field id="reg-email" label="Email">
                <input
                  id="reg-email"
                  type="email"
                  name="email"
                  autoComplete="email"
                  value={formData.email}
                  onChange={handleInputChange}
                  className="input w-full"
                  placeholder="you@example.com"
                  required
                />
              </Field>

              <Field id="reg-password" label="Password">
                <div className="relative">
                  <input
                    id="reg-password"
                    type={showPassword ? 'text' : 'password'}
                    name="password"
                    autoComplete="new-password"
                    value={formData.password}
                    onChange={handleInputChange}
                    className="input w-full pr-11"
                    aria-describedby="reg-password-rules"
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
                <ul id="reg-password-rules" className="mt-2 grid grid-cols-2 gap-x-3 gap-y-1 text-xs">
                  {passwordRules.map((rule) => {
                    const met = rule.test(formData.password);
                    return (
                      <li key={rule.label} className={`flex items-center gap-1.5 ${met ? 'text-accent' : 'text-muted'}`}>
                        {met ? <Check size={12} aria-hidden="true" /> : <Circle size={10} aria-hidden="true" />}
                        {rule.label}
                        <span className="sr-only">{met ? '(done)' : '(not yet)'}</span>
                      </li>
                    );
                  })}
                </ul>
              </Field>

              <Field id="reg-confirm" label="Confirm password">
                <input
                  id="reg-confirm"
                  type={showPassword ? 'text' : 'password'}
                  name="confirmPassword"
                  autoComplete="new-password"
                  value={formData.confirmPassword}
                  onChange={handleInputChange}
                  className="input w-full"
                  required
                />
              </Field>

              {errors.length > 0 && (
                <div role="alert" className="flex gap-3 rounded-field border border-error/40 bg-error/10 p-3 text-sm text-error">
                  <AlertCircle size={18} className="mt-0.5 shrink-0" aria-hidden="true" />
                  <ul className="space-y-1">
                    {errors.map((error, index) => (
                      <li key={index}>{error}</li>
                    ))}
                  </ul>
                </div>
              )}

              <button type="submit" className="btn btn-primary w-full" disabled={loading}>
                {loading ? (
                  <>
                    <span className="loading loading-spinner loading-sm" aria-hidden="true" />
                    Creating account…
                  </>
                ) : (
                  'Create account'
                )}
              </button>
            </form>

            {onSwitchToLogin && (
              <p className="mt-6 text-center text-sm text-base-content/65">
                Already have an account?{' '}
                <button
                  type="button"
                  onClick={() => {
                    handleClose();
                    onSwitchToLogin();
                  }}
                  className="font-medium underline underline-offset-4"
                >
                  Sign in
                </button>
              </p>
            )}
          </>
        )}
      </div>
    </Modal>
  );
};

export default RegisterModal;
