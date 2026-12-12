import { describe, it, expect } from 'vitest';
import { PsnLibraryCard, PsnStatus, availableSorts, cardDetail, recentlyPlayed, sortPsnCards } from './psnApi';

const card = (over: Partial<PsnLibraryCard>): PsnLibraryCard => ({
  gameId: null,
  game: null,
  name: 'Game',
  iconUrl: null,
  platforms: ['PS5'],
  trophyProgress: null,
  platinum: false,
  playtimeMinutes: null,
  lastPlayedAt: null,
  ...over,
});

const status = (over: Partial<PsnStatus>): PsnStatus => ({
  linked: true,
  onlineId: 'player',
  avatarUrl: null,
  trophies: null,
  trophiesVisible: true,
  historyVisible: true,
  lastImportAt: null,
  importAvailable: true,
  games: 0,
  inCatalogue: 0,
  ...over,
});

describe('sortPsnCards', () => {
  it('by trophies puts games without trophy progress last', () => {
    const cards = [
      card({ name: 'None', trophyProgress: null }),
      card({ name: 'Low', trophyProgress: 10 }),
      card({ name: 'Zero', trophyProgress: 0 }),
      card({ name: 'High', trophyProgress: 90 }),
    ];
    expect(sortPsnCards(cards, 'trophies').map((c) => c.name)).toEqual(['High', 'Low', 'Zero', 'None']);
  });

  it('by name ignores case', () => {
    const cards = [card({ name: 'bloodborne' }), card({ name: 'Astro Bot' }), card({ name: 'Celeste' })];
    expect(sortPsnCards(cards, 'name').map((c) => c.name)).toEqual(['Astro Bot', 'bloodborne', 'Celeste']);
  });

  it('does not change the list it was given', () => {
    const cards = [card({ name: 'b' }), card({ name: 'a' })];
    sortPsnCards(cards, 'name');
    expect(cards.map((c) => c.name)).toEqual(['b', 'a']);
  });
});

describe('availableSorts', () => {
  it('offers every sort when both halves are visible', () => {
    expect(availableSorts(status({}))).toEqual(['recent', 'playtime', 'trophies', 'name']);
  });

  it('hides playtime when game history is hidden', () => {
    expect(availableSorts(status({ historyVisible: false }))).toEqual(['recent', 'trophies', 'name']);
  });

  it('hides trophies when trophies are hidden', () => {
    expect(availableSorts(status({ trophiesVisible: false }))).toEqual(['recent', 'playtime', 'name']);
  });
});

describe('cardDetail', () => {
  it('joins playtime, trophy progress and Platinum', () => {
    expect(cardDetail(card({ playtimeMinutes: 41 * 60, trophyProgress: 72, platinum: true }))).toBe(
      '41 h played · 72% trophies · Platinum',
    );
  });

  it('omits the parts it does not know', () => {
    expect(cardDetail(card({ trophyProgress: 15 }))).toBe('15% trophies');
    expect(cardDetail(card({ playtimeMinutes: 90 }))).toBe('1.5 h played');
    expect(cardDetail(card({}))).toBe('');
  });
});

describe('sortPsnCards recent', () => {
  it('orders by lastPlayedAt (including trophy-derived dates) descending, undated last', () => {
    const cards = [
      card({ name: 'None' }),
      card({ name: 'Old', lastPlayedAt: '2024-01-01T00:00:00Z' }),
      card({ name: 'New', lastPlayedAt: '2025-06-01T00:00:00Z' }),
      card({ name: 'Mid', lastPlayedAt: '2024-09-01T00:00:00Z' }),
    ];
    expect(sortPsnCards(cards, 'recent').map((c) => c.name)).toEqual(['New', 'Mid', 'Old', 'None']);
  });
});

describe('recentlyPlayed', () => {
  it('keeps PS4/PS5 cards and cards with playtime, newest first, up to the limit', () => {
    const cards = [
      card({ name: 'Vita trophies', platforms: ['PSVITA'], lastPlayedAt: '2026-05-01T00:00:00Z' }),
      card({ name: 'PS3 trophies', platforms: ['PS3'], lastPlayedAt: '2026-04-01T00:00:00Z' }),
      card({ name: 'PS5 old', platforms: ['PS5'], lastPlayedAt: '2026-01-01T00:00:00Z' }),
      card({ name: 'PS4 new', platforms: ['PS4'], lastPlayedAt: '2026-03-01T00:00:00Z', playtimeMinutes: 60 }),
      card({ name: 'Never played', platforms: ['PS5'] }),
      card({ name: 'PS5 older', platforms: ['PS5'], lastPlayedAt: '2025-01-01T00:00:00Z' }),
    ];

    expect(recentlyPlayed(cards, 2).map((c) => c.name)).toEqual(['PS4 new', 'PS5 old']);
  });
});
