using Auth.Model.Entities;
using Auth.Services.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace Auth.Services
{
    public class PasswordLinkService
    {
        private readonly UserManager<ApplicationUser> _users;
        private readonly IEmailService _email;
        private readonly IConfiguration _configuration;

        public PasswordLinkService(UserManager<ApplicationUser> users, IEmailService email, IConfiguration configuration)
        {
            _users = users;
            _email = email;
            _configuration = configuration;
        }

        public static string NewPassword()
        {
            return $"Aa1{Guid.NewGuid():N}";
        }

        public async Task<bool> SendAsync(ApplicationUser user, bool firstTime)
        {
            if (string.IsNullOrWhiteSpace(user.Email)) return false;

            var token = await _users.GeneratePasswordResetTokenAsync(user);
            var publicUrl = _configuration["App:PublicUrl"] ?? "http://localhost:3000";
            var link = $"{publicUrl.TrimEnd('/')}/reset-password?email={Uri.EscapeDataString(user.Email)}&token={Uri.EscapeDataString(token)}";
            var title = firstTime ? "Set your TCF Campus password" : "Reset your TCF Campus password";
            var intro = firstTime
                ? "Your TCF Campus account is ready. Use the link below to choose your password. It stays active for 1 hour."
                : "Use the link below to choose a new password. It stays active for 1 hour.";
            var html = $@"
                <div style='font-family: Arial, sans-serif; max-width: 500px; margin: 0 auto; padding: 20px; border: 1px solid #e2e8f0; border-radius: 8px;'>
                    <h3 style='color: #11633A; margin-bottom: 5px;'>{title}</h3>
                    <p style='color: #4A5568; font-size: 14px;'>{intro}</p>
                    <p style='margin: 20px 0;'><a href='{link}' style='color: #16834A;'>{(firstTime ? "Set your password" : "Reset your password")}</a></p>
                    <p style='color: #718096; font-size: 12px;'>If you did not expect this message, you can ignore this email.</p>
                </div>";

            try
            {
                await _email.SendEmailAsync(user.Email, title, html);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
