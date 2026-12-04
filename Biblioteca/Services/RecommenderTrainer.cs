using Microsoft.EntityFrameworkCore;
using Microsoft.ML;
using Microsoft.ML.Trainers;
using Biblioteca.Data;
using Biblioteca.Models;

namespace Biblioteca.Services
{
    public class RecommenderTrainer(LibraryContext db, IWebHostEnvironment env)
    {
        public async Task<(double Rmse, int Count)> TrainAsync()
        {
            // 1. evaluările din db.Rating, transformate în BookRating (aceeași schemă ca la Î4)
            var rows = await db.Rating.AsNoTracking()
                .Select(r => new BookRating { UserId = r.ReaderId, BookId = r.BookID, Rating = r.Stars })
                .ToListAsync();
            if (rows.Count == 0)
                throw new InvalidOperationException("Nu există evaluări în baza de date. Importați întâi book-ratings.csv.");

            // 2. LoadFromEnumerable, TrainTestSplit și același pipeline ca Î4
            var ml = new MLContext(seed: 1);
            IDataView data = ml.Data.LoadFromEnumerable(rows);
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

            // antrenarea e CPU-bound: o mutăm de pe firul cererii
            var model = await Task.Run(() => pipeline.Fit(split.TrainSet));

            // 3. evaluare pe setul de test și salvarea modelului (PredictionEnginePool îl reîncarcă singur)
            var m = ml.Regression.Evaluate(model.Transform(split.TestSet));
            var path = Path.Combine(env.ContentRootPath, "MLModels", "BookRecommender.zip");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            ml.Model.Save(model, data.Schema, path);

            return (m.RootMeanSquaredError, rows.Count);
        }
    }
}
