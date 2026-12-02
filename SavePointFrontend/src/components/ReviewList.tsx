import React, { useState, useEffect } from 'react';
import { ReviewDto } from '../interfaces/types';
import { reviewService } from '../services/reviewService';
import { useAuth } from '../contexts/AuthContext';
import ReviewItem from './ReviewItem';
import ReviewForm from './ReviewForm';
import Modal from './ui/Modal';
import { requestSignIn } from '../lib/signInPrompt';

interface ReviewListProps {
  gameId: string;
  gameName?: string;
}

const ReviewList: React.FC<ReviewListProps> = ({ gameId, gameName }) => {
  const { user } = useAuth();
  const [reviews, setReviews] = useState<ReviewDto[]>([]);
  const [userReview, setUserReview] = useState<ReviewDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [loadingMore, setLoadingMore] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [showReviewForm, setShowReviewForm] = useState(false);
  const [editingReview, setEditingReview] = useState<ReviewDto | null>(null);
  const [averageRating, setAverageRating] = useState<number>(0);
  const [totalCount, setTotalCount] = useState<number>(0);
  const [currentPage, setCurrentPage] = useState<number>(1);
  const [hasMoreReviews, setHasMoreReviews] = useState<boolean>(true);
  const [sortBy, setSortBy] = useState<string>('newest');

  const pageSize = 10;

  const loadReviews = async (page: number = 1, append: boolean = false) => {
    if (page === 1) setLoading(true);
    else setLoadingMore(true);
    
    setError(null);

    try {
      const reviewsResponse = await reviewService.getGameReviews(gameId, page, pageSize, sortBy);
      
      const reviewsData = Array.isArray(reviewsResponse.reviews) ? reviewsResponse.reviews : [];
      const totalCountData = reviewsResponse.totalCount || 0;
      
      if (append) {
        setReviews(prev => [...prev, ...reviewsData]);
      } else {
        setReviews(reviewsData);
      }
      
      setTotalCount(totalCountData);
      setCurrentPage(page);
      setHasMoreReviews(reviewsData.length === pageSize);

    } catch (err) {
      console.error('Failed to load reviews:', err);
      setError(err instanceof Error ? err.message : 'Failed to load reviews');
      if (!append) {
        setReviews([]);
        setTotalCount(0);
      }
    }

    try {
      const ratingResponse = await reviewService.getGameAverageRating(gameId);
      setAverageRating(ratingResponse.averageRating);
    } catch (ratingError) {
      console.error('Failed to load average rating:', ratingError);
      setAverageRating(0);
    }

    if (user) {
      try {
        const userReviewResponse = await reviewService.getMyReviewForGame(gameId);
        setUserReview(userReviewResponse);
      } catch (userReviewError) {
        console.log('User has not reviewed this game yet');
        setUserReview(null);
      }
    } else {
      setUserReview(null);
    }

    setLoading(false);
    setLoadingMore(false);
  };

  const handleLoadMore = () => {
    if (!loadingMore && hasMoreReviews) {
      loadReviews(currentPage + 1, true);
    }
  };

  const handleSortChange = (newSort: string) => {
    setSortBy(newSort);
    setCurrentPage(1);
    loadReviews(1, false);
  };

  const handleReviewSubmitted = () => {
    setShowReviewForm(false);
    setEditingReview(null);
    loadReviews(1, false);
  };

  const handleEditReview = () => {
    setEditingReview(userReview);
    setShowReviewForm(true);
  };

  const handleDeleteReview = () => {
    setUserReview(null);
    loadReviews(1, false);
  };
  useEffect(() => {
    loadReviews(1, false);
  }, [gameId, user, sortBy]);

  const closeForm = () => {
    setShowReviewForm(false);
    setEditingReview(null);
  };

  if (loading) {
    return (
      <div className="flex items-center gap-3 py-4 text-sm text-muted">
        <span className="loading loading-spinner loading-sm" aria-hidden="true" /> Loading reviews…
      </div>
    );
  }

  return (
    <section aria-labelledby={`reviews-${gameId}`} className="space-y-6">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <h3 id={`reviews-${gameId}`} className="text-2xl">Reviews</h3>
          {!error && (
            <p className="mt-1 text-sm text-base-content/65">
              {totalCount > 0 ? (
                <>
                  <span className="text-warning" aria-hidden="true">★</span> {averageRating.toFixed(1)} out of 5, from {totalCount}{' '}
                  {totalCount === 1 ? 'review' : 'reviews'}
                </>
              ) : (
                `No one has reviewed ${gameName || 'this game'} yet.`
              )}
            </p>
          )}
        </div>

        {reviews && reviews.length > 1 && (
          <label className="flex items-center gap-2 text-sm text-base-content/65">
            Sort
            <select className="select select-sm w-auto" value={sortBy} onChange={(e) => handleSortChange(e.target.value)}>
              <option value="newest">Newest first</option>
              <option value="oldest">Oldest first</option>
              <option value="highest">Highest rated</option>
              <option value="lowest">Lowest rated</option>
            </select>
          </label>
        )}
      </div>

      {error ? (
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2 text-sm">
          <p className="text-base-content/70">Reviews aren't available right now.</p>
          <button type="button" className="btn btn-ghost btn-xs" onClick={() => loadReviews(1, false)}>
            Try again
          </button>
        </div>
      ) : (
        <>
          {/* The signed-in user's own review comes first */}
          {user ? (
            userReview ? (
              <div className="border-l-2 border-secondary pl-4">
                <div className="mb-2 flex items-center justify-between gap-3">
                  <p className="text-sm font-semibold">Your review</p>
                  <button type="button" className="btn btn-ghost btn-xs" onClick={handleEditReview}>
                    Edit
                  </button>
                </div>
                <ReviewItem review={userReview} onReviewDeleted={handleDeleteReview} />
              </div>
            ) : (
              <button type="button" className="btn btn-primary btn-sm" onClick={() => setShowReviewForm(true)}>
                Write a review
              </button>
            )
          ) : (
            <p className="text-sm text-base-content/70">
              <button type="button" className="font-medium underline underline-offset-2" onClick={requestSignIn}>
                Sign in
              </button>{' '}
              to write a review.
            </p>
          )}

          {reviews && reviews.length > 0 && (
            <ul className="divide-y divide-base-300">
              {reviews.map((review) => (
                <li key={`review-${review.id}`} className="py-4 first:pt-0">
                  <ReviewItem review={review} />
                </li>
              ))}
            </ul>
          )}

          {hasMoreReviews && (
            <button type="button" className="btn btn-sm" onClick={handleLoadMore} disabled={loadingMore}>
              {loadingMore ? 'Loading…' : 'Show more reviews'}
            </button>
          )}
        </>
      )}

      <Modal open={showReviewForm} onClose={closeForm} className="max-w-2xl">
        <div className="p-6 sm:p-8">
          <ReviewForm
            gameId={gameId}
            existingReview={editingReview}
            onReviewSubmitted={handleReviewSubmitted}
            onCancel={closeForm}
          />
        </div>
      </Modal>
    </section>
  );
};

export default ReviewList;
