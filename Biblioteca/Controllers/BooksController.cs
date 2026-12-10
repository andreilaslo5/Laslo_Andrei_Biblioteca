using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.ML;
using Biblioteca.Data;
using Biblioteca.Models;

namespace Biblioteca.Controllers
{
    public class BooksController : Controller
    {
        private readonly LibraryContext _context;
        private readonly DocumentIndex _index;     // Î9 · A1: indexul RAG urmează catalogul
        public BooksController(LibraryContext context, DocumentIndex index)
        {
            _context = context;
            _index = index;
        }

        // GET: Books
        public async Task<IActionResult> Index(string? sortOrder, string? currentFilter,
            string? searchString, int? pageNumber, int? genreId)                    // [V3] A0: filtru după gen
        {
            ViewData["CurrentSort"] = sortOrder;                                    // NOU
            ViewData["TitleSortParm"] = sortOrder == "title" ? "title_desc" : "title";
            ViewData["PriceSortParm"] = sortOrder == "price" ? "price_desc" : "price";
            ViewData["AuthorSortParm"] = sortOrder == "author" ? "author_desc" : "author";
            if (searchString != null) pageNumber = 1;                               // NOU
            else searchString = currentFilter;                                      // NOU
            ViewData["CurrentFilter"] = searchString;

            // [V3] A0: lista de genuri, cu opțiunea „Toate” (valoare goală) adăugată în view
            ViewData["GenreFilter"] = new SelectList(
                await _context.Genre.OrderBy(g => g.Name).ToListAsync(), "ID", "Name", genreId);
            ViewData["CurrentGenre"] = genreId;

            var books = _context.Book.AsQueryable();
            if (!string.IsNullOrEmpty(searchString))
                books = books.Where(b => b.Title.Contains(searchString));
            if (genreId != null)
                books = books.Where(b => b.GenreID == genreId);

            books = sortOrder switch
            {
                "title" => books.OrderBy(b => b.Title),
                "title_desc" => books.OrderByDescending(b => b.Title),
                "price" => books.OrderBy(b => b.Price),
                "price_desc" => books.OrderByDescending(b => b.Price),
                "author" => books.OrderBy(b => b.Author!.LastName).ThenBy(b => b.Author!.FirstName),
                "author_desc" => books.OrderByDescending(b => b.Author!.LastName).ThenByDescending(b => b.Author!.FirstName),
                _ => books.OrderByDescending(b => b.Year).ThenBy(b => b.Title) // [V2] B0: an, descrescător
            };

            var rows = books
                .Select(b => new BookListItem(b.ID, b.Title,
                    b.Author != null ? b.Author.FirstName + " " + b.Author.LastName : "",
                    b.Genre != null ? b.Genre.Name : "",
                    b.Price, b.Orders.Count));                                      // fără ToListAsync

            const int pageSize = 4;                                                 // NOU · [V1] A0: 4 cărți pe pagină
            return View(await PaginatedList<BookListItem>.CreateAsync(rows, pageNumber ?? 1, pageSize)); // NOU
        }

        // GET: Books/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var book = await _context.Book
                .Include(b => b.Author)
                .Include(b => b.Genre)
                .Include(b => b.Orders).ThenInclude(o => o.Customer)
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.ID == id);
            if (book == null)
            {
                return NotFound();
            }

            return View(book);
        }

        // GET: Books/Create
        public IActionResult Create()
        {
            ViewData["AuthorID"] = new SelectList(_context.Author.OrderBy(a => a.LastName), "ID", "FullName");
            ViewData["GenreID"] = new SelectList(_context.Genre.OrderBy(g => g.Name), "ID", "Name");
            return View();
        }

        // POST: Books/Create
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("ID,Title,Year,Price,Description,AuthorID,GenreID")] Book book)
        {
            if (ModelState.IsValid)
            {
                _context.Add(book);
                await _context.SaveChangesAsync();
                await _index.IndexBookAsync(_context, book.ID);
                return RedirectToAction(nameof(Index));
            }
            ViewData["AuthorID"] = new SelectList(_context.Author.OrderBy(a => a.LastName), "ID", "FullName", book.AuthorID);
            ViewData["GenreID"] = new SelectList(_context.Genre.OrderBy(g => g.Name), "ID", "Name", book.GenreID);
            return View(book);
        }

        // Î5 · Misiunea 4: sugerarea genului din descriere
        public record SuggestGenreRequest(string Description);

        [HttpPost]
        public IActionResult SuggestGenre([FromBody] SuggestGenreRequest req,
            [FromServices] PredictionEnginePool<BookText, GenrePrediction> pool)
        {
            if (string.IsNullOrWhiteSpace(req.Description))
                return BadRequest("Descrierea este goală.");
            var p = pool.Predict("GenreClassifier", new BookText { Description = req.Description });
            return Json(new { genre = p.Genre, confidence = p.Score.Max() });
        }

        // GET: Books/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var book = await _context.Book.FindAsync(id);
            if (book == null)
            {
                return NotFound();
            }
            var vm = new BookEditViewModel
            {
                ID = book.ID,
                Title = book.Title,
                Year = book.Year,
                Price = book.Price,
                Description = book.Description,
                AuthorID = book.AuthorID,
                GenreID = book.GenreID
            };
            PopulateDropDowns(vm.AuthorID, vm.GenreID);
            return View(vm);
        }

        // POST: Books/Edit/5
        // Apărarea 2 · ViewModel: formularul poate trimite doar câmpurile din BookEditViewModel
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, BookEditViewModel vm)
        {
            if (id != vm.ID) return NotFound();
            if (!ModelState.IsValid)
            {
                PopulateDropDowns(vm.AuthorID, vm.GenreID);
                return View(vm);
            }

            var book = await _context.Book.FindAsync(id);
            if (book is null) return NotFound();

            book.Title = vm.Title; book.Price = vm.Price;
            book.AuthorID = vm.AuthorID; book.GenreID = vm.GenreID;
            book.Year = vm.Year; book.Description = vm.Description;
            await _context.SaveChangesAsync();
            await _index.IndexBookAsync(_context, book.ID);
            return RedirectToAction(nameof(Index));
        }

        private void PopulateDropDowns(int? authorId, int? genreId)
        {
            ViewData["AuthorID"] = new SelectList(_context.Author.OrderBy(a => a.LastName), "ID", "FullName", authorId);
            ViewData["GenreID"] = new SelectList(_context.Genre.OrderBy(g => g.Name), "ID", "Name", genreId);
        }

        // GET: Books/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var book = await _context.Book
                .Include(b => b.Author)
                .Include(b => b.Genre)
                .FirstOrDefaultAsync(m => m.ID == id);
            if (book == null)
            {
                return NotFound();
            }

            return View(book);
        }

        // POST: Books/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var book = await _context.Book.FindAsync(id);
            if (book != null)
            {
                _context.Book.Remove(book);
            }

            await _context.SaveChangesAsync();
            await _index.RemoveBookAsync(id);
            return RedirectToAction(nameof(Index));
        }

        private bool BookExists(int id)
        {
            return _context.Book.Any(e => e.ID == id);
        }
    }
}
