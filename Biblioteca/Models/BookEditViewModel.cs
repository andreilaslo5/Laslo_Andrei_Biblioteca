using System.ComponentModel.DataAnnotations;

namespace Biblioteca.Models
{
    public class BookEditViewModel
    {
        public int ID { get; set; }

        [Required, StringLength(200)]
        public string Title { get; set; } = "";

        [Range(1.0, 10000.0)]
        public decimal Price { get; set; }

        public int? AuthorID { get; set; }
        public int? GenreID { get; set; }

        // Adăugate în ViewModel (nu scoase din formular), ca utilizatorul să le poată edita în continuare.
        // IsFeatured NU este aici, deci nu poate fi trimis prin formular.
        [Range(0, 2100)]
        public int Year { get; set; }

        public string? Description { get; set; }
    }
}
