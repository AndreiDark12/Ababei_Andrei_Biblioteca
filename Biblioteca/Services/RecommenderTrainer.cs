using Biblioteca.Data;
using Biblioteca.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers;

namespace Biblioteca.Services;

public record RecommenderComparison(double RatingsPrecisionAt5, double DescriptionsPrecisionAt5,
    double HybridPrecisionAt5, int ReadersEvaluated);

public class RecommenderTrainer(LibraryContext db, IWebHostEnvironment env, DocumentIndex documentIndex)
{
    public async Task<(double Rmse, int Count)> TrainAsync()
    {
        var ratings = await db.Rating
            .AsNoTracking()
            .Select(r => new BookRating
            {
                UserId = r.ReaderId,
                BookId = r.BookID,
                Rating = r.Stars
            })
            .ToListAsync();

        if (ratings.Count < 2)
        {
            throw new InvalidOperationException("Sunt necesare cel puțin două evaluări pentru antrenare.");
        }

        var ml = new MLContext(seed: 1);
        IDataView data = ml.Data.LoadFromEnumerable(ratings);
        var split = ml.Data.TrainTestSplit(data, testFraction: 0.2);

        var options = new MatrixFactorizationTrainer.Options
        {
            MatrixColumnIndexColumnName = "UserKey",
            MatrixRowIndexColumnName = "BookKey",
            LabelColumnName = "Label",
            NumberOfIterations = 20,
            ApproximationRank = 16
        };

        var pipeline = ml.Transforms.Conversion.MapValueToKey("UserKey", "UserId")
            .Append(ml.Transforms.Conversion.MapValueToKey("BookKey", "BookId"))
            .Append(ml.Recommendation().Trainers.MatrixFactorization(options));

        ITransformer model = pipeline.Fit(split.TrainSet);
        var metrics = ml.Regression.Evaluate(model.Transform(split.TestSet));

        var modelDirectory = Path.Combine(env.ContentRootPath, "MLModels");
        Directory.CreateDirectory(modelDirectory);
        var modelPath = Path.Combine(modelDirectory, "BookRecommender.zip");
        ml.Model.Save(model, data.Schema, modelPath);

        return (metrics.RootMeanSquaredError, ratings.Count);
    }

