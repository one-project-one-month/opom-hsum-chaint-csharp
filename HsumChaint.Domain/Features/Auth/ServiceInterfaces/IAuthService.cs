using System.Threading.Tasks;
using HsumChaint.Domain.Features.Auth.DTOs;
using HsumChaint.Shared;

namespace HsumChaint.Domain.Features.Auth.ServiceInterfaces;

public interface IAuthService
{
    Task<Result<LoginResponseDto>> Login(LoginRequestDto reqModel);
    Task<Result<LoginResponseDto>> RegisterMonk(RegisterMonkRequestDto reqModel);
    Task<Result<LoginResponseDto>> RegisterDonor(RegisterDonorRequestDto reqModel);
    Task<Result<LoginResponseDto>> AdminCreateUser(AdminCreateUserRequestDto reqModel);
    Task<Result<LoginResponseDto>> RefreshTokens(RefreshTokenRequestDto request);
    Task<Result> ResetPassword(ResetPasswordRequestDto request);
    Task<Result> ChangePassword(int userId, ChangePasswordRequestDto request);
    Task<Result> Logout(int? userId, string? refreshToken);
}
