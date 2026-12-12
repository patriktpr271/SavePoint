import React, { useState, useEffect } from 'react';
import { useParams, useNavigate, Link } from 'react-router-dom';
import { useAuth } from '../contexts/AuthContext';
import { useConfirm } from '../contexts/ConfirmContext';
import { UserListDto, GameCardDto, AddGameToListDto, VoteOnListDto } from '../interfaces/types';
import GameCard from '../components/GameCard';
import Modal from '../components/ui/Modal';
import ListFormModal, { type ListFormValues } from '../components/ListFormModal';
import { readErrorMessage } from '../lib/apiError';
import ReportListDialog from '../components/ReportListDialog';
import { coverSrc, handleCoverError, releaseYear } from '../lib/games';
import IgdbResults from '../components/IgdbResults';
import { useIgdbFallback } from '../hooks/useIgdbFallback';
import { 
  ArrowLeft,
  Edit,
  Trash2,
  Lock,
  Unlock,
  ThumbsUp,
  ThumbsDown,
  Plus,
  Search,
  Star,
  CheckCircle,
  List as ListIcon,
  Flag,
} from 'lucide-react';

const ListDetailPage: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const { user } = useAuth();
  const confirmDialog = useConfirm();
  const navigate = useNavigate();
  const [list, setList] = useState<UserListDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [showAddGameModal, setShowAddGameModal] = useState(false);
  const [gameSearchQuery, setGameSearchQuery] = useState('');
  const [searchResults, setSearchResults] = useState<GameCardDto[]>([]);
  const [searchLoading, setSearchLoading] = useState(false);
  // Local matches for the current term; null while unknown. Drives the IGDB fallback.
  const [searchTotal, setSearchTotal] = useState<number | null>(null);
  // This box searches on every keystroke; IGDB gets the term once typing pauses.
  const [igdbTerm, setIgdbTerm] = useState('');
  const [editValues, setEditValues] = useState<ListFormValues | null>(null);
  const [editError, setEditError] = useState<string | null>(null);
  const [showReport, setShowReport] = useState(false);
  const [reportNotice, setReportNotice] = useState<string | null>(null);

  useEffect(() => {
    if (id) {
      fetchListDetail();
    }
  }, [id]);

  const fetchListDetail = async () => {
    try {
      setLoading(true);
      const response = await fetch(`/api/List/${id}?includeGames=true`, {
        credentials: 'include',
      });

      if (response.ok) {
        const data = await response.json();
        setList(data);
      } else if (response.status === 404) {
        setError('List not found');
      } else if (response.status === 403) {
        setError('You do not have permission to view this list');
      } else {
        setError('Failed to fetch list');
      }
    } catch (error) {
      console.error('Error fetching list:', error);
      setError('Failed to fetch list');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    const t = setTimeout(() => setIgdbTerm(gameSearchQuery), 350);
    return () => clearTimeout(t);
  }, [gameSearchQuery]);

  const igdb = useIgdbFallback(
    igdbTerm,
    igdbTerm === gameSearchQuery && !searchLoading ? searchTotal : null,
    showAddGameModal,
  );

  const searchGames = async (query: string) => {
    setSearchTotal(null);
    if (!query.trim()) {
      setSearchResults([]);
      return;
    }

    try {
      setSearchLoading(true);
      const response = await fetch(`/api/Game?search=${encodeURIComponent(query)}&pageSize=10`, {
        credentials: 'include',
      });

      if (response.ok) {
        const data = await response.json();
        setSearchResults(data.items || []);
        setSearchTotal(data.totalCount ?? (data.items || []).length);
      }
    } catch (error) {
      console.error('Error searching games:', error);
    } finally {
      setSearchLoading(false);
    }
  };

  const addGameToList = async (gameId: string) => {
    if (!list || !user) return;

    try {
      const addGameData: AddGameToListDto = { gameId };
      const response = await fetch(`/api/List/${list.id}/games`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
        },
        credentials: 'include',
        body: JSON.stringify(addGameData),
      });

      if (response.ok) {
        setShowAddGameModal(false);
        setGameSearchQuery('');
        setSearchResults([]);
        fetchListDetail();
      } else {
        setError('Failed to add game to list');
      }
    } catch (error) {
      console.error('Error adding game to list:', error);
      setError('Failed to add game to list');
    }
  };

  const removeGameFromList = async (gameId: string) => {
    if (!list || !user) return;

    if (!(await confirmDialog({ title: 'Remove this game?', body: 'It will no longer be in this list. You can add it again any time.', confirmLabel: 'Remove' }))) return;

    try {
      const response = await fetch(`/api/List/${list.id}/games/${gameId}`, {
        method: 'DELETE',
        credentials: 'include',
      });

      if (response.ok) {
        fetchListDetail();
      } else {
        setError('Failed to remove game from list');
      }
    } catch (error) {
      console.error('Error removing game from list:', error);
      setError('Failed to remove game from list');
    }
  };

  const voteOnList = async (isUpvote: boolean) => {
    if (!list || !user) return;

    try {
      const voteData: VoteOnListDto = { isUpvote };
      const response = await fetch(`/api/List/${list.id}/vote`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
        },
        credentials: 'include',
        body: JSON.stringify(voteData),
      });

      if (response.ok) {
        fetchListDetail();
      } else {
        setError('Failed to vote on list');
      }
    } catch (error) {
      console.error('Error voting on list:', error);
      setError('Failed to vote on list');
    }
  };

  const removeVote = async () => {
    if (!list || !user) return;

    try {
      const response = await fetch(`/api/List/${list.id}/vote`, {
        method: 'DELETE',
        credentials: 'include',
      });

      if (response.ok) {
        fetchListDetail();
      } else {
        setError('Failed to remove vote');
      }
    } catch (error) {
      console.error('Error removing vote:', error);
      setError('Failed to remove vote');
    }
  };

  const deleteList = async () => {
    if (!list || !user) return;

    if (!(await confirmDialog({ title: 'Delete this list?', body: "The list and its votes are deleted for everyone. This can't be undone.", confirmLabel: 'Delete list', danger: true }))) {
      return;
    }

    try {
      const response = await fetch(`/api/List/${list.id}`, {
        method: 'DELETE',
        credentials: 'include',
      });

      if (response.ok) {
        navigate('/lists');
      } else {
        setError('Failed to delete list');
      }
    } catch (error) {
      console.error('Error deleting list:', error);
      setError('Failed to delete list');
    }
  };

  const getListTypeIcon = (list: UserListDto) => {
    if (list.defaultListType === 'WantToPlay') {
      return <Star className="text-secondary" size={24} />;
    } else if (list.defaultListType === 'Finished') {
      return <CheckCircle className="text-accent" size={24} />;
    }
    return <ListIcon className="text-accent" size={24} />;
  };

  const formatDate = (dateString: string) => {
    return new Date(dateString).toLocaleDateString('en-US', {
      year: 'numeric',
      month: 'long',
      day: 'numeric',
    });
  };

  const saveEdit = async () => {
    if (!list || !editValues) return;
    try {
      const response = await fetch(`/api/List/${list.id}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        credentials: 'include',
        body: JSON.stringify({
          name: editValues.name,
          description: editValues.description || '',
          isPublic: editValues.isPublic,
        }),
      });
      if (response.ok) {
        setEditValues(null);
        setEditError(null);
        fetchListDetail();
      } else {
        setEditError(await readErrorMessage(response, 'Failed to update list'));
      }
    } catch (err) {
      console.error('Error updating list:', err);
      setEditError('Failed to update list');
    }
  };

  const closeAddGame = () => {
    setShowAddGameModal(false);
    setGameSearchQuery('');
    setSearchResults([]);
  };

  const isOwner = user && list && list.userId === user.id;
  const canDelete = isOwner && !list?.isDefault;

  if (loading) {
    return (
      <div className="flex min-h-[60vh] w-full items-center justify-center px-4">
        <span className="loading loading-spinner loading-lg" aria-label="Loading list" />
      </div>
    );
  }

  if (error || !list) {
    return (
      <div className="mx-auto flex max-w-xl flex-col items-start gap-3 px-6 py-24">
        <h1 className="text-3xl font-bold">This list couldn't be opened</h1>
        <p className="text-base-content/70">
          {error ? `${error}.` : "It doesn't exist, or it's private."} Go back to your lists and try again.
        </p>
        <Link to="/lists" className="btn btn-primary mt-2">
          <ArrowLeft size={16} aria-hidden="true" /> Back to lists
        </Link>
      </div>
    );
  }

  const games = list.games ?? [];

  return (
    <div className="mx-auto max-w-[1440px] px-4 py-8 sm:px-6 sm:py-10 lg:px-8">
      <Link to="/lists" className="inline-flex items-center gap-1.5 text-sm text-muted hover:text-base-content">
        <ArrowLeft size={16} aria-hidden="true" /> Lists
      </Link>

      {/* Header */}
      <header className="mt-5 flex flex-col gap-6 border-b border-base-300 pb-8 md:flex-row md:items-end md:justify-between">
        <div className="min-w-0 max-w-3xl">
          <div className="flex items-center gap-3">
            {getListTypeIcon(list)}
            <h1 className="text-3xl font-bold sm:text-4xl">{list.name}</h1>
          </div>
          {list.description && <p className="mt-3 max-w-[65ch] text-base-content/75">{list.description}</p>}
          <p className="mt-4 flex flex-wrap items-center gap-x-4 gap-y-1 text-sm text-muted">
            <span className="flex items-center gap-1.5">
              {list.isPublic ? <Unlock size={14} aria-hidden="true" /> : <Lock size={14} aria-hidden="true" />}
              {list.isDefault ? 'Built-in list · ' : ''}{list.isPublic ? 'Public' : 'Private'}
            </span>
            {list.userName && <span>By {list.userName}</span>}
            <span>{games.length} {games.length === 1 ? 'game' : 'games'}</span>
            <span>Created {formatDate(list.createdAt)}</span>
          </p>
        </div>

        <div className="flex shrink-0 flex-wrap items-center gap-2">
          {user && !isOwner ? (
            <>
              <button
                type="button"
                aria-pressed={list.currentUserVote === true}
                aria-label="Upvote this list"
                className={`btn btn-sm gap-1.5 ${list.currentUserVote === true ? 'btn-primary' : 'border-base-300 bg-base-100'}`}
                onClick={() => (list.currentUserVote === true ? removeVote() : voteOnList(true))}
              >
                <ThumbsUp size={15} aria-hidden="true" /> {list.upvoteCount}
              </button>
              <button
                type="button"
                aria-pressed={list.currentUserVote === false}
                aria-label="Downvote this list"
                className={`btn btn-sm gap-1.5 ${list.currentUserVote === false ? 'btn-error' : 'border-base-300 bg-base-100'}`}
                onClick={() => (list.currentUserVote === false ? removeVote() : voteOnList(false))}
              >
                <ThumbsDown size={15} aria-hidden="true" /> {list.downvoteCount}
              </button>
              {list.isPublic && (
                list.currentUserHasReported ? (
                  <button type="button" className="btn btn-sm btn-ghost gap-1.5" disabled>
                    <Flag size={15} aria-hidden="true" /> Reported
                  </button>
                ) : (
                  <button type="button" className="btn btn-sm btn-ghost gap-1.5" onClick={() => setShowReport(true)}>
                    <Flag size={15} aria-hidden="true" /> Report
                  </button>
                )
              )}
            </>
          ) : !isOwner ? (
            <span className="flex items-center gap-3 text-sm text-muted">
              <span className="flex items-center gap-1"><ThumbsUp size={14} aria-hidden="true" /> {list.upvoteCount}<span className="sr-only">upvotes</span></span>
              <span className="flex items-center gap-1"><ThumbsDown size={14} aria-hidden="true" /> {list.downvoteCount}<span className="sr-only">downvotes</span></span>
            </span>
          ) : null}

          {isOwner && (
            <>
              {/* Built-in lists can be edited too (description and visibility), but not deleted. */}
              <button
                type="button"
                className="btn btn-sm btn-ghost"
                onClick={() => setEditValues({ name: list.name, description: list.description, isPublic: list.isPublic })}
              >
                <Edit size={15} aria-hidden="true" /> Edit
              </button>
              {canDelete && (
                <button type="button" className="btn btn-sm btn-ghost text-error" onClick={deleteList}>
                  <Trash2 size={15} aria-hidden="true" /> Delete
                </button>
              )}
              <button type="button" className="btn btn-sm btn-primary" onClick={() => setShowAddGameModal(true)}>
                <Plus size={15} aria-hidden="true" /> Add game
              </button>
            </>
          )}
        </div>
      </header>

      {reportNotice && (
        <p role="status" className="mt-4 text-sm text-muted">{reportNotice}</p>
      )}

      {/* Games */}
      <section aria-label="Games in this list" className="mt-8">
        {(list.hiddenAdultCount ?? 0) > 0 && (
          <p className="mb-6 text-sm text-muted" data-testid="hidden-adult-games">
            {list.hiddenAdultCount} adult {list.hiddenAdultCount === 1 ? 'game is' : 'games are'} hidden.{' '}
            {user ? (
              <Link to="/profile#adult-content" className="link">Turn on adult games</Link>
            ) : (
              'Sign in and turn on adult games to see them.'
            )}
          </p>
        )}
        {games.length > 0 ? (
          <ul className="grid grid-cols-2 gap-x-4 gap-y-8 sm:grid-cols-3 md:grid-cols-4 xl:grid-cols-5 2xl:grid-cols-6">
            {games.map((game) => (
              <li key={game.id} className="group/item relative">
                <GameCard game={game} />
                {isOwner && (
                  <button
                    type="button"
                    className="btn btn-square btn-xs absolute left-1.5 top-1.5 border-0 bg-base-200/90 text-base-content opacity-100 hover:bg-error hover:text-error-content sm:opacity-0 sm:focus-visible:opacity-100 sm:group-hover/item:opacity-100"
                    aria-label={`Remove ${game.name} from this list`}
                    onClick={() => removeGameFromList(game.id)}
                  >
                    <Trash2 size={12} />
                  </button>
                )}
              </li>
            ))}
          </ul>
        ) : (
          <div className="flex flex-col items-start gap-3 border-l-2 border-base-300 py-2 pl-5">
            <p className="text-xl font-bold [font-stretch:75%]">Nothing saved here yet</p>
            <p className="text-sm text-muted">
              {isOwner ? 'Search for a game and add it to start this list.' : 'The owner hasn’t added any games yet.'}
            </p>
            {isOwner && (
              <button type="button" className="btn btn-primary btn-sm" onClick={() => setShowAddGameModal(true)}>
                <Plus size={16} aria-hidden="true" /> Add a game
              </button>
            )}
          </div>
        )}
      </section>

      {/* Add game */}
      <Modal open={showAddGameModal} onClose={closeAddGame} labelledBy="add-game-title" className="max-w-xl">
        <div className="p-6 sm:p-8">
          <h2 id="add-game-title" className="text-xl font-bold">Add a game to {list.name}</h2>

          <label className="input mt-5 w-full">
            <Search size={16} className="text-subtle" aria-hidden="true" />
            <span className="sr-only">Search games</span>
            <input
              data-autofocus
              type="search"
              placeholder="Search by name"
              value={gameSearchQuery}
              onChange={(e) => {
                setGameSearchQuery(e.target.value);
                searchGames(e.target.value);
              }}
            />
          </label>

          <div className="mt-4 max-h-96 min-h-32 overflow-y-auto" aria-live="polite">
            {searchLoading ? (
              <div className="flex justify-center py-8">
                <span className="loading loading-spinner loading-sm text-subtle" aria-label="Searching" />
              </div>
            ) : searchResults.length > 0 ? (
              <ul className="divide-y divide-base-300">
                {searchResults.map((game) => {
                  const already = games.some((g) => g.id === game.id);
                  return (
                    <li key={game.id} className="flex items-center gap-3 py-2.5">
                      <img
                        src={coverSrc(game.coverUrl)}
                        alt=""
                        onError={handleCoverError}
                        className="h-16 w-12 shrink-0 rounded-[6px] bg-base-300 object-cover"
                      />
                      <div className="min-w-0 flex-1">
                        <p className="truncate font-medium">{game.name}</p>
                        <p className="text-sm text-muted">{releaseYear(game.releaseDate)}</p>
                      </div>
                      <button
                        type="button"
                        className={`btn btn-sm ${already ? 'btn-ghost' : 'btn-primary'}`}
                        disabled={already}
                        onClick={() => addGameToList(game.id)}
                        aria-label={already ? `${game.name} is already in this list` : `Add ${game.name}`}
                      >
                        {already ? 'Added' : 'Add'}
                      </button>
                    </li>
                  );
                })}
              </ul>
            ) : gameSearchQuery ? (
              igdb.games.length > 0 ? null : (
                <p className="py-8 text-center text-sm text-muted">No games match “{gameSearchQuery}”.</p>
              )
            ) : (
              <p className="py-8 text-center text-sm text-muted">Start typing a game's name.</p>
            )}
            {gameSearchQuery && !searchLoading && (
              <IgdbResults
                games={igdb.games}
                loading={igdb.loading}
                className={searchResults.length > 0 ? 'mt-6' : 'mt-2'}
                onPicked={(game) => addGameToList(game.id)}
              />
            )}
          </div>

          <div className="mt-6 flex justify-end">
            <button type="button" className="btn btn-ghost" onClick={closeAddGame}>
              Done
            </button>
          </div>
        </div>
      </Modal>

      {editValues && (
        <ListFormModal
          open
          mode="edit"
          values={editValues}
          onChange={setEditValues}
          onSubmit={saveEdit}
          error={editError}
          nameLocked={list.isDefault}
          onClose={() => {
            setEditValues(null);
            setEditError(null);
          }}
        />
      )}

      <ReportListDialog
        listId={list.id}
        open={showReport}
        onClose={() => setShowReport(false)}
        onReported={() => {
          setShowReport(false);
          setReportNotice('Thanks, an admin will take a look.');
          fetchListDetail();
        }}
      />
    </div>
  );
};

export default ListDetailPage;
