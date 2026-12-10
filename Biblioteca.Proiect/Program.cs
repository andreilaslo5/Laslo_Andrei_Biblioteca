// Proiect · întrebarea 4: Recomandări din note vs. din descrieri (embeddings)?
// C1 = MatrixFactorization (referința), C2 = similaritatea descrierilor (embeddinggemma), C3 = hibrid 50/50.
// Măsura: precizia@3. Pentru fiecare cititor ascundem 25% din evaluări (setul de test),
// ordonăm cărțile ascunse după scorul fiecărei metode și ne uităm la primele 3:
// câte dintre ele au fost notate de cititor cu 4 sau 5 (adică chiar i-au plăcut).
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers;
using OllamaSharp;

Console.OutputEncoding = Encoding.UTF8;
const int K = 3;                 // precizia@3
const double TestFraction = 0.25;
const int Seed = 42;

// ---------- datele ----------
var ratings = File.ReadLines("book-ratings.csv").Skip(1)
    .Select(l => l.Split(','))
    .Select(f => new BookRating { UserId = float.Parse(f[0]), BookId = float.Parse(f[1]), Rating = float.Parse(f[2]) })
    .ToList();

// împărțirea pe cititori: fiecare cititor are și evaluări de antrenare, și de test
var rnd = new Random(Seed);
var train = new List<BookRating>();
var test = new List<BookRating>();
foreach (var g in ratings.GroupBy(r => r.UserId).OrderBy(g => g.Key))
{
    var list = g.OrderBy(_ => rnd.Next()).ToList();
    int nTest = (int)Math.Ceiling(list.Count * TestFraction);
    test.AddRange(list.Take(nTest));
    train.AddRange(list.Skip(nTest));
}
Console.WriteLine($"Evaluări: {ratings.Count} · antrenare: {train.Count} · test: {test.Count} · cititori: {ratings.Select(r => r.UserId).Distinct().Count()}");
Console.WriteLine($"Relevantă = notă ≥ 4 · măsura = precizia@{K} pe cărțile din setul de test al fiecărui cititor\n");

// ---------- C1: MatrixFactorization (aceleași setări ca în aplicație: rank 16, 20 de iterații) ----------
var sw = Stopwatch.StartNew();
var ml = new MLContext(seed: 1);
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
var model = pipeline.Fit(ml.Data.LoadFromEnumerable(train));
var mfScores = ml.Data.CreateEnumerable<ScoredRating>(
        model.Transform(ml.Data.LoadFromEnumerable(test)), reuseRowObject: false)
    .ToDictionary(p => ((int)p.UserId, (int)p.BookId), p => float.IsNaN(p.Score) ? 0.0 : (double)p.Score);
long msMf = sw.ElapsedMilliseconds;

// ---------- C2: similaritatea descrierilor (embeddings) ----------
sw.Restart();
var books = File.ReadLines("books.csv").Skip(1).Select(CsvLine)
    .ToDictionary(f => int.Parse(f[0]), f => $"{f[1]}, de {f[2]} {f[3]} ({f[4]}). {f[7]}");
IEmbeddingGenerator<string, Embedding<float>> gen =
    new OllamaApiClient(new Uri("http://localhost:11434"), "embeddinggemma");
var ids = books.Keys.OrderBy(i => i).ToList();
var emb = await gen.GenerateAsync(ids.Select(i => books[i]).ToList());
var vec = ids.Select((id, i) => (id, v: Normalize(emb[i].Vector.ToArray()))).ToDictionary(x => x.id, x => x.v);
long msEmb = sw.ElapsedMilliseconds;

sw.Restart();
var trainByUser = train.GroupBy(r => (int)r.UserId).ToDictionary(g => g.Key, g => g.ToList());
var contentScores = new Dictionary<(int, int), double>();
foreach (var t in test)
{
    int u = (int)t.UserId, b = (int)t.BookId;
    contentScores[(u, b)] = ContentScore(trainByUser[u], b);
}
long msContent = sw.ElapsedMilliseconds + msEmb;

// ---------- evaluarea ----------
var testByUser = test.GroupBy(r => (int)r.UserId).ToDictionary(g => g.Key, g => g.ToList());
double baseline = testByUser.Values.Average(l => l.Count(r => r.Rating >= 4) / (double)l.Count);

