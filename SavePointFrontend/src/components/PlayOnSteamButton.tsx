import React from 'react';
import { Play } from 'lucide-react';

interface Props {
  appId: number;
  gameName: string;
}

/**
 * Starts the game in the Steam client on this computer (steam:// link). The browser asks once whether
 * to open Steam; if the game isn't installed, Steam offers to install it. Does nothing useful on
 * devices without Steam, which a page can't detect, so the title says what it needs.
 */
const PlayOnSteamButton: React.FC<Props> = ({ appId, gameName }) => (
  <a
    href={`steam://rungameid/${appId}`}
    className="btn btn-primary btn-sm h-9"
    title="Opens the Steam app on this computer"
    aria-label={`Play ${gameName} on Steam`}
  >
    <Play size={16} fill="currentColor" aria-hidden="true" />
    Play on Steam
  </a>
);

export default PlayOnSteamButton;