    public async Task<RecommenderComparison> CompareAsync(CancellationToken ct = default)
    {
        var storedRatings = await db.Rating.AsNoTracking()
            .Select(r => new BookRating
            {
                UserId = r.ReaderId,
                BookId = r.BookID,
                Rating = r.Stars
            })
            .ToListAsync(ct);

        if (storedRatings.Count < 2)
            throw new InvalidOperationException("Sunt necesare cel puțin două evaluări pentru comparație.");

        var ml = new MLContext(seed: 1);
        var allData = ml.Data.LoadFromEnumerable(storedRatings);
        var split = ml.Data.TrainTestSplit(allData, testFraction: 0.2);
        var trainRows = ml.Data.CreateEnumerable<BookRating>(split.TrainSet, reuseRowObject: false).ToList();
        var testRows = ml.Data.CreateEnumerable<BookRating>(split.TestSet, reuseRowObject: false).ToList();

        var options = new MatrixFactorizationTrainer.Options
        {
            MatrixColumnIndexColumnName = "UserKey",
            MatrixRowIndexColumnName = "BookKey",
            LabelColumnName = "Label",
            NumberOfIterations = 20,
            ApproximationRank = 16
        };

        var pipeline = ml.Transforms.Conversion.MapValueToKey("UserKey", "UserId")
            .Append(ml.Transforms.Conversion.MapValueToKey("BookKey", "BookId"))
            .Append(ml.Recommendation().Trainers.MatrixFactorization(options));
        var model = pipeline.Fit(split.TrainSet);
        var predictor = ml.Model.CreatePredictionEngine<BookRating, BookRatingPrediction>(model);

        var bookDescriptions = await db.Book.AsNoTracking()
            .Where(b => b.Description != null && b.Description != "")
            .Select(b => new { b.ID, b.Description })
            .ToDictionaryAsync(b => (float)b.ID, b => b.Description!, ct);

        var positiveBooksByReader = trainRows
            .Where(r => r.Rating >= 4 && bookDescriptions.ContainsKey(r.BookId))
            .GroupBy(r => r.UserId)
            .ToDictionary(g => g.Key, g => g.Select(r => r.BookId).Distinct().ToList());

        var descriptionsByReader = new Dictionary<float, Dictionary<float, double>>();
        foreach (var group in testRows.GroupBy(r => r.UserId))
        {
            ct.ThrowIfCancellationRequested();
            var profileBookIds = positiveBooksByReader.GetValueOrDefault(group.Key) ?? new List<float>();
            if (profileBookIds.Count == 0)
                profileBookIds = trainRows.Where(r => r.UserId == group.Key && bookDescriptions.ContainsKey(r.BookId))
                    .OrderByDescending(r => r.Rating).Select(r => r.BookId).Distinct().Take(5).ToList();

            if (profileBookIds.Count == 0)
            {
                descriptionsByReader[group.Key] = new Dictionary<float, double>();
                continue;
            }

            var profile = string.Join(" ", profileBookIds.Select(id => bookDescriptions[id]));
            if (profile.Length > 6000) profile = profile[..6000];

            var hits = await documentIndex.SearchAsync(profile, bookDescriptions.Count, "carte", ct);
            var scores = new Dictionary<float, double>();
            foreach (var hit in hits)
            {
                var marker = hit.Title.LastIndexOf("(ID ", StringComparison.Ordinal);
                if (marker >= 0 && int.TryParse(hit.Title.AsSpan(marker + 4).TrimEnd(')'), out var id))
                    scores[id] = hit.Score;
            }
            descriptionsByReader[group.Key] = scores;
        }

        var perReader = new List<(double Ratings, double Descriptions, double Hybrid)>();
        foreach (var group in testRows.GroupBy(r => r.UserId))
        {
            var candidates = group.GroupBy(r => r.BookId)
                .Select(g => new
                {
                    BookId = g.Key,
                    Relevant = g.Average(r => r.Rating) >= 4,
                    RatingScore = predictor.Predict(new BookRating { UserId = group.Key, BookId = g.Key }).Score,
                    DescriptionScore = descriptionsByReader.GetValueOrDefault(group.Key)?.GetValueOrDefault(g.Key) ?? 0d
                })
                .ToList();

            if (candidates.Count == 0) continue;
            double Normalize(double value, double min, double max) => max > min ? (value - min) / (max - min) : 0;
            var ratingValues = candidates.Select(c => float.IsFinite(c.RatingScore) ? c.RatingScore : 0f).ToArray();
            var descriptionValues = candidates.Select(c => c.DescriptionScore).ToArray();
            var minRating = ratingValues.Min();
            var maxRating = ratingValues.Max();
            var minDescription = descriptionValues.Min();
            var maxDescription = descriptionValues.Max();

            double Precision(int method)
            {
                var top = candidates.Select((c, i) => new
                    {
                        c.Relevant,
                        Score = method switch
                        {
                            0 => ratingValues[i],
                            1 => descriptionValues[i],
                            _ => (Normalize(ratingValues[i], minRating, maxRating) +
                                  Normalize(descriptionValues[i], minDescription, maxDescription)) / 2
                        }
                    })
                    .OrderByDescending(c => c.Score).Take(5);
                return top.Count(c => c.Relevant) / 5d;
            }

            perReader.Add((Precision(0), Precision(1), Precision(2)));
        }

        if (perReader.Count == 0)
            throw new InvalidOperationException("Nu există evaluări de test pentru calculul Precision@5.");

        return new RecommenderComparison(
            perReader.Average(r => r.Ratings),
            perReader.Average(r => r.Descriptions),
            perReader.Average(r => r.Hybrid),
            perReader.Count);
    }
}
