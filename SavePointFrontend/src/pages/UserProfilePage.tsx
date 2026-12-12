import React, { useState, useEffect } from 'react';
import { Link } from 'react-router-dom';
import { useAuth } from '../contexts/AuthContext';
import TwoFactorSection from '../components/TwoFactorSection';
import AdultContentSection from '../components/AdultContentSection';
import { UserProfileDto, UserListDto, PagedResult } from '../interfaces/types';
import { User, Calendar, List, Lock, Plus, ThumbsUp, ThumbsDown, Globe, Mail, Star, CheckCircle } from 'lucide-react';


/** Icon for a list: the two built-in lists get their own, custom lists share one. */
const ListGlyph: React.FC<{ list: UserListDto }> = ({ list }) => {
  if (list.defaultListType === 'WantToPlay') return <Star size={18} className="shrink-0 text-secondary" aria-hidden="true" />;
  if (list.defaultListType === 'Finished') return <CheckCircle size={18} className="shrink-0 text-accent" aria-hidden="true" />;
  return <List size={18} className="shrink-0 text-accent" aria-hidden="true" />;
};

const UserProfilePage: React.FC = () => {
  const { user, loading: authLoading } = useAuth();
  const [userProfile, setUserProfile] = useState<UserProfileDto | null>(null);
  const [userLists, setUserLists] = useState<UserListDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [activeTab, setActiveTab] = useState<'profile' | 'lists'>('profile');

  useEffect(() => {
    if (user) {
      fetchUserProfile();
      fetchUserLists();
    }
  }, [user]);

  const fetchUserProfile = async () => {
    try {
      const response = await fetch('/api/auth/me', {
        credentials: 'include',
      });

      if (response.ok) {
        const data = await response.json();
        setUserProfile(data);
      } else {
        setError('Failed to fetch user profile');
      }
    } catch (error) {
      console.error('Error fetching user profile:', error);
      setError('Failed to fetch user profile');
    }
  };

  const fetchUserLists = async () => {
    try {
      const response = await fetch('/api/List/my', {
        credentials: 'include',
      });

      if (response.ok) {
        const data = await response.json();
        setUserLists(data);
      } else {
        setError('Failed to fetch user lists');
      }
    } catch (error) {
      console.error('Error fetching user lists:', error);
      setError('Failed to fetch user lists');
    } finally {
      setLoading(false);
    }
  };

  const formatDate = (dateString: string) => {
    return new Date(dateString).toLocaleDateString('en-US', {
      year: 'numeric',
      month: 'long',
      day: 'numeric',
    });
  };

  if (authLoading || (user && loading)) {
    return (
      <div className="flex min-h-[60vh] w-full items-center justify-center px-4">
        <span className="loading loading-spinner loading-lg" aria-label="Loading profile" />
      </div>
    );
  }

  if (!user) {
    return (
      <div className="mx-auto flex max-w-xl flex-col items-start gap-3 px-6 py-24">
        <h1 className="text-3xl font-bold">Sign in to see your profile</h1>
        <p className="text-base-content/70">Your lists and account details live here once you're signed in.</p>
      </div>
    );
  }

  if (error) {
    return (
      <div className="mx-auto flex max-w-xl flex-col items-start gap-3 px-6 py-24">
        <h1 className="text-3xl font-bold">Your profile couldn't be loaded</h1>
        <p className="text-base-content/70">{error}. Refresh the page to try again.</p>
      </div>
    );
  }

  const displayName = userProfile?.displayName || user.displayName;
  const totalLists = userProfile?.listCount || userLists.length;
  const publicLists = userProfile?.publicListCount || userLists.filter((l) => l.isPublic).length;
  const totalGames = userLists.reduce((sum, l) => sum + (l.itemCount || 0), 0);

  return (
    <div className="mx-auto max-w-[1440px] px-4 py-8 sm:px-6 sm:py-12 lg:px-8">
      {/* Identity */}
      <section className="flex flex-col gap-8 border-b border-base-300 pb-10 md:flex-row md:items-end md:justify-between">
        <div className="flex items-center gap-5">
          <div className="grid size-20 shrink-0 place-items-center rounded-full bg-base-300 text-3xl font-bold sm:size-24 sm:text-4xl">
            {displayName.trim().charAt(0).toUpperCase()}
          </div>
          <div className="min-w-0">
            <h1 className="truncate text-3xl font-bold sm:text-4xl">{displayName}</h1>
            <p className="mt-1 text-muted">@{user.username}</p>
            {userProfile?.bio && <p className="mt-3 max-w-[60ch] text-base-content/80">{userProfile.bio}</p>}
          </div>
        </div>

        <dl className="flex gap-8 sm:gap-12">
          <div>
            <dt className="text-sm text-muted">Lists</dt>
            <dd className="score text-4xl">{totalLists}</dd>
          </div>
          <div>
            <dt className="text-sm text-muted">Public</dt>
            <dd className="score text-4xl">{publicLists}</dd>
          </div>
          <div>
            <dt className="text-sm text-muted">Games saved</dt>
            <dd className="score text-4xl">{totalGames}</dd>
          </div>
        </dl>
      </section>

      <div className="mt-10 grid gap-12 lg:grid-cols-[1fr_300px]">
        {/* Lists */}
        <section aria-labelledby="profile-lists">
          <div className="mb-5 flex items-center justify-between gap-4">
            <h2 id="profile-lists" className="text-xl font-bold sm:text-2xl">Your lists</h2>
            <Link to="/lists" className="btn btn-primary btn-sm">
              <Plus size={16} aria-hidden="true" /> New list
            </Link>
          </div>

          {userLists.length === 0 ? (
            <div className="flex flex-col items-start gap-3 border-l-2 border-base-300 py-2 pl-5">
              <p className="text-xl font-bold [font-stretch:75%]">No lists yet</p>
              <p className="text-sm text-muted">
                Make a list for anything: a backlog, all-time favourites, or games to play with friends.
              </p>
              <Link to="/lists" className="btn btn-primary btn-sm">Create your first list</Link>
            </div>
          ) : (
            <ul className="grid gap-3 sm:grid-cols-2">
              {userLists.map((list) => (
                <li key={list.id}>
                  <Link
                    to={`/lists/${list.id}`}
                    className="group flex h-full flex-col rounded-box border border-base-300 bg-base-100 p-5 transition-colors hover:border-primary/60"
                  >
                    <div className="flex items-start justify-between gap-3">
                      <div className="flex min-w-0 items-center gap-2.5">
                        <ListGlyph list={list} />
                        <h3 className="truncate font-sans text-base font-semibold group-hover:underline">{list.name}</h3>
                      </div>
                      <span
                        className="flex shrink-0 items-center gap-1 text-xs text-muted"
                        title={list.isPublic ? 'Anyone can see this list' : 'Only you can see this list'}
                      >
                        {list.isPublic ? <Globe size={13} aria-hidden="true" /> : <Lock size={13} aria-hidden="true" />}
                        {list.isPublic ? 'Public' : 'Private'}
                      </span>
                    </div>
                    {list.description && (
                      <p className="mt-2 line-clamp-2 text-sm text-base-content/65">{list.description}</p>
                    )}
                    <div className="mt-auto flex items-center gap-4 pt-4 text-xs text-muted">
                      <span>{list.itemCount} {list.itemCount === 1 ? 'game' : 'games'}</span>
                      <span className="flex items-center gap-1"><ThumbsUp size={12} aria-hidden="true" /> {list.upvoteCount}<span className="sr-only">upvotes</span></span>
                      <span className="flex items-center gap-1"><ThumbsDown size={12} aria-hidden="true" /> {list.downvoteCount}<span className="sr-only">downvotes</span></span>
                    </div>
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </section>

        {/* Account */}
        <aside aria-labelledby="profile-account">
          <h2 id="profile-account" className="mb-5 text-xl font-bold sm:text-2xl">Account</h2>
          <dl className="divide-y divide-base-300 rounded-box border border-base-300 bg-base-100 text-sm">
            <div className="flex items-center gap-3 p-4">
              <User size={16} className="text-subtle" aria-hidden="true" />
              <div className="min-w-0">
                <dt className="text-xs text-muted">Username</dt>
                <dd className="truncate font-medium">{user.username}</dd>
              </div>
            </div>
            <div className="flex items-center gap-3 p-4">
              <Mail size={16} className="text-subtle" aria-hidden="true" />
              <div className="min-w-0">
                <dt className="text-xs text-muted">Email</dt>
                <dd className="truncate font-medium">{user.email}</dd>
              </div>
            </div>
            <div className="flex items-center gap-3 p-4">
              <Calendar size={16} className="text-subtle" aria-hidden="true" />
              <div>
                <dt className="text-xs text-muted">Member since</dt>
                <dd className="font-medium">{userProfile?.createdAt ? formatDate(userProfile.createdAt) : 'Unknown'}</dd>
              </div>
            </div>
          </dl>
          <p className="mt-10 text-sm text-base-content/75">
            Steam account, library import and Play are on the{' '}
            <Link to="/steam" className="link">Steam library</Link> page.
          </p>
          <TwoFactorSection />
          <AdultContentSection />
        </aside>
      </div>
    </div>
  );
};

export default UserProfilePage;
