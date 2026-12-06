import { useEffect, useState } from 'react';
import { GameCardDto, PagedResult } from '../interfaces/types';

export const GRID = 'grid grid-cols-2 gap-x-4 gap-y-8 sm:grid-cols-3 md:grid-cols-4 xl:grid-cols-5 2xl:grid-cols-6';

/** Real popular covers, blurred, behind a centred panel. Uses a public endpoint, so it works signed out. */
const BlurredCoversBackdrop: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [covers, setCovers] = useState<GameCardDto[]>([]);

  useEffect(() => {
    fetch('/api/game/popular/1?pageNumber=1&pageSize=18')
      .then((r) => (r.ok ? r.json() : null))
      .then((data: PagedResult<GameCardDto> | null) => data && setCovers(data.items))
      .catch(() => undefined);
  }, []);

  return (
    <div className="relative mt-8 min-h-[560px] overflow-hidden">
      <div aria-hidden="true" className={`${GRID} pointer-events-none select-none opacity-45 blur-[5px] [mask-image:linear-gradient(to_bottom,black_55%,transparent)]`}>
        {(covers.length > 0 ? covers : Array.from({ length: 18 }, () => null)).map((game, i) => (
          <div key={game?.id ?? i}>
            <div className="aspect-[3/4] overflow-hidden rounded-[3px] bg-base-300">
              {game?.coverUrl && <img src={game.coverUrl} alt="" className="h-full w-full object-cover" />}
            </div>
            <div className="mt-2.5 h-3 w-3/4 rounded-[2px] bg-base-300" />
            <div className="mt-1.5 h-2.5 w-1/3 rounded-[2px] bg-base-300" />
          </div>
        ))}
      </div>

      <div className="absolute inset-x-0 top-24 flex justify-center px-4">
        <div className="w-full max-w-md rounded-box border border-base-300 bg-base-100 p-6 shadow-xl">{children}</div>
      </div>
    </div>
  );
};

export default BlurredCoversBackdrop;
