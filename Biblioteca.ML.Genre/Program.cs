using Microsoft.ML;
using Microsoft.ML.Data;

// Referința este E1. Experimentele E2–E5 (o singură schimbare față de E1):
//   dotnet run -- E2   alt algoritm: LbfgsMaximumEntropy în locul lui SdcaMaximumEntropy
//   dotnet run -- E3   fără pasul FeaturizeText (păstrăm algoritmul)
//   dotnet run -- E4   antrenare pe doar 10% din date (testFraction: 0.9)
//   dotnet run -- E5   evaluare pe datele de antrenare
string exp = args.Length > 0 ? args[0].ToUpperInvariant() : "E1";
Console.WriteLine($"Experiment {exp}");

var ml = new MLContext(seed: 1);
IDataView data = ml.Data.LoadFromTextFile<BookText>(
    "book-descriptions.csv",
    hasHeader: true, separatorChar: ',', allowQuoting: true);

var split = ml.Data.TrainTestSplit(data, testFraction: exp == "E4" ? 0.9 : 0.2); // (E4)

var mapLabel = ml.Transforms.Conversion.MapValueToKey("Label", nameof(BookText.Genre));
IEstimator<ITransformer> trainer = exp == "E2"
    ? ml.MulticlassClassification.Trainers.LbfgsMaximumEntropy("Label", "Features")   // (E2)
    : ml.MulticlassClassification.Trainers.SdcaMaximumEntropy("Label", "Features");

var pipeline = (exp == "E3"
        ? mapLabel.Append(trainer)                                                     // (E3) fără FeaturizeText
        : mapLabel.Append(ml.Transforms.Text.FeaturizeText("Features",                 // (E3)
            nameof(BookText.Description))).Append(trainer))
    .Append(ml.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

var model = pipeline.Fit(split.TrainSet);

var m = ml.MulticlassClassification.Evaluate(
    model.Transform(exp == "E5" ? split.TrainSet : split.TestSet));                  // (E5)

Console.WriteLine($"MicroAccuracy: {m.MicroAccuracy:P1}");
Console.WriteLine($"MacroAccuracy: {m.MacroAccuracy:P1}");
Console.WriteLine(m.ConfusionMatrix.GetFormattedConfusionTable());

ml.Model.Save(model, data.Schema, "GenreClassifier.zip");

public class BookText
{
    [LoadColumn(0)] public string Description { get; set; } = "";
    [LoadColumn(1)] public string Genre { get; set; } = "";
}

public class GenrePrediction
{
    [ColumnName("PredictedLabel")] public string Genre { get; set; } = "";
    public float[] Score { get; set; } = [];
}
