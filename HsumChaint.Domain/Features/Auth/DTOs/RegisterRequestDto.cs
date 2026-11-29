namespace HsumChaint.Domain.Features.Auth.DTOs;

public class RegisterMonkRequestDto
{
    public string Name { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string Password { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? ContactPhoneNumber { get; set; }
    public string MonasteryName { get; set; } = string.Empty;
    public string MonasteryAddress { get; set; } = string.Empty;
    public string Otp { get; set; } = string.Empty;
}

public class RegisterDonorRequestDto
{
    public string Name { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string Password { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? ContactPhoneNumber { get; set; }
    public string Otp { get; set; } = string.Empty;
}

public class AdminCreateUserRequestDto
{
    public string Name { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string Password { get; set; } = string.Empty;
    public int RoleId { get; set; }
    public string? Email { get; set; }
    public string? ContactPhoneNumber { get; set; }
    public string? MonasteryName { get; set; }
    public string? MonasteryAddress { get; set; }
}
