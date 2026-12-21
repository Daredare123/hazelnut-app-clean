using System.ComponentModel.DataAnnotations;

namespace HazelnutVeb.Models;

public class UpdateProfileNameViewModel
{
    [Required(ErrorMessage = "Внеси име и презиме.")]
    [StringLength(80, MinimumLength = 2, ErrorMessage = "Името треба да има од 2 до 80 карактери.")]
    [Display(Name = "Име и презиме")]
    public string FullName { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}
