using System.ComponentModel.DataAnnotations;

namespace HazelnutVeb.Models;

public class AppPermission
{
    public int Id { get; set; }

    [Required, StringLength(120)]
    public string Key { get; set; } = string.Empty;

    [Required, StringLength(150)]
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }
    public ICollection<RolePermission> RolePermissions { get; set; } = new List<RolePermission>();
}
