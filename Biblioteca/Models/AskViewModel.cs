using System.ComponentModel.DataAnnotations;

namespace Biblioteca.Models
{
    // Î9 · A2: pagina „Întreabă regulamentul”
    public class AskViewModel
    {
        [Display(Name = "Întrebarea")]
        public string Question { get; set; } = "";

        public string? Answer { get; set; }

        public List<DocumentHit> Sources { get; set; } = [];

        public long Milliseconds { get; set; }
    }
}
