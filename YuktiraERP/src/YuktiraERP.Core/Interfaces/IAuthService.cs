using YuktiraERP.Core.Domain.Common;

namespace YuktiraERP.Core.Interfaces;

public class LoginRequest
{
    public string ClientNumber { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string Language { get; set; } = "EN";
    public string System { get; set; } = "DEV";
    public string? MfaCode { get; set; }
}

public class MfaSetupResult
{
    public string Secret { get; set; } = "";
    public string OtpAuthUri { get; set; } = "";
    public bool Enabled { get; set; }
}

public class LoginResponse
{
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public bool MustChangePassword { get; set; }
    public UserProfile UserProfile { get; set; } = new();
}

public class UserProfile
{
    public Guid UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string Language { get; set; } = "EN";
    public Guid? TenantId { get; set; }
    public bool IsSuperUser { get; set; }
    public List<string> Permissions { get; set; } = new();
}

public interface IAuthService
{
    Task<LoginResponse> LoginAsync(LoginRequest request, string ipAddress, string deviceInfo);
    Task<LoginResponse> ImpersonateAsync(Guid actorUserId, Guid targetUserId);
    Task LogoutAsync(Guid userId);
    Task<LoginResponse> RefreshTokenAsync(string refreshToken);
    Task<UserProfile> GetUserProfileAsync(Guid userId, Guid? tenantId);
    Task<List<string>> GetUserPermissionsAsync(Guid userId, Guid? tenantId);
    Task<bool> ValidateTokenAsync(string token);
    Task<MfaSetupResult> SetupMfaAsync(Guid userId);
    Task<bool> VerifyAndEnableMfaAsync(Guid userId, string code);
    Task DisableMfaAsync(Guid userId, string code);
    Task ChangePasswordAsync(Guid userId, string currentPassword, string newPassword);
}
