import React, { useState, useEffect } from 'react';
import { Link, useParams, useNavigate } from 'react-router-dom';
import { useAuth } from '../contexts/AuthContext';
import { useConfirm } from '../contexts/ConfirmContext';
import ListFormModal from '../components/ListFormModal';
import { readErrorMessage } from '../lib/apiError';
import { UserListDto, PagedResult, GameCardDto, CreateUserListDto, UpdateUserListDto, VoteOnListDto } from '../interfaces/types';
import { 
  Search, 
  Filter, 
  Plus, 
  Edit, 
  Trash2, 
  Lock, 
  Unlock, 
  ThumbsUp, 
  ThumbsDown, 
  Star,
  CheckCircle,
  List as ListIcon
} from 'lucide-react';

const UserListsPage: React.FC = () => {
  const { user } = useAuth();
  const confirmDialog = useConfirm();
  const navigate = useNavigate();
  const [lists, setLists] = useState<UserListDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [searchTerm, setSearchTerm] = useState('');
  const [sortBy, setSortBy] = useState('name');
  const [showOnlyPublic, setShowOnlyPublic] = useState(false);
  const [pageNumber, setPageNumber] = useState(1);
  const [pageSize] = useState(12);
  const [totalPages, setTotalPages] = useState(0);
  const [showCreateModal, setShowCreateModal] = useState(false);
  const [editingList, setEditingList] = useState<UserListDto | null>(null);
  const [newList, setNewList] = useState<CreateUserListDto>({
    name: '',
    description: '',
    isPublic: false
  });

  useEffect(() => {
    if (showOnlyPublic) {
      fetchPublicLists();
    } else if (user) {
      fetchMyLists();
    }
  }, [user, searchTerm, sortBy, pageNumber, showOnlyPublic]);

  const fetchMyLists = async () => {
    try {
      setLoading(true);
      const response = await fetch('/api/List/my', {
        credentials: 'include',
      });

      if (response.ok) {
        const data = await response.json();
        setLists(data);
        setTotalPages(1);
      } else {
        setError('Failed to fetch your lists');
      }
    } catch (error) {
      console.error('Error fetching user lists:', error);
      setError('Failed to fetch your lists');
    } finally {
      setLoading(false);
    }
  };

  const fetchPublicLists = async () => {
    try {
      setLoading(true);
      const params = new URLSearchParams({
        pageNumber: pageNumber.toString(),
        pageSize: pageSize.toString(),
        ...(searchTerm && { search: searchTerm }),
        ...(sortBy && { sortBy })
      });

      const response = await fetch(`/api/List/public?${params}`, {
        credentials: 'include',
      });

      if (response.ok) {
        const data: PagedResult<UserListDto> = await response.json();
        setLists(data.items);
        setTotalPages(data.totalPages);
      } else {
        setError('Failed to fetch public lists');
      }
    } catch (error) {
      console.error('Error fetching public lists:', error);
      setError('Failed to fetch public lists');
    } finally {
      setLoading(false);
    }
  };

  const createList = async () => {
    try {
      const response = await fetch('/api/List', {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
        },
        credentials: 'include',
        body: JSON.stringify(newList),
      });

      if (response.ok) {
        setShowCreateModal(false);
        setFormError(null);
        setNewList({ name: '', description: '', isPublic: false });
        if (!showOnlyPublic) {
          fetchMyLists();
        }
      } else {
        setFormError(await readErrorMessage(response, 'Failed to create list'));
      }
    } catch (error) {
      console.error('Error creating list:', error);
      setFormError('Failed to create list');
    }
  };

  const updateList = async (listId: string, updateData: UpdateUserListDto) => {
    try {
      const response = await fetch(`/api/List/${listId}`, {
        method: 'PUT',
        headers: {
          'Content-Type': 'application/json',
        },
        credentials: 'include',
        body: JSON.stringify(updateData),
      });

      if (response.ok) {
        setEditingList(null);
        setFormError(null);
        if (showOnlyPublic) {
          fetchPublicLists();
        } else {
          fetchMyLists();
        }
      } else {
        setFormError(await readErrorMessage(response, 'Failed to update list'));
      }
    } catch (error) {
      console.error('Error updating list:', error);
      setFormError('Failed to update list');
    }
  };

  const deleteList = async (listId: string) => {
    if (!(await confirmDialog({ title: 'Delete this list?', body: "The list and its votes are deleted for everyone. This can't be undone.", confirmLabel: 'Delete list', danger: true }))) {
      return;
    }

    try {
      const response = await fetch(`/api/List/${listId}`, {
        method: 'DELETE',
        credentials: 'include',
      });

      if (response.ok) {
        if (showOnlyPublic) {
          fetchPublicLists();
        } else {
          fetchMyLists();
        }
      } else {
        setError('Failed to delete list');
      }
    } catch (error) {
      console.error('Error deleting list:', error);
      setError('Failed to delete list');
    }
  };

  const voteOnList = async (listId: string, isUpvote: boolean) => {
    try {
      const voteData: VoteOnListDto = { isUpvote };
      const response = await fetch(`/api/List/${listId}/vote`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
        },
        credentials: 'include',
        body: JSON.stringify(voteData),
      });

      if (response.ok) {
        if (showOnlyPublic) {
          fetchPublicLists();
        } else {
          fetchMyLists();
        }
      } else {
        setError('Failed to vote on list');
      }
    } catch (error) {
      console.error('Error voting on list:', error);
      setError('Failed to vote on list');
    }
  };

  const removeVote = async (listId: string) => {
    try {
      const response = await fetch(`/api/List/${listId}/vote`, {
        method: 'DELETE',
        credentials: 'include',
      });

      if (response.ok) {
        if (showOnlyPublic) {
          fetchPublicLists();
        } else {
          fetchMyLists();
        }
      } else {
        setError('Failed to remove vote');
      }
    } catch (error) {
      console.error('Error removing vote:', error);
      setError('Failed to remove vote');
    }
  };

  const getDefaultList = async (defaultListType: string) => {
    try {
      const response = await fetch(`/api/List/default/${defaultListType}`, {
        credentials: 'include',
      });

      if (response.ok) {
        const data = await response.json();
        return data;
      }
    } catch (error) {
      console.error('Error fetching default list:', error);
    }
    return null;
  };

  const addToWantToPlay = async (gameId: string) => {
    try {
      const response = await fetch(`/api/List/want-to-play/${gameId}`, {
        method: 'POST',
        credentials: 'include',
      });

      if (response.ok) {
        if (showOnlyPublic) {
          fetchMyLists();
        }
      } else {
        setError('Failed to add game to Want to Play list');
      }
    } catch (error) {
      console.error('Error adding to want to play:', error);
      setError('Failed to add game to Want to Play list');
    }
  };

  const addToFinished = async (gameId: string) => {
    try {
      const response = await fetch(`/api/List/finished/${gameId}`, {
        method: 'POST',
        credentials: 'include',
      });

      if (response.ok) {
        if (!showOnlyPublic) {
          fetchMyLists();
        }
      } else {
        setError('Failed to add game to Finished list');
      }
    } catch (error) {
      console.error('Error adding to finished:', error);
      setError('Failed to add game to Finished list');
    }
  };

  const moveToFinished = async (gameId: string) => {
    try {
      const response = await fetch(`/api/List/move-to-finished/${gameId}`, {
        method: 'POST',
        credentials: 'include',
      });

      if (response.ok) {
        if (!showOnlyPublic) {
          fetchMyLists();
        }
      } else {
        setError('Failed to move game to Finished list');
      }
    } catch (error) {
      console.error('Error moving to finished:', error);
      setError('Failed to move game to Finished list');
    }
  };

  const getListTypeIcon = (list: UserListDto) => {
    if (list.defaultListType === 'WantToPlay') {
      return <Star className="text-secondary" size={20} />;
    } else if (list.defaultListType === 'Finished') {
      return <CheckCircle className="text-accent" size={20} />;
    }
    return <ListIcon className="text-accent" size={20} />;
  };

  const formatDate = (dateString: string) => {
    return new Date(dateString).toLocaleDateString('en-US', {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
    });
  };

  const filteredLists = lists.filter(list =>
    list.name.toLowerCase().includes(searchTerm.toLowerCase()) ||
    (list.description?.toLowerCase().includes(searchTerm.toLowerCase()) ?? false)
  );

  if (!user && !showOnlyPublic) {
    return (
      <div className="w-full min-h-[60vh] flex items-center justify-center px-4">
        <div className="text-center">
          <h1 className="text-2xl font-bold mb-4">Please log in to view your lists</h1>
          <p className="text-base-content/70 mb-4">You need to be logged in to manage your lists.</p>
          <div className="space-x-4">
            <button 
              className="btn btn-primary"
              onClick={() => setShowOnlyPublic(true)}
            >
              Browse Public Lists
            </button>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div className="w-full">
      <div className="mx-auto max-w-[1440px] px-4 py-8 sm:px-6 lg:px-8">
        {/* Header */}
        <div className="mb-8 flex flex-col items-start justify-between gap-5 md:flex-row md:items-end">
          <div>
            <h1 className="text-3xl font-bold sm:text-4xl">
              {showOnlyPublic ? 'Community lists' : 'Your lists'}
            </h1>
            <p className="mt-2 text-base-content/65">
              {showOnlyPublic
                ? 'Lists other players have shared. Vote for the ones you agree with.'
                : 'Your backlog, your finished games, and anything else worth keeping track of.'}
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-3">
            <div role="tablist" aria-label="Which lists" className="tabs tabs-box bg-base-100">
              <button
                type="button"
                role="tab"
                aria-selected={!showOnlyPublic}
                className={`tab ${!showOnlyPublic ? 'tab-active' : ''}`}
                onClick={() => setShowOnlyPublic(false)}
              >
                Yours
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={showOnlyPublic}
                className={`tab ${showOnlyPublic ? 'tab-active' : ''}`}
                onClick={() => setShowOnlyPublic(true)}
              >
                Community
              </button>
            </div>

            {!showOnlyPublic && user && (
              <button type="button" className="btn btn-primary" onClick={() => setShowCreateModal(true)}>
                <Plus size={16} aria-hidden="true" />
                New list
              </button>
            )}
          </div>
        </div>

        {/* Filters */}
        <div className="mb-6 flex flex-col gap-3 sm:flex-row">
          <label className="input w-full sm:max-w-sm">
            <Search size={16} className="text-subtle" aria-hidden="true" />
            <span className="sr-only">Search lists</span>
            <input
              type="search"
              placeholder="Search lists"
              value={searchTerm}
              onChange={(e) => setSearchTerm(e.target.value)}
            />
          </label>

          <label className="sr-only" htmlFor="list-sort">Sort lists</label>
          <select
            id="list-sort"
            className="select w-full sm:w-56"
            value={sortBy}
            onChange={(e) => setSortBy(e.target.value)}
          >
            <option value="name">Name</option>
            <option value="createdAt">Newest first</option>
            <option value="updatedAt">Recently updated</option>
            <option value="gameCount">Most games</option>
            {showOnlyPublic && <option value="upvotes">Most upvoted</option>}
          </select>
        </div>

        {/* Loading State */}
        {loading && (
          <div className="flex justify-center items-center py-12">
            <div className="loading loading-spinner loading-lg"></div>
          </div>
        )}

        {/* Error State */}
        {error && (
          <div className="alert alert-error mb-6">
            <span>{error}</span>
            <button 
              className="btn btn-sm btn-ghost"
              onClick={() => setError(null)}
            >
              Dismiss
            </button>
          </div>
        )}

        {/* Lists Grid */}
        {!loading && filteredLists.length > 0 && (
          <ul className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
            {filteredLists.map((list) => {
              const ownsList = !showOnlyPublic && user && list.userId === user.id && !list.isDefault;
              return (
                <li
                  key={list.id}
                  className="flex flex-col rounded-box border border-base-300 bg-base-100 p-5 transition-colors focus-within:border-primary/60 hover:border-primary/60"
                >
                  <div className="flex items-start justify-between gap-3">
                    <div className="flex min-w-0 items-center gap-2.5">
                      {getListTypeIcon(list)}
                      <h2 className="min-w-0 truncate font-sans text-base font-semibold">
                        <Link to={`/lists/${list.id}`} className="underline-offset-2 hover:underline">
                          {list.name}
                        </Link>
                      </h2>
                    </div>
                    <span
                      className="flex shrink-0 items-center gap-1 text-xs text-muted"
                      title={list.isPublic ? 'Anyone can see this list' : 'Only you can see this list'}
                    >
                      {list.isPublic ? <Unlock size={13} aria-hidden="true" /> : <Lock size={13} aria-hidden="true" />}
                      {list.isDefault ? 'Built-in · ' : ''}{list.isPublic ? 'Public' : 'Private'}
                    </span>
                  </div>

                  {list.description && (
                    <p className="mt-2 line-clamp-2 text-sm text-base-content/65">{list.description}</p>
                  )}

                  <p className="mt-3 text-xs text-muted">
                    {list.itemCount} {list.itemCount === 1 ? 'game' : 'games'}
                    {list.userName && showOnlyPublic && <> by {list.userName}</>}
                    <span aria-hidden="true">, </span>
                    <span className="sr-only">, created </span>
                    {formatDate(list.createdAt)}
                  </p>

                  <div className="mt-auto flex items-center justify-between gap-2 pt-5">
                    <div className="flex items-center gap-1" aria-label="Votes">
                      {showOnlyPublic && user ? (
                        <>
                          <button
                            type="button"
                            aria-pressed={list.currentUserVote === true}
                            aria-label={`Upvote ${list.name}`}
                            className={`btn btn-xs gap-1 ${list.currentUserVote === true ? 'btn-primary' : 'btn-ghost'}`}
                            onClick={() => (list.currentUserVote === true ? removeVote(list.id) : voteOnList(list.id, true))}
                          >
                            <ThumbsUp size={12} aria-hidden="true" /> {list.upvoteCount}
                          </button>
                          <button
                            type="button"
                            aria-pressed={list.currentUserVote === false}
                            aria-label={`Downvote ${list.name}`}
                            className={`btn btn-xs gap-1 ${list.currentUserVote === false ? 'btn-error' : 'btn-ghost'}`}
                            onClick={() => (list.currentUserVote === false ? removeVote(list.id) : voteOnList(list.id, false))}
                          >
                            <ThumbsDown size={12} aria-hidden="true" /> {list.downvoteCount}
                          </button>
                        </>
                      ) : (
                        <span className="flex items-center gap-3 text-xs text-muted">
                          <span className="flex items-center gap-1"><ThumbsUp size={12} aria-hidden="true" /> {list.upvoteCount}<span className="sr-only">upvotes</span></span>
                          <span className="flex items-center gap-1"><ThumbsDown size={12} aria-hidden="true" /> {list.downvoteCount}<span className="sr-only">downvotes</span></span>
                        </span>
                      )}
                    </div>

                    <div className="flex items-center gap-1">
                      {ownsList && (
                        <>
                          <button
                            type="button"
                            className="btn btn-ghost btn-xs btn-square"
                            aria-label={`Edit ${list.name}`}
                            onClick={() => setEditingList(list)}
                          >
                            <Edit size={14} />
                          </button>
                          <button
                            type="button"
                            className="btn btn-ghost btn-xs btn-square text-error"
                            aria-label={`Delete ${list.name}`}
                            onClick={() => deleteList(list.id)}
                          >
                            <Trash2 size={14} />
                          </button>
                        </>
                      )}
                      <Link to={`/lists/${list.id}`} className="btn btn-sm border-base-300 bg-base-200">
                        Open
                      </Link>
                    </div>
                  </div>
                </li>
              );
            })}
          </ul>
        )}

        {/* Empty State */}
        {!loading && filteredLists.length === 0 && (
          <div className="flex flex-col items-start gap-3 border-l-2 border-base-300 py-2 pl-5">
            <p className="text-xl font-bold [font-stretch:75%]">
              {searchTerm
                ? `No lists match “${searchTerm}”`
                : showOnlyPublic
                ? 'No community lists yet'
                : 'No lists yet'}
            </p>
            <p className="text-sm text-muted">
              {searchTerm
                ? 'Try a different word, or clear the search.'
                : showOnlyPublic
                ? 'When players make a list public, it shows up here.'
                : 'Make a list for anything: a backlog, all-time favourites, or games to play with friends.'}
            </p>
            {!showOnlyPublic && user && !searchTerm && (
              <button type="button" className="btn btn-primary btn-sm" onClick={() => setShowCreateModal(true)}>
                <Plus size={16} aria-hidden="true" />
                Create your first list
              </button>
            )}
          </div>
        )}

        {/* Pagination */}
        {showOnlyPublic && totalPages > 1 && (
          <div className="flex justify-center mt-8">
            <div className="join">
              <button
                className="join-item btn"
                disabled={pageNumber <= 1}
                onClick={() => setPageNumber(pageNumber - 1)}
              >
                «
              </button>
              <span className="join-item btn btn-disabled">
                Page {pageNumber} of {totalPages}
              </span>
              <button
                className="join-item btn"
                disabled={pageNumber >= totalPages}
                onClick={() => setPageNumber(pageNumber + 1)}
              >
                »
              </button>
            </div>
          </div>
        )}
      </div>

      <ListFormModal
        open={showCreateModal}
        mode="create"
        values={newList}
        onChange={(v) => setNewList({ name: v.name, description: v.description || '', isPublic: v.isPublic })}
        onSubmit={createList}
        error={formError}
        onClose={() => {
          setShowCreateModal(false);
          setFormError(null);
          setNewList({ name: '', description: '', isPublic: false });
        }}
      />

      {editingList && (
        <ListFormModal
          open
          mode="edit"
          values={editingList}
          onChange={(v) => setEditingList({ ...editingList, ...v })}
          onSubmit={() =>
            updateList(editingList.id, {
              name: editingList.name,
              description: editingList.description || '',
              isPublic: editingList.isPublic,
            })
          }
          error={formError}
          nameLocked={editingList.isDefault}
          onClose={() => {
            setEditingList(null);
            setFormError(null);
          }}
        />
      )}
    </div>
  );
};

export default UserListsPage;
