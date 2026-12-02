import type { SyntheticEvent } from 'react';

export const PLACEHOLDER_COVER = '/placeholder-game.svg';

/**
 * Cover image URL to render. IGDB URLs carry a size token in the path; older imports stored the
 * 90x90 "t_thumb" one, so any IGDB URL is upgraded to the full-size cover here as a safety net
 * (the backend import and a data migration do the same at the source).
 */
export const coverSrc = (url?: string | null): string => {
  if (!url) return PLACEHOLDER_COVER;
  if (!url.includes('images.igdb.com')) return url;
  const sized = url.replace(/\/t_[a-z0-9_]+\//i, '/t_cover_big_2x/');
  return sized.startsWith('//') ? `https:${sized}` : sized;
};

export const handleCoverError = (e: SyntheticEvent<HTMLImageElement>) => {
  const img = e.currentTarget;
  if (!img.src.endsWith(PLACEHOLDER_COVER)) {
    img.src = PLACEHOLDER_COVER;
  }
};

/**
 * Score colour, using the review-score bands players know from review sites:
 * green 8+, yellow 6.5+, orange 5+, red below. Unrated games stay neutral.
 */
export const ratingTone = (rating?: number | null): string => {
  if (!rating) return 'bg-base-300 text-base-content/70';
  if (rating >= 8) return 'bg-score-great text-score-ink';
  if (rating >= 6.5) return 'bg-score-good text-score-ink';
  if (rating >= 5) return 'bg-score-mixed text-score-ink';
  return 'bg-score-poor text-score-ink';
};

/** Text-only version of the bands, for large numerals on a plain background. */
export const ratingText = (rating?: number | null): string => {
  if (!rating) return 'text-subtle';
  if (rating >= 8) return 'text-score-great-text';
  if (rating >= 6.5) return 'text-score-good-text';
  if (rating >= 5) return 'text-score-mixed-text';
  return 'text-score-poor-text';
};

export const formatRating = (rating?: number | null): string =>
  rating ? rating.toFixed(1) : 'N/A';

export const releaseYear = (date?: string | null): string => {
  if (!date) return 'TBA';
  const d = new Date(date);
  const year = d.getFullYear();
  // The backend stores "no release date" as DateTime.MinValue (year 1).
  return Number.isNaN(year) || year < 1950 ? 'TBA' : String(year);
};

export const formatLongDate = (date?: string | null): string => {
  if (!date) return 'To be announced';
  const d = new Date(date);
  if (Number.isNaN(d.getTime()) || d.getFullYear() < 1950) return 'To be announced';
  return d.toLocaleDateString('en-US', { year: 'numeric', month: 'long', day: 'numeric' });
};
