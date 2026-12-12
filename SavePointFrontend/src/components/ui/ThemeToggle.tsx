import React, { useState } from 'react';
import { Moon, Sun } from 'lucide-react';

type Theme = 'light' | 'dark';

const currentTheme = (): Theme =>
  document.documentElement.getAttribute('data-theme') === 'savepoint-light' ? 'light' : 'dark';

/** Switches between the light and dark theme and remembers the choice. */
const ThemeToggle: React.FC<{ className?: string }> = ({ className = '' }) => {
  const [theme, setTheme] = useState<Theme>(currentTheme);

  const toggle = () => {
    const next: Theme = theme === 'dark' ? 'light' : 'dark';
    document.documentElement.setAttribute('data-theme', `savepoint-${next}`);
    document.querySelector('meta[name="theme-color"]')?.setAttribute('content', next === 'dark' ? '#1e2024' : '#eef0f2');
    try {
      localStorage.setItem('sp-theme', next);
    } catch {
      /* storage unavailable: the choice lasts for this visit */
    }
    setTheme(next);
  };

  return (
    <button
      type="button"
      onClick={toggle}
      className={`btn btn-ghost btn-sm btn-square ${className}`}
      aria-label={theme === 'dark' ? 'Switch to light theme' : 'Switch to dark theme'}
      title={theme === 'dark' ? 'Light theme' : 'Dark theme'}
    >
      {theme === 'dark' ? <Sun size={17} /> : <Moon size={17} />}
    </button>
  );
};

export default ThemeToggle;
