// Biblioteca.Client · clientul consolă gRPC (Î6)
// Rulare interactivă: meniul 1/2/3. Rulare din linia de comandă (pentru experimente):
//   Biblioteca.Client unary <readerId> [top]
//   Biblioteca.Client stream <readerId> [top]
//   Biblioteca.Client rate [bookIdCarteInexistenta]
using System.Diagnostics;
using BibliotecaGrpc;
using Grpc.Core;
using Grpc.Net.Client;

Console.OutputEncoding = System.Text.Encoding.UTF8;

// adresa serverului: endpoint-ul HTTP/2 al aplicației Biblioteca (vezi appsettings.Development.json)
const string Address = "http://localhost:5175";

using var channel = GrpcChannel.ForAddress(Address);
var client = new Recommender.RecommenderClient(channel);

if (args.Length > 0)
{
    await Run(args[0].ToLowerInvariant(), args.Skip(1).ToArray());
    return;
}

while (true)
{
    Console.WriteLine();
    Console.WriteLine("1 · Unary (Recommend)");
    Console.WriteLine("2 · Server streaming (StreamRecommendations)");
    Console.WriteLine("3 · Client streaming (RateBooks, cititorul de test 900)");
    Console.WriteLine("0 · Ieșire");
    Console.Write("Opțiunea: ");
    var opt = Console.ReadLine();
    if (opt == "0" || opt is null) break;
    int reader = 5, top = 5;
    if (opt is "1" or "2")
    {
        Console.Write("ReaderId (implicit 5): ");
        if (int.TryParse(Console.ReadLine(), out var r)) reader = r;
        Console.Write("Top (implicit 5): ");
        if (int.TryParse(Console.ReadLine(), out var t)) top = t;
    }
    await Run(opt switch { "1" => "unary", "2" => "stream", "3" => "rate", _ => "" },
        [reader.ToString(), top.ToString()]);
}

async Task Run(string mode, string[] a)
{
    try
    {
        switch (mode)
        {
            case "unary": await Unary(Arg(a, 0, 5), Arg(a, 1, 5)); break;
            case "stream": await ServerStreaming(Arg(a, 0, 5), Arg(a, 1, 5)); break;
            case "rate": await ClientStreaming(a.Length > 0 && int.TryParse(a[0], out var b) ? b : null); break;
            default: Console.WriteLine("Opțiune necunoscută."); break;
        }
    }
    catch (RpcException ex)
    {
        Console.WriteLine($"Eroare gRPC: {ex.StatusCode} · {ex.Status.Detail}");
    }
}

static int Arg(string[] a, int i, int def) => a.Length > i && int.TryParse(a[i], out var v) ? v : def;

// 1 · Unary: o cerere, un răspuns
async Task Unary(int readerId, int top)
{
    var sw = Stopwatch.StartNew();
    var reply = await client.RecommendAsync(new RecommendRequest { ReaderId = readerId, Top = top });
    Console.WriteLine($"Unary · cititorul {readerId}, top {top} ({sw.ElapsedMilliseconds} ms):");
    foreach (var b in reply.Books)
        Console.WriteLine($"  {b.BookId,3} | {b.Title,-45} | {b.Score,5:0.00} | fallback={b.Fallback} | {b.Label}");
    Console.WriteLine($"  dimensiunea mesajului: {reply.CalculateSize()} octeți");
}

// 2 · Server streaming: o cerere, mai multe răspunsuri, pe rând
async Task ServerStreaming(int readerId, int top)
{
    var sw = Stopwatch.StartNew();
    using var call = client.StreamRecommendations(new RecommendRequest { ReaderId = readerId, Top = top });
    Console.WriteLine($"Server streaming · cititorul {readerId}:");
    long last = 0;
    await foreach (var b in call.ResponseStream.ReadAllAsync())
    {
        var now = sw.ElapsedMilliseconds;
        Console.WriteLine($"  +{now,5} ms (Δ {now - last,4} ms)  {b.BookId,3} | {b.Title} | {b.Score:0.00}");
        last = now;
    }
}

// 3 · Client streaming: mai multe cereri, un singur răspuns la final
async Task ClientStreaming(int? missingBookId)
{
    using var call = client.RateBooks();
    var ratings = new List<RatingInput>
    {
        new() { ReaderId = 900, BookId = 1, Stars = 5 },
        new() { ReaderId = 900, BookId = 2, Stars = 4 },
        new() { ReaderId = 900, BookId = 3, Stars = 9 },   // invalidă: în afara intervalului 1–5
        new() { ReaderId = 900, BookId = 4, Stars = 3 },
        new() { ReaderId = 900, BookId = 5, Stars = 5 },
    };
    if (missingBookId is int m)
        ratings = [new() { ReaderId = 900, BookId = m, Stars = 4 }]; // carte inexistentă
    foreach (var r in ratings)
    {
        Console.WriteLine($"  trimit: cititor {r.ReaderId}, carte {r.BookId}, {r.Stars} stele");
        await call.RequestStream.WriteAsync(r);
    }
    await call.RequestStream.CompleteAsync();
    var s = await call;
    Console.WriteLine($"Client streaming · salvate {s.Saved}, respinse {s.Rejected}, media {s.Average:0.00}");
}
