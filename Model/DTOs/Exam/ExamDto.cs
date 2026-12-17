using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Auth.Model.DTOs.Exam
{
    public class CreateExamDto
    {
        [Required]
        public string Title { get; set; } = string.Empty;
        [Required]
        public Guid ExamTypeId { get; set; }
        [Required]
        public int TotalMarks { get; set; }
        [Required]
        public bool IsPublished { get; set; } = false;

        [Required]
        public DateOnly ExamDate { get; set; }
        [Required]
        public Guid TeacherSectionCourseId { get; set; }

        /// <summary>When set, one exam is created for each section assignment.</summary>
        public List<Guid>? TeacherSectionCourseIds { get; set; }

    }
}

namespace Auth.Model.DTOs.Exam
{
    public class PublishExamDto
    {
        public bool IsPublished { get; set; } = true;
    }
}
