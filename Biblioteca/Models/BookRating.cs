using Microsoft.ML.Data;

namespace Biblioteca.Models
{
    // aceleași clase ca în Biblioteca.ML.Training (schema modelului BookRecommender.zip)
    public class BookRating
    {
        [LoadColumn(0)] public float UserId { get; set; }
        [LoadColumn(1)] public float BookId { get; set; }
        [LoadColumn(2), ColumnName("Label")] public float Rating { get; set; }
    }

    public class BookRatingPrediction
    {
        public float Score { get; set; }
    }
}
