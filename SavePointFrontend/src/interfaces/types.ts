export interface GameCardDto {
  id: string; 
  name: string;
  coverUrl?: string;
  rating: number; 
  releaseDate: string; 
  popularityScore?: number; 
  /** Steam app id when the game is on Steam: "Play" opens steam://rungameid/<id>. */
  steamAppId?: number | null;
  /** Adult (sexual) content: only listed for users who turned on "Show adult games". */
  isAdult?: boolean;
}

export interface GameDetailDto extends GameCardDto {
  summary?: string;
  reviewCount: number;
  averageUserRating: number;
  genres: Array<{ id: string; name: string }>;   
  platforms: Array<{ id: string; name: string }>; 
  companies: Array<{ id: string; name: string; role: string }>; 
}

export interface PagedResult<T> {
  items: T[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
  hasNextPage: boolean;
  hasPreviousPage: boolean;
}

export interface PopularityType {
  id: number;
  name: string;
  description: string;
}

export const POPULARITY_TYPES: PopularityType[] = [
  {
    id: 1,
    name: "Most visited",
    description: "The games people are looking up on SavePoint",
  },
  {
    id: 2,
    name: "Most wanted",
    description: "Added to the most Want to Play lists",
  },
  {
    id: 5,
    name: "Most played today",
    description: "Highest player counts in the last 24 hours",
  }
];

export interface UserListDto {
  id: string;
  name: string;
  description?: string;
  isPublic: boolean;
  isDefault: boolean;
  defaultListType?: string;
  createdAt: string;
  updatedAt?: string;
  userId: string;
  userName?: string;
  itemCount: number;
  upvoteCount: number;
  downvoteCount: number;
  currentUserVote?: boolean | null;
  currentUserHasReported?: boolean;
  /** Adult games left out of `games` because the viewer didn't turn on adult games. */
  hiddenAdultCount?: number;
  userDisplayName?: string;
  games?: GameCardDto[];
}

export interface CreateUserListDto {
  name: string;
  description?: string;
  isPublic: boolean;
}

export interface UpdateUserListDto {
  name: string;
  description?: string;
  isPublic: boolean;
}

export interface AddGameToListDto {
  gameId: string;
}

export interface VoteOnListDto {
  isUpvote: boolean;
}

export enum DefaultListType {
  WantToPlay = 'WantToPlay',
  Finished = 'Finished'
}

export interface UserProfileDto {
  id: string;
  username: string;
  email: string;
  displayName: string;
  bio?: string;
  roles: string[];
  createdAt: string;
  lastLoginAt?: string;
  listCount: number;
  publicListCount: number;
}

export interface ReviewDto {
  id: string;
  userId: string;
  gameId: string;
  rating: number;
  content?: string;
  createdAt: string;
  updatedAt: string;
  userName?: string;
  userDisplayName?: string;
  gameName?: string;
}

export interface CreateReviewDto {
  gameId: string;
  rating: number;
  content?: string;
}

export interface UpdateReviewDto {
  rating: number;
  content?: string;
}

export interface ReviewStatisticsDto {
  totalReviews: number;
  averageRating: number;
}

export type SentimentLabel = 'POSITIVE' | 'NEGATIVE' | 'NEUTRAL' | 'MIXED';

export interface ReviewSentimentDto {
  reviewId: string;
  sentiment: SentimentLabel;
  positive: number;
  negative: number;
  neutral: number;
  mixed: number;
  analyzedAt: string;
}

export interface TopGamesSnapshotDto {
  generatedAt: string;
  popularityType: number;
  source: string;
  data: {
    items?: GameCardDto[];
    totalCount?: number;
  };
}