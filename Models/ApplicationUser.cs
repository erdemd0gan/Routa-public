using Microsoft.AspNetCore.Identity;

namespace Routa.Models;

public class ApplicationUser : IdentityUser
{
    public string? Location { get; set; }
}


