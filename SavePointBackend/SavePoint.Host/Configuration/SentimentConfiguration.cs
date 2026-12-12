using Amazon.DynamoDBv2;
using Amazon.SQS;
using SavePoint.Host.Models;
using SavePoint.Host.Services.Sentiment;

namespace SavePoint.Host.Configuration
{
    /// <summary>
    /// Review sentiment analysis runs on AWS (SQS queue + Lambda + DynamoDB table).
    /// It's only switched on when both AWS settings are present; otherwise reviews work
    /// normally and the sentiment endpoint reports the feature as unavailable.
    /// </summary>
    public static class SentimentConfiguration
    {
        public static IServiceCollection AddReviewSentiment(this IServiceCollection services, IConfiguration configuration)
        {
            var queueUrl = configuration["AWS:ReviewEventsQueueUrl"];
            var table = configuration["AWS:ReviewSentimentTable"];

            if (string.IsNullOrWhiteSpace(queueUrl) || string.IsNullOrWhiteSpace(table))
            {
                services.AddSingleton<IReviewSentimentService, DisabledReviewSentimentService>();
                return services;
            }

            // AWS SDK default credential chain; region from AWS_REGION / AWS_DEFAULT_REGION.
            services.AddSingleton<IAmazonSQS>(_ => new AmazonSQSClient());
            services.AddSingleton<IAmazonDynamoDB>(_ => new AmazonDynamoDBClient());
            services.AddScoped<IReviewSentimentService, ReviewSentimentService>();
            return services;
        }
    }

    /// <summary>Used when sentiment analysis isn't configured (e.g. the home server).</summary>
    public sealed class DisabledReviewSentimentService : IReviewSentimentService
    {
        public bool IsEnabled => false;
        public Task PublishAsync(Guid reviewId, string content, CancellationToken ct = default) => Task.CompletedTask;
        public Task<ReviewSentimentDto?> GetAsync(Guid reviewId, CancellationToken ct = default) => Task.FromResult<ReviewSentimentDto?>(null);
    }
}
