namespace QuotesApi.Models;

// An account that can log in at POST /api/auth/login.
public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;

    // BCrypt hash of the password, never the password itself. BCrypt is deliberately slow
    // and adds a random "salt", so leaked hashes are very hard to crack.
    public string PasswordHash { get; set; } = string.Empty;
}
