using System.Linq.Expressions;
using Auth.Data;
using Auth.Model.DTOs.Student;
using Auth.Model.Entities;
using Auth.Services.Interfaces;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Services
{
    public class StudentService : IStudentService
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly PasswordLinkService _passwordLinks;

        public StudentService(ApplicationDbContext applicationDbContext, UserManager<ApplicationUser> userManager, PasswordLinkService passwordLinks)
        {
            _context = applicationDbContext;
            _userManager = userManager;
            _passwordLinks = passwordLinks;
        }

        /// <summary>Single projection used by every read so all endpoints return the same student shape.</summary>
        private static readonly Expression<Func<Student, StudentDto>> ToDto = s => new StudentDto
        {
            StudentId = s.StudentId,
            UserId = s.UserId,
            StudentCode = s.StudentCode,
            FullName = s.User.FullName,
            Email = s.User.Email,
            PhoneNumber = s.User.PhoneNumber,
            WhatsAppNumber = s.WhatsAppNumber,
            PhotoUrl = s.PhotoUrl,
            IsAlumni = s.IsAlumni,
            DateOfBirth = s.DateOfBirth,
            EnrollmentDate = s.EnrollmentDate,
            CNIC = s.CNIC,
            DepartmentId = s.DepartmentId,
            Department = s.Department != null ? s.Department.Name : string.Empty,
            CohortId = s.CohortId,
            Cohort = s.Cohort != null ? s.Cohort.Name : string.Empty,
            CampusId = s.CampusId,
            Campus = s.Campus != null ? s.Campus.Name : string.Empty,
            MajorSubject = s.MajorSubject,
            Gender = s.Gender,
            FatherName = s.FatherName,
            IsActive = s.IsActive,
            SectionId = s.StudentEnrollments
                .Where(e => e.IsActive)
                .Select(e => (Guid?)e.SectionId)
                .FirstOrDefault(),
            Section = s.StudentEnrollments
                .Where(e => e.IsActive && e.EnrolledSection != null)
                .Select(e => e.EnrolledSection!.IntermediateClass + " - " + e.EnrolledSection.SectionName)
                .FirstOrDefault() ?? string.Empty
        };

        public async Task<IActionResult> CreateStudent(StudentCreateDto studentCreateDto)
        {
            if (studentCreateDto == null || string.IsNullOrWhiteSpace(studentCreateDto.Email))
                return new BadRequestObjectResult("Email is required.");

            var exists = await _context.Students
                .Include(s => s.User)
                .FirstOrDefaultAsync(f => f.User != null && f.User.Email == studentCreateDto.Email);

            if (exists != null || await _userManager.FindByEmailAsync(studentCreateDto.Email) != null)
                return new ConflictObjectResult(new { message = "A student with this email already exists." });

            var sectionExists = await _context.Sections.AnyAsync(s => s.SectionId == studentCreateDto.SectionId);
            if (!sectionExists)
                return new BadRequestObjectResult(new { message = "Section does not exist." });

            if (!await IsActiveDepartmentAsync(studentCreateDto.DepartmentId))
                return new BadRequestObjectResult("Choose a valid, active department.");

            var profileError = await ValidateProfileAsync(studentCreateDto, null);
            if (profileError != null)
                return profileError;

            var strategy = _context.Database.CreateExecutionStrategy();

            return await strategy.ExecuteAsync<IActionResult>(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync();

                try
                {
                    var applicationUser = new ApplicationUser
                    {
                        UserName = studentCreateDto.Email,
                        Email = studentCreateDto.Email,
                        PhoneNumber = studentCreateDto.PhoneNumber.Trim(),
                        FullName = studentCreateDto.FullName.Trim()
                    };

                    var result = await _userManager.CreateAsync(applicationUser, PasswordLinkService.NewPassword());
                    if (!result.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        var errors = result.Errors.Select(e => e.Description).ToList();
                        return new BadRequestObjectResult(errors);
                    }

                    var roleResult = await _userManager.AddToRoleAsync(applicationUser, "Student");
                    if (!roleResult.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        var errors = roleResult.Errors.Select(e => e.Description).ToList();
                        return new BadRequestObjectResult(errors);
                    }

                    var student = new Student
                    {
                        UserId = applicationUser.Id,
                        EnrollmentDate = studentCreateDto.EnrollmentDate,
                        DepartmentId = studentCreateDto.DepartmentId,
                        IsActive = true
                    };
                    ApplyProfile(student, studentCreateDto);

                    _context.Students.Add(student);

                    var enrollment = new StudentEnrollments
                    {
                        StudentId = student.StudentId,
                        SectionId = studentCreateDto.SectionId,
                        IsActive = true,
                        EnrolledDate = DateTime.UtcNow
                    };
                    _context.StudentEnrollments.Add(enrollment);

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    var emailSent = await _passwordLinks.SendAsync(applicationUser, firstTime: true);
                    return new OkObjectResult(new { student = await GetDtoAsync(student.StudentId), emailSent });
                }
                catch (DbUpdateException ex) when (IsUniqueCodeViolation(ex))
                {
                    await transaction.RollbackAsync();
                    return DuplicateCode(studentCreateDto.StudentCode);
                }
                catch (Exception)
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            });
        }

        public async Task<List<StudentDto>> GetAllStudents()
        {
            return await _context.Students
                .AsNoTracking()
                .Where(s => !s.IsAlumni)
                .OrderBy(s => s.StudentCode)
                .Select(ToDto)
                .ToListAsync();
        }

        public async Task<StudentDto?> GetStudentById(string studentId)
        {
            // Accepts a StudentId or the Identity user id (the mobile app signs in with the latter)
            var query = _context.Students.AsNoTracking();
            query = Guid.TryParse(studentId, out var guid)
                ? query.Where(s => s.StudentId == guid || s.UserId == studentId)
                : query.Where(s => s.UserId == studentId);

            return await query.Select(ToDto).FirstOrDefaultAsync();
        }

        public async Task<IActionResult> UpdateStudent(Guid studentId, StudentUpdateDto dto)
        {
            var student = await _context.Students
                .Include(s => s.User)
                .Include(s => s.StudentEnrollments)
                .FirstOrDefaultAsync(s => s.StudentId == studentId);

            if (student == null)
                return new NotFoundObjectResult("Student not found.");

            // Keeping the current department is allowed even if it was deactivated since
            if (dto.DepartmentId.HasValue && dto.DepartmentId != student.DepartmentId)
            {
                if (!await IsActiveDepartmentAsync(dto.DepartmentId.Value))
                    return new BadRequestObjectResult("Choose a valid, active department.");
                student.DepartmentId = dto.DepartmentId;
            }

            var profileError = await ValidateProfileAsync(dto, student);
            if (profileError != null)
                return profileError;

            ApplyProfile(student, dto);
            student.EnrollmentDate = dto.EnrollmentDate;

            if (student.User != null)
            {
                student.User.FullName = dto.FullName.Trim();
                student.User.PhoneNumber = dto.PhoneNumber.Trim();
                if (!string.IsNullOrWhiteSpace(dto.Email) && student.User.Email != dto.Email)
                {
                    student.User.Email = dto.Email;
                    student.User.UserName = dto.Email;
                }

                var identityResult = await _userManager.UpdateAsync(student.User);
                if (!identityResult.Succeeded)
                {
                    return new BadRequestObjectResult(identityResult.Errors.Select(e => e.Description));
                }
            }

            if (dto.SectionId.HasValue && dto.SectionId.Value != Guid.Empty)
            {
                var sectionExists = await _context.Sections.AnyAsync(s => s.SectionId == dto.SectionId.Value);
                if (!sectionExists)
                    return new BadRequestObjectResult("Section does not exist.");

                var enrollment = student.StudentEnrollments.FirstOrDefault(e => e.IsActive)
                    ?? student.StudentEnrollments.FirstOrDefault();

                if (enrollment != null)
                {
                    enrollment.SectionId = dto.SectionId.Value;
                    enrollment.IsActive = true;
                    enrollment.WithdrawnDate = null;
                }
                else
                {
                    _context.StudentEnrollments.Add(new StudentEnrollments
                    {
                        StudentEnrollmentId = Guid.NewGuid(),
                        StudentId = student.StudentId,
                        SectionId = dto.SectionId.Value,
                        EnrolledDate = DateTime.UtcNow,
                        IsActive = true
                    });
                }
            }

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (IsUniqueCodeViolation(ex))
            {
                return DuplicateCode(dto.StudentCode);
            }

            return new OkObjectResult(await GetDtoAsync(student.StudentId));
        }

        /// <summary>Activates or deactivates a student. Deactivating also revokes saved sign-ins (mobile refresh tokens).</summary>
        public async Task<IActionResult> SetStudentStatus(Guid studentId, bool isActive)
        {
            var student = await _context.Students.FirstOrDefaultAsync(s => s.StudentId == studentId);
            if (student == null)
                return new NotFoundObjectResult("Student not found.");

            student.IsActive = isActive;
            if (!isActive)
            {
                await _context.RefreshTokens
                    .Where(t => t.UserId == student.UserId && !t.IsRevoked)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsRevoked, true));
            }
            await _context.SaveChangesAsync();

            return new OkObjectResult(await GetDtoAsync(studentId));
        }

        private Task<StudentDto?> GetDtoAsync(Guid studentId)
        {
            return _context.Students.AsNoTracking().Where(s => s.StudentId == studentId).Select(ToDto).FirstOrDefaultAsync();
        }

        /// <summary>Checks the code is free and the cohort/campus exist and are active (keeping a current, since-deactivated one is allowed).</summary>
        private async Task<IActionResult?> ValidateProfileAsync(StudentProfileFieldsDto dto, Student? existing)
        {
            var code = dto.StudentCode.Trim();
            var takenBy = existing?.StudentId;
            if (await _context.Students.AnyAsync(s => s.StudentCode == code && s.StudentId != takenBy))
                return DuplicateCode(code);

            if (dto.CohortId != existing?.CohortId && !await _context.Cohorts.AnyAsync(c => c.Id == dto.CohortId && c.IsActive))
                return new BadRequestObjectResult(new { message = "Choose a valid, active cohort." });

            if (dto.CampusId != existing?.CampusId && !await _context.Campuses.AnyAsync(c => c.Id == dto.CampusId && c.IsActive))
                return new BadRequestObjectResult(new { message = "Choose a valid, active campus." });

            return null;
        }

        private static void ApplyProfile(Student student, StudentProfileFieldsDto dto)
        {
            student.StudentCode = dto.StudentCode.Trim();
            student.CohortId = dto.CohortId;
            student.CampusId = dto.CampusId;
            student.MajorSubject = dto.MajorSubject.Trim();
            student.Gender = dto.Gender;
            student.FatherName = dto.FatherName.Trim();
            student.DateOfBirth = dto.DateOfBirth;
            student.CNIC = dto.CNIC;
            student.WhatsAppNumber = dto.WhatsAppNumber.Trim();
            student.PhotoUrl = string.IsNullOrWhiteSpace(dto.PhotoUrl) ? student.PhotoUrl : dto.PhotoUrl.Trim();
        }

        private static IActionResult DuplicateCode(string code) =>
            new ConflictObjectResult(new { message = $"Student code {code.Trim()} is already assigned to another student." });

        // The unique index is the final guard if two requests race past the AnyAsync check
        private static bool IsUniqueCodeViolation(DbUpdateException ex) =>
            ex.InnerException?.Message.Contains("IX_Students_StudentCode") == true;

        private Task<bool> IsActiveDepartmentAsync(Guid departmentId)
        {
            return _context.Departments.AnyAsync(d => d.DepartmentId == departmentId && d.IsActive);
        }

        public async Task<IActionResult> DeleteStudent(Guid studentId)
        {
            var student = await _context.Students.FirstOrDefaultAsync(s => s.StudentId == studentId);
            if (student == null)
                return new NotFoundObjectResult("Student not found.");

            var enrollments = _context.StudentEnrollments.Where(e => e.StudentId == studentId);

            // Fee records must survive, so a billed student is deactivated rather than deleted
            var hasFeeHistory = await _context.Invoices.AnyAsync(i => i.StudentId == studentId)
                || await _context.ApplicableFees.AnyAsync(a => a.StudentId == studentId);
            if (hasFeeHistory)
            {
                student.IsActive = false;
                await enrollments.Where(e => e.IsActive).ExecuteUpdateAsync(e => e
                    .SetProperty(x => x.IsActive, false)
                    .SetProperty(x => x.WithdrawnDate, DateTime.UtcNow));
                await _context.SaveChangesAsync();
                return new OkObjectResult(new { message = "This student has fee records, so they were deactivated instead of deleted.", deactivated = true });
            }

            _context.StudentEnrollments.RemoveRange(enrollments);

            _context.Students.Remove(student);
            await _context.SaveChangesAsync();

            return new OkObjectResult(new { message = "Deleted" });
        }

        public async Task<IActionResult> GetStudentBySectionId(Guid sectionId)
        {
            var students = await _context.Students
                .Where(s => s.StudentEnrollments.Any(e => e.SectionId == sectionId))
                .Select(s => new StudentMarksDto
                {
                    StudentId = s.StudentId,
                    EnrollmentId = s.StudentEnrollments.First(e => e.SectionId == sectionId).StudentEnrollmentId,
                    FullName = s.User.FullName

                })
                .ToListAsync();

            return new OkObjectResult(new { students });
        }

        public async Task<IActionResult> GetstudentDetailsBySectionID(Guid sectionId)
        {
            var students = await _context.Students
                .Where(s => s.StudentEnrollments.Any(e => e.SectionId == sectionId))
                .Select(s => new StudentDto
                {
                    StudentId = s.StudentId,
                    StudentCode = s.StudentCode,
                    FullName = s.User.FullName,
                    CNIC=s.CNIC,
                    DateOfBirth=s.DateOfBirth,
                    Email=s.User.Email,
                    PhoneNumber=s.User.PhoneNumber,
                    IsActive = s.IsActive,
                   SectionId = sectionId,
                   Section = s.StudentEnrollments.First(e => e.SectionId == sectionId).EnrolledSection.IntermediateClass
                        + " - "
                        + s.StudentEnrollments.First(e => e.SectionId == sectionId).EnrolledSection.SectionName,

                })
                .ToListAsync();

            return new OkObjectResult(new { students });
        }
        // exports students to Excel
        public async Task<IActionResult> ExportStudentsToExcel()
        {
            var students = await _context.Students
                .AsNoTracking()
                .OrderBy(s => s.StudentCode)
                .Select(ToDto)
                .ToListAsync();

            using var workbook = new XLWorkbook();

            var worksheet = workbook.Worksheets.Add("Students");

            // Headers
            string[] headers = { "Student Code", "Full Name", "Email", "Phone Number", "Father's Name", "Gender", "Major Subject", "Cohort", "Campus", "Section", "Status", "Date of Birth", "Enrollment Date", "CNIC" };
            for (int c = 0; c < headers.Length; c++)
            {
                worksheet.Cell(1, c + 1).Value = headers[c];
            }

            // Data
            for (int i = 0; i < students.Count; i++)
            {
                var student = students[i];
                var row = i + 2;

                worksheet.Cell(row, 1).Value = student.StudentCode;
                worksheet.Cell(row, 2).Value = student.FullName;
                worksheet.Cell(row, 3).Value = student.Email;
                worksheet.Cell(row, 4).Value = student.PhoneNumber;
                worksheet.Cell(row, 5).Value = student.FatherName;
                worksheet.Cell(row, 6).Value = student.Gender;
                worksheet.Cell(row, 7).Value = student.MajorSubject;
                worksheet.Cell(row, 8).Value = student.Cohort;
                worksheet.Cell(row, 9).Value = student.Campus;
                worksheet.Cell(row, 10).Value = student.Section;
                worksheet.Cell(row, 11).Value = student.Status;
                worksheet.Cell(row, 12).Value = student.DateOfBirth;
                worksheet.Cell(row, 13).Value = student.EnrollmentDate;
                worksheet.Cell(row, 14).Value = student.CNIC;
            }

            // Format headers
            worksheet.Row(1).Style.Font.Bold = true;

            // Adjust column widths
            worksheet.Columns().AdjustToContents();

            using var stream = new MemoryStream();

            workbook.SaveAs(stream);

            var content = stream.ToArray();
            var contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            var fileName = "Students.xlsx";

            return new Microsoft.AspNetCore.Mvc.FileContentResult(content, contentType)
            {
                FileDownloadName = fileName
            };
        }

        public async Task<List<StudentDto>> GetAlumni()
        {
            return await _context.Students.AsNoTracking().Where(s => s.IsAlumni).OrderBy(s => s.StudentCode).Select(ToDto).ToListAsync();
        }

        public async Task<IActionResult> MoveClassUp()
        {
            var enrollments = await _context.StudentEnrollments
                .Include(e => e.Student)
                .Include(e => e.EnrolledSection)
                .Where(e => e.IsActive && !e.Student.IsAlumni)
                .ToListAsync();

            var moved = new List<string>();
            var alumni = new List<string>();
            var skipped = new List<string>();

            foreach (var enrollment in enrollments)
            {
                var section = enrollment.EnrolledSection;
                var student = enrollment.Student;
                if (section.IntermediateClass != "XII") continue;
                enrollment.IsActive = false;
                enrollment.WithdrawnDate = DateTime.UtcNow;
                student.IsActive = false;
                student.IsAlumni = true;
                alumni.Add(student.StudentCode);
            }

            await _context.SaveChangesAsync();
            return new OkObjectResult(new { moved, alumni, skipped });
        }

        public async Task<IActionResult> PromoteStudent(Guid studentId, Guid sectionId)
        {
            var enrollment = await _context.StudentEnrollments
                .Include(e => e.EnrolledSection)
                .FirstOrDefaultAsync(e => e.StudentId == studentId && e.IsActive);
            if (enrollment == null) return new NotFoundObjectResult(new { message = "Active enrollment not found." });
            if (enrollment.EnrolledSection.IntermediateClass != "XI")
                return new BadRequestObjectResult(new { message = "Only a first-year student can be promoted." });

            var section = await _context.Sections.FirstOrDefaultAsync(s => s.SectionId == sectionId && s.IsActive && s.IntermediateClass == "XII");
            if (section == null) return new BadRequestObjectResult(new { message = "Choose an active second-year section." });

            enrollment.SectionId = section.SectionId;
            await _context.SaveChangesAsync();
            return new OkObjectResult(new { message = "Student promoted." });
        }

        public async Task<IActionResult> SendPasswordReset(Guid studentId)
        {
            var student = await _context.Students.Include(s => s.User).FirstOrDefaultAsync(s => s.StudentId == studentId);
            if (student?.User == null) return new NotFoundObjectResult(new { message = "Student not found." });
            var sent = await _passwordLinks.SendAsync(student.User, firstTime: false);
            return new OkObjectResult(new { emailSent = sent, message = sent ? "A reset link was sent." : "The email could not be sent." });
        }
    }
}