var results = new List<(string Name, double P, long Ms)>
{
    ("C1 · MatrixFactorization (din note)", Precision((u, b) => mfScores[(u, b)]), msMf),
    ("C2 · Similaritatea descrierilor (embeddinggemma)", Precision((u, b) => contentScores[(u, b)]), msContent),
};
sw.Restart();
var hybrid = Hybrid();
results.Add(("C3 · Hibrid 50/50 (note + descrieri)", Precision((u, b) => hybrid[(u, b)]), msMf + msContent + sw.ElapsedMilliseconds));

foreach (var r in results)
    Console.WriteLine($"{r.Name,-50} precizia@{K} = {r.P:0.000}   timp = {r.Ms} ms");
Console.WriteLine($"\n(pentru comparație: dacă alegem 3 cărți la întâmplare, precizia așteptată ≈ {baseline:0.000})");
var best = results.OrderByDescending(r => r.P).First();
Console.WriteLine($"Câștigă: {best.Name}");

// ---------- funcții ----------
double Precision(Func<int, int, double> score)
{
    var per = new List<double>();
    foreach (var (u, list) in testByUser)
    {
        var top = list.OrderByDescending(r => score(u, (int)r.BookId)).ThenBy(r => r.BookId).Take(K).ToList();
        per.Add(top.Count(r => r.Rating >= 4) / (double)top.Count);
    }
    return per.Average();
}

// profilul cititorului = media vectorilor cărților notate, ponderată cu (nota - media cititorului)
double ContentScore(List<BookRating> userTrain, int bookId)
{
    double mean = userTrain.Average(r => r.Rating);
    var profile = new double[vec[bookId].Length];
    foreach (var r in userTrain)
    {
        var w = r.Rating - mean;
        var v = vec[(int)r.BookId];
        for (int i = 0; i < v.Length; i++) profile[i] += w * v[i];
    }
    double norm = Math.Sqrt(profile.Sum(x => x * x));
    if (norm == 0) return 0;
    double dot = 0;
    var bv = vec[bookId];
    for (int i = 0; i < bv.Length; i++) dot += profile[i] * bv[i];
    return dot / norm;              // cosinus (vectorul cărții e deja normalizat)
}

// hibrid: pentru fiecare cititor aducem ambele scoruri pe [0, 1] (min-max) și facem media
Dictionary<(int, int), double> Hybrid()
{
    var h = new Dictionary<(int, int), double>();
    foreach (var (u, list) in testByUser)
    {
        var a = list.Select(r => mfScores[(u, (int)r.BookId)]).ToList();
        var c = list.Select(r => contentScores[(u, (int)r.BookId)]).ToList();
        for (int i = 0; i < list.Count; i++)
            h[(u, (int)list[i].BookId)] = 0.5 * MinMax(a, i) + 0.5 * MinMax(c, i);
    }
    return h;
}
static double MinMax(List<double> xs, int i)
{
    double min = xs.Min(), max = xs.Max();
    return max - min < 1e-12 ? 0.5 : (xs[i] - min) / (max - min);
}
static float[] Normalize(float[] v)
{
    double n = Math.Sqrt(v.Sum(x => (double)x * x));
    return v.Select(x => (float)(x / n)).ToArray();
}
static List<string> CsvLine(string line)
{
    var fields = new List<string>();
    var cur = new StringBuilder();
    bool quoted = false;
    for (int i = 0; i < line.Length; i++)
    {
        char ch = line[i];
        if (ch == '"' && quoted && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
        else if (ch == '"') quoted = !quoted;
        else if (ch == ',' && !quoted) { fields.Add(cur.ToString()); cur.Clear(); }
        else cur.Append(ch);
    }
    fields.Add(cur.ToString());
    return fields;
}

public class BookRating
{
    public float UserId { get; set; }
    public float BookId { get; set; }
    [ColumnName("Label")] public float Rating { get; set; }
}

public class ScoredRating
{
    public float UserId { get; set; }
    public float BookId { get; set; }
    public float Label { get; set; }
    public float Score { get; set; }
}
