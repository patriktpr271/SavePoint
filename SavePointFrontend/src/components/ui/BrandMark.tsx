import React from 'react';

/** SavePoint's mark: a checkpoint flag, drawn in the current text colour. */
const BrandMark: React.FC<{ size?: number; className?: string }> = ({ size = 22, className = '' }) => (
  <svg width={size} height={size} viewBox="0 0 24 24" aria-hidden="true" className={className} fill="currentColor">
    <rect x="4" y="2" width="2.25" height="20" rx="1" />
    <path d="M7.5 3.25h11.2c.7 0 1.05.85.55 1.35L16.4 7.5l2.85 2.9c.5.5.15 1.35-.55 1.35H7.5z" />
    <rect x="2" y="20.5" width="7" height="1.75" rx=".85" />
  </svg>
);

export default BrandMark;
