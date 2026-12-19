namespace HazelnutVeb.Models;

public class UsersManagementViewModel
{
    public List<User> Users { get; set; } = new();
    public List<RoleSummaryViewModel> Roles { get; set; } = new();
}

public class RoleSummaryViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsSystemRole { get; set; }
    public int UserCount { get; set; }
    public List<AppPermission> Permissions { get; set; } = new();
}

public class RoleEditViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsSystemRole { get; set; }
    public List<string> SelectedPermissions { get; set; } = new();
    public List<AppPermission> AvailablePermissions { get; set; } = new();
}
