namespace Routa.DTOs;

public record RegisterRequestDto(string Email, string Password, string? PhoneNumber, string? Location);
public record LoginRequestDto(string Email, string Password);
public record AuthResponseDto(string Token);
public record UserProfileDto(string Email, string? PhoneNumber, string? Location);
public record UpdateProfileRequestDto(string? PhoneNumber, string? Location);
public record ChangePasswordRequestDto(string CurrentPassword, string NewPassword);
public record ForgotPasswordRequestDto(string Email);
public record VerifyResetCodeRequestDto(string Email, string Code);
public record ResetPasswordRequestDto(string Email, string Code, string NewPassword);
