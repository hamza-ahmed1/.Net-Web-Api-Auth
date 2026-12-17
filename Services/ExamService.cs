using Auth.Data;
using Auth.Model.DTOs.Exam;
using Auth.Model.Entities;
using Auth.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Services
{
    public class ExamService:IExamService
    {

        private readonly ApplicationDbContext _context;

        public ExamService(ApplicationDbContext context)
        {
            _context = context;
        }

        // Create Exam:
        public async Task<IActionResult> CreateExam(CreateExamDto examDto)
        {
            var assignmentIds = examDto.TeacherSectionCourseIds is { Count: > 0 }
                ? examDto.TeacherSectionCourseIds.Distinct().ToList()
                : new List<Guid> { examDto.TeacherSectionCourseId };
            if (assignmentIds.Count > 1)
            {
                var created = new List<Guid>();
                foreach (var assignmentId in assignmentIds)
                {
                    var copy = new CreateExamDto
                    {
                        Title = examDto.Title,
                        ExamTypeId = examDto.ExamTypeId,
                        TotalMarks = examDto.TotalMarks,
                        IsPublished = examDto.IsPublished,
                        ExamDate = examDto.ExamDate,
                        TeacherSectionCourseId = assignmentId
                    };
                    var result = await CreateExam(copy);
                    if (result is OkObjectResult ok && ok.Value is not null)
                    {
                        var id = ok.Value.GetType().GetProperty("examId")?.GetValue(ok.Value);
                        if (id is Guid guid) created.Add(guid);
                    }
                }
                return new OkObjectResult(new { examIds = created });
            }

            examDto.TeacherSectionCourseId = assignmentIds[0];
            // check validity of teacher
            var tscExists = await _context.TeacherSectionCourses.FirstOrDefaultAsync(t => t.TeacherSectionCourseId == examDto.TeacherSectionCourseId);
            if (tscExists==null)
            {
                return new BadRequestObjectResult($"TeacherSectionCourse with id {examDto.TeacherSectionCourseId} does not exist.");
            }

            var exam = new Exam
            {
                ExamTypeId = examDto.ExamTypeId,
                IsPublished = examDto.IsPublished,
                TeacherSectionCourseId = examDto.TeacherSectionCourseId,
                Title = examDto.Title,
                TotalMarks = examDto.TotalMarks,
                ExamDate = examDto.ExamDate,
            };
                await _context.Exams.AddAsync(exam);
                await _context.SaveChangesAsync();
                return new OkObjectResult(new { examId = exam.ExamID });
        
        }

        public async Task<IActionResult> UpdateExam(Guid examId, CreateExamDto examDto)
        {
            var exam = await _context.Exams.FindAsync(examId);
            if (exam == null)
            {
                return new NotFoundObjectResult($"Exam with id {examId} does not exist.");
            }
            // check validity of teacher
            var tscExists = await _context.TeacherSectionCourses.FirstOrDefaultAsync(t => t.TeacherSectionCourseId == examDto.TeacherSectionCourseId);
            if (tscExists == null)
            {
                return new BadRequestObjectResult($"TeacherSectionCourse with id {examDto.TeacherSectionCourseId} does not exist.");
            }
            exam.ExamTypeId = examDto.ExamTypeId;
            exam.IsPublished = examDto.IsPublished;
            exam.TeacherSectionCourseId = examDto.TeacherSectionCourseId;
            exam.Title = examDto.Title;
            exam.TotalMarks = examDto.TotalMarks;
            exam.ExamDate = examDto.ExamDate;
            _context.Exams.Update(exam);
            await _context.SaveChangesAsync();
            return new OkObjectResult(new { message = "Exam updated successfully." });
        }

        /// <summary>Publishes (or unpublishes) an exam's results; students only see marks of published exams.</summary>
        public async Task<IActionResult> SetPublishedAsync(Guid examId, bool isPublished)
        {
            var exam = await _context.Exams.FindAsync(examId);
            if (exam == null)
            {
                return new NotFoundObjectResult(new { message = "Exam not found." });
            }

            exam.IsPublished = isPublished;
            exam.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return new OkObjectResult(new
            {
                examId = exam.ExamID,
                isPublished = exam.IsPublished,
                message = isPublished ? "Results published. Students can now see their marks." : "Results unpublished."
            });
        }

        public async Task<IActionResult> DeleteExam(Guid examId)
        {
            var exam = await _context.Exams.FindAsync(examId);
            if (exam == null)
            {
                return new NotFoundObjectResult($"Exam with id {examId} does not exist.");
            }
            _context.Exams.Remove(exam);
            await _context.SaveChangesAsync();
            return new OkObjectResult(new { message = "Exam deleted successfully." });
        }

        // this api for getting all exams by teacher wise
        public async Task<IActionResult> GetAllExamByTeacherSection(Guid id)
        {
            var exams = await _context.Exams.Where(e => e.TeacherSectionCourseId == id).ToListAsync();
            return new OkObjectResult(new { exams = exams });
        }

        public async Task<IActionResult> GetExamByTeacherId(Guid id)
        {
            var exams = await _context.Exams
                .Where(e => e.TeacherSectionCourse.TeacherId == id)
                .Select(e => new
                {
                    e.ExamID,
                    e.Title,
                    e.ExamTypeId,
                    e.TotalMarks,
                    e.IsPublished,
                    e.ExamDate,
                    e.CreatedAt,
                    e.UpdatedAt,
                    e.TeacherSectionCourseId,
                    HasResults = _context.ExamResults.Any(r => r.ExamId == e.ExamID)
                })
                .ToListAsync();
            return new OkObjectResult(new { exams });
        }


    }
}
