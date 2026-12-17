using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Auth.Controllers
{
    [ApiController]
    [Route("api/uploads")]
    [Authorize]
    public class UploadsController : ControllerBase
    {
        private static readonly HashSet<string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "image/jpeg", "image/png"
        };

        [HttpPost("profile")]
        [RequestSizeLimit(2 * 1024 * 1024)]
        public async Task<IActionResult> UploadProfile(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest(new { message = "Choose a photo." });
            if (file.Length > 2 * 1024 * 1024)
                return BadRequest(new { message = "Photo must be 2 MB or smaller." });
            if (!AllowedTypes.Contains(file.ContentType))
                return BadRequest(new { message = "Photo must be a JPEG or PNG." });

            var extension = file.ContentType.Equals("image/png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
            var folder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads", "profiles");
            Directory.CreateDirectory(folder);
            var name = $"{Guid.NewGuid():N}{extension}";
            var path = Path.Combine(folder, name);
            await using (var stream = System.IO.File.Create(path))
            {
                await file.CopyToAsync(stream);
            }

            return Ok(new { url = $"/uploads/profiles/{name}" });
        }
    }
}
