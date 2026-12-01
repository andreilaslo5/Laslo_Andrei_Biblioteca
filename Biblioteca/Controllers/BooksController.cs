using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Biblioteca.Data;
using Biblioteca.Models;

namespace Biblioteca.Controllers
{
    public class BooksController : Controller
    {
        private readonly LibraryContext _context;
        private readonly ILogger<BooksController> _logger;

        public BooksController(LibraryContext context, ILogger<BooksController> logger)
        {
            _context = context;
            _logger = logger;
        }

        // GET: Books?v=A|B|C|D  — aceeași pagină, patru moduri de încărcare a datelor
        public async Task<IActionResult> Index(string v = "D")
        {
            var sw = Stopwatch.StartNew();
            List<BookRow> rows;

            switch (v.ToUpperInvariant())
            {
                case "A":
                {
                    // ---------- A · fără Include ----------
                    var books = await _context.Book.ToListAsync();
                    rows = ToRows(books);
                    break;
                }
                case "B":
                {
                    // ---------- B · eager loading ----------
                    var books = await _context.Book
                        .Include(b => b.Author).Include(b => b.Orders)
                        .ToListAsync();
                    rows = ToRows(books);
                    break;
                }
                case "C":
                {
                    // ---------- C · încărcare explicită în buclă ----------
                    var books = await _context.Book.ToListAsync();
                    foreach (var b in books)
                    {
                        var e = _context.Entry(b);
                        await e.Reference(x => x.Author).LoadAsync();
                        await e.Collection(x => x.Orders).LoadAsync();
                    }
                    rows = ToRows(books);
                    break;
                }
                default:
                {
                    // ---------- D · proiecție ----------
                    rows = await _context.Book
                        .Select(b => new BookRow(b.Title,
                            b.Author!.FirstName + " " + b.Author.LastName,
                            b.Orders.Count))
                        .ToListAsync();
                    break;
                }
            }

            _logger.LogInformation("Index ({Variant}): {Ms} ms", v.ToUpperInvariant(), sw.ElapsedMilliseconds);
            ViewData["Variant"] = v.ToUpperInvariant();
            return View(rows);
        }

        private static List<BookRow> ToRows(List<Book> books) =>
            books.Select(b => new BookRow(b.Title,
                b.Author?.LastName ?? "(gol)", b.Orders.Count)).ToList();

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
            ViewData["AuthorID"] = new SelectList(_context.Author, "ID", "ID");
            ViewData["GenreID"] = new SelectList(_context.Genre, "ID", "ID");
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
                return RedirectToAction(nameof(Index));
            }
            ViewData["AuthorID"] = new SelectList(_context.Author, "ID", "ID", book.AuthorID);
            ViewData["GenreID"] = new SelectList(_context.Genre, "ID", "ID", book.GenreID);
            return View(book);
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
            ViewData["AuthorID"] = new SelectList(_context.Author, "ID", "ID", book.AuthorID);
            ViewData["GenreID"] = new SelectList(_context.Genre, "ID", "ID", book.GenreID);
            return View(book);
        }

        // POST: Books/Edit/5
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("ID,Title,Year,Price,Description,AuthorID,GenreID")] Book book)
        {
            if (id != book.ID)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(book);
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!BookExists(book.ID))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                return RedirectToAction(nameof(Index));
            }
            ViewData["AuthorID"] = new SelectList(_context.Author, "ID", "ID", book.AuthorID);
            ViewData["GenreID"] = new SelectList(_context.Genre, "ID", "ID", book.GenreID);
            return View(book);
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
            return RedirectToAction(nameof(Index));
        }

        private bool BookExists(int id)
        {
            return _context.Book.Any(e => e.ID == id);
        }
    }
}
