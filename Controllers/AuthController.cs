    using Auth.Data;
    using Auth.Model.DTOs;
    using Auth.Model.DTOs.AuthApi.Models.Dtos;
    using Auth.Model.Entities;
    using Auth.Services;
    using Auth.Services.Interfaces;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Identity;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.EntityFrameworkCore;
    using Org.BouncyCastle.Crypto.Generators;
    using System.Security.Claims;
    namespace Auth.Controllers
    {
        [ApiController]
        [Route("api/auth")]
        [Authorize]
        public class AuthController : ControllerBase
        {
            private readonly UserManager<ApplicationUser> _userManager;
            private readonly IEmailService _emailService;
            private readonly SignInManager<ApplicationUser> _signInManager;
            private readonly ITokenService _tokenService;
            private readonly ApplicationDbContext _db;
            private readonly IConfiguration _configuration;

            public AuthController(UserManager<ApplicationUser> userManager, ITokenService tokenService, ApplicationDbContext db, SignInManager<ApplicationUser> signInManager, IEmailService emailService, IConfiguration configuration)
            {
                _userManager = userManager;
                _tokenService = tokenService;
                _db = db;
                _signInManager = signInManager;
                _emailService = emailService;
                _configuration = configuration;
            }

            [HttpPost("register")]
            [AllowAnonymous]
            public async Task<IActionResult> Register(RegisterDto dto)
            {
                var existingUser = await _userManager.FindByEmailAsync(dto.Email);

                if (existingUser != null)
                {
                    return BadRequest(new
                    {
                        message = "Email is already registered."
                    });
                }
                var user = new ApplicationUser { UserName = dto.Email, Email = dto.Email, FullName = dto.FullName };
                var result = await _userManager.CreateAsync(user, dto.Password);

                if (!result.Succeeded)
                    return BadRequest(result.Errors);

                await _userManager.AddToRoleAsync(user, "Student"); // default role
                return Ok(new { message = "Registered successfully" });
            }

            [HttpPost("login")]
            [AllowAnonymous]
            public async Task<IActionResult> Login(LoginDto dto)
            {
                if (string.IsNullOrWhiteSpace(dto.LoginId))
                {
                    return Unauthorized(new { message = "Invalid credentials" });
                }

                var user = await FindUserByLoginIdAsync(dto.LoginId);
                if (user == null)
                {
                    return Unauthorized(new { message = "Invalid credentials" });
                }

                var result = await _signInManager.CheckPasswordSignInAsync(
                    user,
                    dto.Password,
                    lockoutOnFailure: true
                );

                if (!result.Succeeded)
                {
                    return Unauthorized(new { message = "Invalid credentials" });
                }

                // Checked after the password so account status isn't revealed to someone guessing
                if (await IsInactiveStudentAsync(user.Id))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = "Your student account is inactive. Please contact the campus administration." });
                }

                var accessToken = await _tokenService.GenerateAccessToken(user, _userManager);
                var refreshToken = _tokenService.GenerateRefreshToken();
                var roles = await _userManager.GetRolesAsync(user);

                _db.RefreshTokens.Add(new RefreshToken
                {
                    Token = refreshToken,
                    UserId = user.Id,
                    ExpiresAt = DateTime.UtcNow.AddDays(7)
                });
                await _db.SaveChangesAsync();

                Response.Cookies.Append("refreshToken", refreshToken, new CookieOptions
                {
                    HttpOnly = true,
                    Secure = true,
                    SameSite = SameSiteMode.None,
                    Expires = DateTime.UtcNow.AddDays(7)
                });

                var isMobile = IsMobileClient();
                return Ok(new AuthResponseDto
                {
                    AccessToken = accessToken,
                    AccessTokenExpiresAt = DateTime.UtcNow.AddMinutes(30), // Match your JWT expiry
                    User = new UserDto
                    {
                        Id = user.Id,
                        FullName = user.FullName,
                        Email = user.Email,
                        Roles= roles.ToList()
                    },
                    RefreshToken = isMobile ? refreshToken : null,
                    RefreshTokenExpiresAt = isMobile ? DateTime.UtcNow.AddDays(7) : null
                });
            }

            [HttpPost("refresh")]
            [AllowAnonymous]
            public async Task<IActionResult> Refresh([FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] RefreshTokenRequestDto? body)
            {
                // Browsers send the httpOnly cookie; mobile apps send the token in the body
                var fromCookie = Request.Cookies["refreshToken"];
                var refreshToken = string.IsNullOrEmpty(fromCookie) ? body?.RefreshToken : fromCookie;
                if (string.IsNullOrEmpty(refreshToken)) return Unauthorized();

                var storedToken = await _db.RefreshTokens
                    .Include(rt => rt.User)
                    .FirstOrDefaultAsync(rt => rt.Token == refreshToken && !rt.IsRevoked);

                if (storedToken == null || storedToken.ExpiresAt < DateTime.UtcNow)
                    return Unauthorized();

                // Deactivated accounts (locked-out staff, inactive students) get no new tokens
                if (await _userManager.IsLockedOutAsync(storedToken.User) || await IsInactiveStudentAsync(storedToken.UserId))
                    return Unauthorized();

                var newAccessToken = await _tokenService.GenerateAccessToken(storedToken.User, _userManager);

                if (string.IsNullOrEmpty(fromCookie))
                {
                    // Mobile: slide the expiry so a student who opens the app at least weekly stays signed in.
                    // The token itself is kept (not rotated) so a background refresh can't race the foreground one.
                    storedToken.ExpiresAt = DateTime.UtcNow.AddDays(7);
                    await _db.SaveChangesAsync();
                }

                var roles = await _userManager.GetRolesAsync(storedToken.User);
                return Ok(new AuthResponseDto
                {
                    AccessToken = newAccessToken,
                    AccessTokenExpiresAt = DateTime.UtcNow.AddMinutes(30),
                    User = new UserDto
                    {
                        Id = storedToken.User.Id,
                        FullName = storedToken.User.FullName,
                        Email = storedToken.User.Email,
                        Roles = roles.ToList()
                    },
                    RefreshToken = string.IsNullOrEmpty(fromCookie) ? storedToken.Token : null,
                    RefreshTokenExpiresAt = string.IsNullOrEmpty(fromCookie) ? storedToken.ExpiresAt : null
                });
            }

            [HttpPost("logout")]
            [Authorize]
            public async Task<IActionResult> Logout([FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] RefreshTokenRequestDto? body)
            {
                var fromCookie = Request.Cookies["refreshToken"];
                var refreshToken = string.IsNullOrEmpty(fromCookie) ? body?.RefreshToken : fromCookie;
                var stored = await _db.RefreshTokens.FirstOrDefaultAsync(rt => rt.Token == refreshToken);
                if (stored != null)
                {
                    stored.IsRevoked = true;
                    await _db.SaveChangesAsync();
                }
                Response.Cookies.Delete("refreshToken");
                return Ok(new { message = "Logged out" });
            }


            [HttpPost("change-password")]
            [Authorize]
        
            public async Task<IActionResult> ChangePassword(ChangePasswordDto dto)
            {
                // get user Id
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                var user = await _userManager.FindByIdAsync(userId);
                if (user == null)
                {
                    return Unauthorized();
                }
                var result = await _userManager.ChangePasswordAsync(user, dto.CurrentPassword, dto.NewPasword);
                if(result.Succeeded)
                {
                    return Ok(new { message = "Password changed successfully" });
                }
                else
                {
                    return BadRequest(result.Errors);
                }


            }
            [HttpPost("send-reset-code")]
            [AllowAnonymous]
            public Task<IActionResult> SendResetCode([FromBody] SendCodeRequestDTO request) => SendResetLink(request);

            [HttpPost("send-reset-link")]
            [AllowAnonymous]
            public async Task<IActionResult> SendResetLink([FromBody] SendCodeRequestDTO request)
            {
                const string sent = "A link has been sent to your email.";
                var user = await _userManager.FindByEmailAsync(request.Email);
                if (user == null || string.IsNullOrWhiteSpace(user.Email))
                {
                    return Ok(new { message = sent });
                }

                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                var publicUrl = _configuration["App:PublicUrl"] ?? "http://localhost:3000";
                var link = $"{publicUrl.TrimEnd('/')}/reset-password?email={Uri.EscapeDataString(user.Email)}&token={Uri.EscapeDataString(token)}";
                var htmlMessage = $@"
                <div style='font-family: Arial, sans-serif; max-width: 500px; margin: 0 auto; padding: 20px; border: 1px solid #e2e8f0; border-radius: 8px;'>
                    <h3 style='color: #11633A; margin-bottom: 5px;'>TCF Campus password reset</h3>
                    <p style='color: #4A5568; font-size: 14px;'>Use the link below to choose a new password. It stays active for 1 hour.</p>
                    <p style='margin: 20px 0;'><a href='{link}' style='color: #16834A;'>Reset your password</a></p>
                    <p style='color: #718096; font-size: 12px;'>If you did not request this change, you can ignore this email.</p>
                </div>";

                try
                {
                    await _emailService.SendEmailAsync(user.Email, "Reset your TCF Campus password", htmlMessage);
                }
                catch
                {
                    // The response stays the same so an unknown address is not distinguishable from a sent link.
                }

                return Ok(new { message = sent });
            }

            [HttpPost("reset-password")]
            [AllowAnonymous]
            public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordLinkDto request)
            {
                var user = await _userManager.FindByEmailAsync(request.Email);
                if (user == null)
                {
                    return BadRequest(new { message = "This reset link is invalid or has expired." });
                }

                var result = await _userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
                if (!result.Succeeded)
                {
                    return BadRequest(new { message = string.Join(" ", result.Errors.Select(error => error.Description)) });
                }

                user.ResetCode = string.Empty;
                user.ResetCodeExpiry = null;
                await _userManager.UpdateAsync(user);
                return Ok(new { message = "Your password has been changed successfully. You can now log in." });
            }

            [HttpPost("verify-and-reset")]
            [AllowAnonymous]
            public async Task<IActionResult> VerifyAndReset([FromBody] VerifyAndResetRequestDTO request)
            {
                // 1. Fetch user by email using UserManager
                var user = await _userManager.FindByEmailAsync(request.Email);
                if (user == null) return NotFound("User not found.");

                // 2. Validate your custom 6-digit code matches and hasn't expired
                if (user.ResetCode != request.VerificationCode || user.ResetCodeExpiry < DateTime.UtcNow)
                {
                    return BadRequest("The code is incorrect or has expired.");
                }

                // 3. Generate an internal Identity token to satisfy the ResetPasswordAsync signature
                var identityResetToken = await _userManager.GeneratePasswordResetTokenAsync(user);

                // 4. Reset the password (this automatically validates strength, hashes it, and saves it)
                var result = await _userManager.ResetPasswordAsync(user, identityResetToken, request.NewPassword);

                if (!result.Succeeded)
                {
                    return BadRequest(new { message = string.Join(" ", result.Errors.Select(error => error.Description)) });
                }

                // 5. Clean up your temporary custom code fields
                user.ResetCode = string.Empty;
                user.ResetCodeExpiry = null;
                await _userManager.UpdateAsync(user); // Save the cleared code fields

                return Ok("Your password has been changed successfully. You can now log in.");
            }

        [HttpGet("test")]
        public IActionResult Test() => Ok("Server is alive");

        private Task<bool> IsInactiveStudentAsync(string userId) =>
            _db.Students.AnyAsync(s => s.UserId == userId && !s.IsActive);

        private async Task<ApplicationUser?> FindUserByLoginIdAsync(string loginId)
        {
            if (loginId.Contains('@'))
            {
                return await _userManager.FindByEmailAsync(loginId);
            }

            var studentUserId = await _db.Students.Where(s => s.StudentCode == loginId).Select(s => s.UserId).FirstOrDefaultAsync();
            if (!string.IsNullOrEmpty(studentUserId))
            {
                return await _userManager.FindByIdAsync(studentUserId);
            }

            var teacherUserId = await _db.Teachers.Where(t => t.IdentificationNumber == loginId).Select(t => t.UserId).FirstOrDefaultAsync();
            if (!string.IsNullOrEmpty(teacherUserId))
            {
                return await _userManager.FindByIdAsync(teacherUserId);
            }

            return null;
        }

        /// <summary>Mobile apps can't keep the httpOnly refresh cookie, so they opt in to receiving the token in the body.</summary>
        private bool IsMobileClient() =>
            string.Equals(Request.Headers["X-Client-Type"], "mobile", StringComparison.OrdinalIgnoreCase);
    }

    public class RefreshTokenRequestDto
    {
        public string? RefreshToken { get; set; }
    }

    }
