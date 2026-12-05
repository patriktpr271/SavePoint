import React from 'react';
import { Play } from 'lucide-react';

interface Props {
  appId: number;
  gameName: string;
  /** Smaller button for game grids. */
  compact?: boolean;
}

/**
 * Starts the game in the Steam client on this computer (steam:// link). The browser asks once whether
 * to open Steam; if the game isn't installed, Steam offers to install it. Does nothing useful on
 * devices without Steam, which a page can't detect, so the title says what it needs.
 */
const PlayOnSteamButton: React.FC<Props> = ({ appId, gameName, compact = false }) => (
  <a
    href={`steam://rungameid/${appId}`}
    className={compact ? 'btn btn-primary btn-xs mt-2 w-full' : 'btn btn-primary btn-sm h-9'}
    title="Opens the Steam app on this computer"
    aria-label={`Play ${gameName} on Steam`}
  >
    <Play size={compact ? 12 : 16} aria-hidden="true" />
    {compact ? 'Play' : 'Play on Steam'}
  </a>
);

export default PlayOnSteamButton;
