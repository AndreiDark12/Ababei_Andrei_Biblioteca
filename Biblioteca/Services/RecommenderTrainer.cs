using Biblioteca.Data;
using Biblioteca.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers;

namespace Biblioteca.Services;

public class RecommenderTrainer(LibraryContext db, IWebHostEnvironment env)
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
}
