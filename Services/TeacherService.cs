using Auth.Data;
using Auth.Model.DTOs.Teachers;
using Auth.Model.Entities;
using Auth.Services.Interfaces;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Auth.Services
{
    public class TeacherService : ITeacherService
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<TeacherService> _logger;
        private readonly PasswordLinkService _passwordLinks;

        public TeacherService(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            ILogger<TeacherService> logger,
            PasswordLinkService passwordLinks)
        {
            _context = context;
            _userManager = userManager;
            _logger = logger;
            _passwordLinks = passwordLinks;
        }

        public async Task<IActionResult> RegisterTeacher(CreateTeacherDto teacherDto)
        {
            if (teacherDto == null)
                return new BadRequestObjectResult("Invalid teacher data.");

            // Check duplicate email
            var existingUser = await _userManager.FindByEmailAsync(teacherDto.Email);
            if (existingUser != null)
                return new BadRequestObjectResult(new { message = "A user with this email already exists." });

            // Check duplicate CNIC
            var cnicExists = await _context.Teachers.AnyAsync(t => t.CNIC == teacherDto.CNIC);
            if (cnicExists)
                return new BadRequestObjectResult(new { message = "A teacher with this CNIC already exists." });

            if (await _context.Teachers.AnyAsync(t => t.IdentificationNumber == teacherDto.IdentificationNumber))
                return new BadRequestObjectResult(new { message = "A teacher with this identification number already exists." });

            if (!await IsActiveDepartmentAsync(teacherDto.DepartmentId))
                return new BadRequestObjectResult("Choose a valid, active department.");

            var user = new ApplicationUser
            {
                UserName = teacherDto.Email,
                Email = teacherDto.Email,
                FullName = teacherDto.FullName,
                PhoneNumber = teacherDto.PhoneNumber
            };

            // Generate a random temp password instead of using CNIC (CNIC is not a secret)
            var tempPassword = PasswordLinkService.NewPassword();

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var createResult = await _userManager.CreateAsync(user, tempPassword);
                if (!createResult.Succeeded)
                {
                    await transaction.RollbackAsync();
                    return new BadRequestObjectResult(createResult.Errors.Select(e => e.Description));
                }

                var roleResult = await _userManager.AddToRoleAsync(user, "Teacher");
                if (!roleResult.Succeeded)
                {
                    await transaction.RollbackAsync();
                    await _userManager.DeleteAsync(user);
                    return new BadRequestObjectResult(roleResult.Errors.Select(e => e.Description));
                }

                var teacher = new Teacher
                {
                    UserId = user.Id,
                    CNIC = teacherDto.CNIC,
                    PhoneNumber = teacherDto.PhoneNumber,
                    WhatsAppNumber = teacherDto.WhatsAppNumber,
                    PhotoUrl = teacherDto.PhotoUrl,
                    Qualification = teacherDto.Qualification,
                    IdentificationNumber = teacherDto.IdentificationNumber,
                    DepartmentId = teacherDto.DepartmentId,
                    DateOfBirth = teacherDto.DateOfBirth,
                    HireDate = teacherDto.HireDate,
                    Address = teacherDto.Address,
                    Salary = teacherDto.Salary,
                    IsActive = teacherDto.IsActive
                };

                await _context.Teachers.AddAsync(teacher);
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                var emailSent = await _passwordLinks.SendAsync(user, firstTime: true);
                return new OkObjectResult(new
                {
                    Message = "Teacher registered successfully.",
                    UserId = user.Id,
                    UserEmail = user.Email,
                    EmailSent = emailSent
                });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                await _userManager.DeleteAsync(user); // cleanup outside the DB transaction (Identity store)
                _logger.LogError(ex, "Failed to register teacher with email {Email}", teacherDto.Email);

                return new BadRequestObjectResult("Teacher registration failed. Please try again.");
            }
        }

        public async Task<IActionResult> UpdateTeacherDetails(TeacherDetailDto teacherDto)
        {
            
            var teacher = await _context.Teachers
                .Include(t => t.User)
                .FirstOrDefaultAsync(t => t.User.Email == teacherDto.Email);

            if (teacher == null)
                return new BadRequestObjectResult("Teacher doesn't exist.");

            // Keeping the current department is allowed even if it was deactivated since
            if (!teacherDto.DepartmentId.HasValue
                || (teacherDto.DepartmentId != teacher.DepartmentId && !await IsActiveDepartmentAsync(teacherDto.DepartmentId.Value)))
                return new BadRequestObjectResult("Choose a valid, active department.");

            teacher.Address = teacherDto.Address;
            teacher.IsActive = teacherDto.IsActive;
            teacher.CNIC = teacherDto.CNIC;
            teacher.PhoneNumber = teacherDto.PhoneNumber;
            teacher.WhatsAppNumber = teacherDto.WhatsAppNumber;
            if (!string.IsNullOrWhiteSpace(teacherDto.PhotoUrl)) teacher.PhotoUrl = teacherDto.PhotoUrl;
            teacher.User.PhoneNumber = teacherDto.PhoneNumber;
            teacher.DateOfBirth = teacherDto.DateOfBirth;
            teacher.DepartmentId = teacherDto.DepartmentId;
            teacher.Salary = teacherDto.Salary;
            teacher.HireDate = teacherDto.HireDate;
            teacher.IdentificationNumber = teacherDto.IdentificationNumber;
            teacher.Qualification = teacherDto.Qualification;
            teacher.User.FullName = teacherDto.Fullname;
            

            try
            {
                await _context.SaveChangesAsync();
                return new OkObjectResult(new
                {
                    Message = "Teacher details updated successfully.",
                    TeacherId = teacher.User.Id
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to update teacher with email {Email}", teacherDto.Email);
                return new BadRequestObjectResult("Failed to update teacher details. Please try again.");
            }
        }

        public async Task<List<TeacherDetailDto>> GetAllTechers()
        {
            var teachers = await _context.Teachers
                .Include(t => t.User)
                .Include(t => t.Department)
                .Include(t => t.TeacherAssignments)
                    .ThenInclude(a => a.Section)
                .Include(t => t.TeacherAssignments)
                    .ThenInclude(a => a.Course)
                .ToListAsync();

            var result = new List<TeacherDetailDto>();
            foreach (var t in teachers)
            {
                var activeAssignments = (t.TeacherAssignments ?? Enumerable.Empty<TeacherSectionCourse>())
                    .Where(a => a.IsActive && a.Section != null && a.Course != null)
                    .ToList();

                var roles = t.User != null
                    ? await _userManager.GetRolesAsync(t.User)
                    : Array.Empty<string>();
                var role = roles.Contains("HOD", StringComparer.OrdinalIgnoreCase)
                    ? "HOD"
                    : roles.FirstOrDefault() ?? "Teacher";

                result.Add(new TeacherDetailDto
                {
                    Teacher_id = t.Teacher_Id,
                    Address = t.Address,
                    Fullname = t.User.FullName,
                    IsActive = t.IsActive,
                    CNIC = t.CNIC,
                    PhoneNumber = t.PhoneNumber,
                    WhatsAppNumber = t.WhatsAppNumber,
                    PhotoUrl = t.PhotoUrl,
                    DateOfBirth = t.DateOfBirth,
                    DepartmentId = t.DepartmentId,
                    Department = t.Department?.Name ?? string.Empty,
                    Salary = t.Salary,
                    Email = t.User.Email,
                    HireDate = t.HireDate,
                    IdentificationNumber = t.IdentificationNumber,
                    Qualification = t.Qualification,
                    Role = role,
                    AssignedSections = activeAssignments
                        .Select(a => $"{a.Section.IntermediateClass} - {a.Section.SectionName}")
                        .Distinct()
                        .OrderBy(s => s)
                        .ToList(),
                    AssignedCourses = activeAssignments
                        .Select(a => a.Course.CourseName)
                        .Distinct()
                        .OrderBy(c => c)
                        .ToList(),
                    Assignments = activeAssignments
                        .Select(a => $"{a.Course.CourseName} · {a.Section.IntermediateClass} - {a.Section.SectionName}")
                        .Distinct()
                        .OrderBy(a => a)
                        .ToList()
                });
            }

            return result;
        }

        public async Task<IActionResult> DeleteTeacher(Guid teacherId)
        {
            // Find teacher
            var teacher = await _context.Teachers
                .FirstOrDefaultAsync(t => t.Teacher_Id == teacherId);

            if (teacher == null)
            {
                return new BadRequestObjectResult("Teacher Not Found");
            }

            // Find associated Identity user
            var user = await _userManager.FindByIdAsync(teacher.UserId);

            if (user == null)
            {
                return new BadRequestObjectResult("Associated user not found");
            }

            // Mark teacher as inactive
            teacher.IsActive = false;

            // Disable Identity login
            user.LockoutEnabled = true;
            user.LockoutEnd = DateTimeOffset.UtcNow.AddYears(100);

            // remove teacher role
            await _userManager.RemoveFromRoleAsync(user, "Teacher");

            await _context.SaveChangesAsync();

            return new OkObjectResult(new
            {
                message = "Teacher has been deactivated successfully."
            });
        }

        public async Task<Teacher> GetTeacherByID(Guid teacher_id)
        {
            return await _context.Teachers.Include(t => t.User).Include(t => t.Department).FirstOrDefaultAsync(t => t.Teacher_Id == teacher_id);
         

       
        }

        // restore teacher
        public async Task<bool> RestoreTeacher(Guid teacherId)
        {
            var teacher = await _context.Teachers
                .Include(t => t.User)
                .FirstOrDefaultAsync(t => t.Teacher_Id == teacherId);

            if (teacher == null)
            {
                return false;
            }

            teacher.IsActive = true;
            teacher.User.LockoutEnabled = true;
            teacher.User.LockoutEnd = null;

            if (!await _userManager.IsInRoleAsync(teacher.User, "Teacher"))
            {
                var result = await _userManager.AddToRoleAsync(
                    teacher.User,
                    "Teacher"
                );

                if (!result.Succeeded)
                {
                    return false;
                }
            }

            await _context.SaveChangesAsync();

            return true;
        }

        public async Task<IActionResult> PromoteToHOD(Guid teacherId)
        {
            var teacher = await _context.Teachers
                .Include(t => t.User)
                .FirstOrDefaultAsync(t => t.Teacher_Id == teacherId);
            if (teacher == null)
            {
                return new BadRequestObjectResult("Teacher not found.");
            }
            // Check if the user is already an HOD
            if (await _userManager.IsInRoleAsync(teacher.User, "HOD"))
            {
                return new BadRequestObjectResult("Teacher is already an HOD.");
            }
            // Remove Teacher role and add HOD role
            var removeResult = await _userManager.RemoveFromRoleAsync(teacher.User, "Teacher");
            if (!removeResult.Succeeded)
            {
                return new BadRequestObjectResult("Failed to remove Teacher role.");
            }
            var addResult = await _userManager.AddToRoleAsync(teacher.User, "HOD");
            if (!addResult.Succeeded)
            {
                // Rollback: Add Teacher role back
                await _userManager.AddToRoleAsync(teacher.User, "Teacher");
                return new BadRequestObjectResult("Failed to promote to HOD.");
            }
            return new OkObjectResult(new
            {
                message = "Teacher promoted to HOD successfully."
            });
        }
        public async Task<IActionResult> DemoteToTeacher(Guid teacherId)
        {
            var teacher = await _context.Teachers.Include(t => t.User).FirstOrDefaultAsync(t => t.Teacher_Id == teacherId);
            if (teacher == null)
            {
                return new BadRequestObjectResult("Teacher not found.");
            }
            // check HOD rather than Teacher: startup seeding re-adds the Teacher role, so an HOD may hold both
            if(!await _userManager.IsInRoleAsync(teacher.User,"HOD"))
            {
                return new BadRequestObjectResult("Teacher is not an HOD.");
            }
            // remove HOD role:
            var issucceded = await _userManager.RemoveFromRoleAsync(teacher.User, "HOD");
            if(!issucceded.Succeeded)
            {
                return new BadRequestObjectResult("unable to change");
            }
            else
            {
                if (!await _userManager.IsInRoleAsync(teacher.User, "Teacher"))
                {
                    await _userManager.AddToRoleAsync(teacher.User, "Teacher");
                }
                return new OkObjectResult("Role has been updated to Teacher");
            }

            

             

        }
        private Task<bool> IsActiveDepartmentAsync(Guid departmentId)
        {
            return _context.Departments.AnyAsync(d => d.DepartmentId == departmentId && d.IsActive);
        }

        public async Task<IActionResult> SendPasswordReset(Guid teacherId)
        {
            var teacher = await _context.Teachers.Include(t => t.User).FirstOrDefaultAsync(t => t.Teacher_Id == teacherId);
            if (teacher?.User == null) return new NotFoundObjectResult(new { message = "Teacher not found." });
            var sent = await _passwordLinks.SendAsync(teacher.User, firstTime: false);
            return new OkObjectResult(new { emailSent = sent, message = sent ? "A reset link was sent." : "The email could not be sent." });
        }


        // export teacher
        public async Task<IActionResult> ExportTeachers()
        {
            var teacherDetails = await _context
                .Teachers
                .Include(t => t.User)
                .Include(t => t.Department)
                .Include(t => t.TeacherAssignments)
                    .ThenInclude(ta => ta.Section)
                .Include(t => t.TeacherAssignments)
                    .ThenInclude(ta => ta.Course)
                .ToListAsync();

            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Teacherdetails");

            // Headers
            worksheet.Cell(1, 1).Value = "Identification Number";
            worksheet.Cell(1, 2).Value = "FullName";
            worksheet.Cell(1, 3).Value = "Email";
            worksheet.Cell(1, 4).Value = "Department";
            worksheet.Cell(1, 5).Value = "CNIC";
            worksheet.Cell(1, 6).Value = "Address";
                worksheet.Cell(1, 7).Value = "Courses";
                worksheet.Cell(1, 8).Value = "Sections";


            // Data - one row per teacher
            for (int i = 0; i < teacherDetails.Count; i++)
            {
                var teacher = teacherDetails[i];
                var row = i + 2;

                var sections = teacher.TeacherAssignments != null
                    ? string.Join(", ", teacher.TeacherAssignments
                        .Where(a => a.Section != null)
                        .Select(a => $"{a.Section.IntermediateClass} - {a.Section.SectionName}")
                        .Distinct())
                    : string.Empty;

                var courses = teacher.TeacherAssignments != null
                    ? string.Join(", ", teacher.TeacherAssignments
                        .Where(a => a.Course != null)
                        .Select(a => a.Course.CourseName)
                        .Distinct())
                    : string.Empty;

                worksheet.Cell(row, 1).Value = teacher.IdentificationNumber;
                worksheet.Cell(row, 2).Value = teacher.User.FullName;
                worksheet.Cell(row, 3).Value = teacher.User.Email;
                worksheet.Cell(row, 4).Value = teacher.Department?.Name ?? string.Empty;
                worksheet.Cell(row, 5).Value = teacher.CNIC;
                worksheet.Cell(row, 6).Value = teacher.Address;
                worksheet.Cell(row, 7).Value = courses;
                worksheet.Cell(row, 8).Value = sections;
            }
            // Format headers
            worksheet.Row(1).Style.Font.Bold = true;

            worksheet.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            stream.Position = 0;
            var content = stream.ToArray();
            var contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            var fileName = "TeacherList.xlsx";

            return new Microsoft.AspNetCore.Mvc.FileContentResult(content, contentType)
            {
                FileDownloadName = fileName
            };
        }


    }
}
