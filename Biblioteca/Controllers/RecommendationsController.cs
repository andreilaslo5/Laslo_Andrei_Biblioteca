using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Biblioteca.Data;
using Biblioteca.Models;

namespace Biblioteca.Controllers
{
    // Proiect · întrebarea 4: recomandările se fac cu metoda câștigătoare din experiment,
    // C1 = MatrixFactorization din note (precizia@3 = 0,627, vezi RAPORT.md).
    // Logica e în RecommendationService (aceeași ca la REST și gRPC): cărțile deja notate
    // de cititor nu se recomandă, iar un cititor necunoscut primește cele mai populare cărți.
    public class RecommendationsController(LibraryContext db, RecommendationService recs) : Controller
    {
        public async Task<IActionResult> Index(int readerId = 1, int top = 5, CancellationToken ct = default)
        {
            var items = await recs.RecommendAsync(readerId, top, ct);
            var vm = new RecommendationsViewModel
            {
                ReaderId = readerId,
                Top = Math.Clamp(top, 1, 20),
                RatedCount = await db.Rating.CountAsync(r => r.ReaderId == readerId, ct),
                Items = items,
                Method = items.Any(i => i.Fallback)
                    ? "cele mai populare cărți (cititorul nu are evaluări, modelul nu îl cunoaște)"
                    : "MatrixFactorization din note (metoda câștigătoare din experiment)"
            };
            return View(vm);
        }
    }
}
