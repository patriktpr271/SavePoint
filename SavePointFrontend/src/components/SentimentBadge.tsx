import React, { useEffect, useState } from 'react';
import { ReviewSentimentDto, SentimentLabel } from '../interfaces/types';
import { reviewService } from '../services/reviewService';

interface Props {
  reviewId: string;
}

const toneColour: Record<SentimentLabel, string> = {
  POSITIVE: 'bg-score-great',
  NEGATIVE: 'bg-score-poor',
  NEUTRAL: 'bg-base-content/40',
  MIXED: 'bg-score-good',
};

const SentimentBadge: React.FC<Props> = ({ reviewId }) => {
  const [data, setData] = useState<ReviewSentimentDto | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    let cancelled = false;
    let attempts = 0;
    let timer: number | undefined;

    const poll = async () => {
      try {
        const result = await reviewService.getReviewSentiment(reviewId);
        if (cancelled) return;

        if (result === 'off') {
          setLoading(false);
          return;
        }

        if (result) {
          setData(result);
          setLoading(false);
          return;
        }

        // Lambda hasn't processed yet — retry a few times with a short backoff.
        attempts += 1;
        if (attempts < 6) {
          timer = window.setTimeout(poll, 2000 + attempts * 1000);
        } else {
          setLoading(false);
        }
      } catch {
        if (!cancelled) setLoading(false);
      }
    };

    poll();

    return () => {
      cancelled = true;
      if (timer) clearTimeout(timer);
    };
  }, [reviewId]);

  if (loading) {
    return <span className="text-xs text-subtle">Reading tone…</span>;
  }
  if (!data) {
    return null;
  }

  const dominantPct = Math.round(
    (data.sentiment === 'POSITIVE' ? data.positive
      : data.sentiment === 'NEGATIVE' ? data.negative
      : data.sentiment === 'NEUTRAL'  ? data.neutral
      : data.mixed) * 100
  );

  return (
    <span
      className="inline-flex items-center gap-1.5 text-xs text-base-content/65"
      title={`Tone detected by AWS Comprehend, ${dominantPct}% confidence`}
    >
      <span className={`size-2 rounded-full ${toneColour[data.sentiment]}`} aria-hidden="true" />
      Reads as {data.sentiment.toLowerCase()}
    </span>
  );
};

export default SentimentBadge;
