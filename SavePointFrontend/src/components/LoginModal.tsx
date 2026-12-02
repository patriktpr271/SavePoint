import React, { useState } from 'react';
import { Eye, EyeOff, AlertCircle } from 'lucide-react';
import { useAuth } from '../contexts/AuthContext';
import Modal from './ui/Modal';
import BrandMark from './ui/BrandMark';

interface LoginModalProps {
  isOpen: boolean;
  onClose: () => void;
  onLoginSuccess?: (user: unknown) => void;
  onSwitchToRegister?: () => void;
}

const initialFormState = {
  emailOrUsername: '',
  password: '',
  rememberMe: false,
};

const LoginModal: React.FC<LoginModalProps> = ({ isOpen, onClose, onLoginSuccess, onSwitchToRegister }) => {
  const { login } = useAuth();
  const [formData, setFormData] = useState(initialFormState);
  const [errors, setErrors] = useState<string[]>([]);
  const [loading, setLoading] = useState(false);
  const [showPassword, setShowPassword] = useState(false);

  const handleClose = () => {
    setFormData(initialFormState);
    setErrors([]);
    setShowPassword(false);
    onClose();
  };

  const handleInputChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const { name, value, type, checked } = e.target;
    setFormData((prev) => ({ ...prev, [name]: type === 'checkbox' ? checked : value }));
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setLoading(true);
    setErrors([]);

    try {
      const response = await fetch('/api/auth/login', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        credentials: 'include',
        body: JSON.stringify(formData),
      });

      const data = await response.json();

      if (response.ok) {
        login(data.user);
        handleClose();
        onLoginSuccess?.(data.user);
      } else if (data.message) {
        setErrors([data.message]);
      } else if (data.errors) {
        const modelStateErrors: string[] = [];
        Object.values(data.errors).forEach((errorArray) => {
          if (Array.isArray(errorArray)) modelStateErrors.push(...errorArray);
        });
        setErrors(modelStateErrors);
      } else {
        setErrors(['Sign-in failed. Check your details and try again.']);
      }
    } catch (error) {
      console.error('Login error:', error);
      setErrors(["Couldn't reach SavePoint. Check your connection and try again."]);
    } finally {
      setLoading(false);
    }
  };

  return (
    <Modal open={isOpen} onClose={handleClose} labelledBy="login-title" className="max-w-md">
      <div className="p-6 sm:p-8">
        <BrandMark size={32} />
        <h2 id="login-title" className="mt-5 text-2xl font-bold">Continue where you left off</h2>
        <p className="mt-1.5 text-sm text-base-content/65">Sign in to your SavePoint account.</p>

        <form onSubmit={handleSubmit} className="mt-7 space-y-5" noValidate={false}>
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
            <label htmlFor="login-password" className="mb-1.5 block text-sm font-medium">
              Password
            </label>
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
                Signing in…
              </>
            ) : (
              'Sign in'
            )}
          </button>
        </form>

        {onSwitchToRegister && (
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
