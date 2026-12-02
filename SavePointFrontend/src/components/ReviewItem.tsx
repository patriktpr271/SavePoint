import React, { useState } from 'react';
import { ReviewDto } from '../interfaces/types';
import { useAuth } from '../contexts/AuthContext';
import { reviewService } from '../services/reviewService';
import SentimentBadge from './SentimentBadge';
import { useConfirm } from '../contexts/ConfirmContext';

interface ReviewItemProps {
  review: ReviewDto;
  onReviewUpdated?: () => void;
  onReviewDeleted?: () => void;
  showGameName?: boolean;
}

const ReviewItem: React.FC<ReviewItemProps> = ({ 
  review, 
  onReviewUpdated, 
  onReviewDeleted,
  showGameName = false 
}) => {
  const { user } = useAuth();
  const [isDeleting, setIsDeleting] = useState(false);
  const confirmDialog = useConfirm();

  const isOwner = user?.id === review.userId;

  const handleDelete = async () => {
    if (!isOwner) return;
    
    setIsDeleting(true);
    try {
      await reviewService.deleteReview(review.id);
      onReviewDeleted?.();
    } catch (error) {
      console.error('Failed to delete review:', error);
    } finally {
      setIsDeleting(false);

    }
  };

  const renderStars = (rating: number) => {
    return (
      <div className="flex items-center gap-1">
        {[1, 2, 3, 4, 5].map((star) => (
          <span
            key={star}
            className={`text-lg ${
              star <= rating ? 'text-warning' : 'text-base-content/25'
            }`}
          >
            ★
          </span>
        ))}
        <span className="ml-2 text-sm font-medium text-base-content/70">
          {rating}/5
        </span>
      </div>
    );
  };

  const formatDate = (dateString: string) => {
    const date = new Date(dateString);
    return date.toLocaleDateString('en-US', {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
      hour: '2-digit',
      minute: '2-digit'
    });
  };

  return (
    <article>
      <div>
        {/* Header with user info and rating */}
        <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2 mb-3">
          <div className="flex items-center gap-3">
            {/* User Avatar */}
            <div className="shrink-0" aria-hidden="true">
              <div className="grid size-9 place-items-center rounded-full bg-base-300">
                <span className="text-sm font-bold">
                  {(review.userDisplayName || review.userName || 'U').charAt(0).toUpperCase()}
                </span>
              </div>
            </div>
            
            {/* User Name and Date */}
            <div>
              <div className="text-sm font-semibold">
                {review.userDisplayName || review.userName || 'Anonymous User'}
                {isOwner && (
                  <span className="ml-1.5 font-normal text-muted">(you)</span>
                )}
              </div>
              <div className="text-xs text-muted">
                {formatDate(review.createdAt)}
                {review.updatedAt !== review.createdAt && (
                  <span className="ml-1">(edited)</span>
                )}
              </div>
            </div>
          </div>

          {/* Rating + sentiment badge */}
          <div className="flex items-center gap-2 flex-wrap">
            {renderStars(review.rating)}
            <SentimentBadge reviewId={review.id} />
          </div>
        </div>

        {/* Game Name (if showing) */}
        {showGameName && review.gameName && (
          <div className="text-sm text-base-content/70 mb-2">
            Review for: <span className="font-medium">{review.gameName}</span>
          </div>
        )}

        {/* Review Content */}
        {review.content && (
          <p className="mb-2 max-w-[65ch] text-[15px] leading-relaxed text-base-content/90">
            {review.content}
          </p>
        )}

        {/* Actions (only for owner) */}
        {isOwner && (onReviewUpdated || onReviewDeleted) && (
          <div className="flex justify-end gap-1">
            {onReviewUpdated && (
              <button
                className="btn btn-ghost btn-xs"
                onClick={onReviewUpdated}
              >
                <svg className="w-4 h-4" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                  <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M15.232 5.232l3.536 3.536m-2.036-5.036a2.5 2.5 0 113.536 3.536L6.5 21.036H3v-3.572L16.732 3.732z" />
                </svg>
                Edit
              </button>
            )}
            
            {onReviewDeleted && (
              <>
                <button
                  className="btn btn-ghost btn-xs text-error"
                  onClick={async () => {
                    if (
                      await confirmDialog({
                        title: 'Delete your review?',
                        body: "Your rating and text will be removed. This can't be undone.",
                        confirmLabel: 'Delete review',
                        danger: true,
                      })
                    )
                      handleDelete();
                  }}
                  disabled={isDeleting}
                >
                  <svg className="w-4 h-4" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                    <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M19 7l-.867 12.142A2 2 0 0116.138 21H7.862a2 2 0 01-1.995-1.858L5 7m5 4v6m4-6v6m1-10V4a1 1 0 00-1-1h-4a1 1 0 00-1 1v3M4 7h16" />
                  </svg>
                  Delete
                </button>

              </>
            )}
          </div>
        )}
      </div>
    </article>
  );
};

export default ReviewItem;