using Auth.Model.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
namespace Auth.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {

        }

        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<Teacher> Teachers { get; set; }
        public DbSet<Course> Courses { get; set; }        
        public DbSet<TeacherSectionCourse> TeacherSectionCourses { get; set; }
        public DbSet<Section> Sections { get; set; }
        public DbSet<Student> Students { get; set; }
        public DbSet<StudentEnrollments> StudentEnrollments { get; set; }
        public DbSet<Attendance> Attendances { get; set; }
        public DbSet<Exam> Exams { get; set; }
        public DbSet<ExamType> ExamTypes { get; set; }
        public DbSet<ExamResult> ExamResults { get; set; }
        public DbSet<FeeCategory> FeeCategories { get; set; }
        public DbSet<FeeType> FeeTypes { get; set; }
        public DbSet<ApplicableFee> ApplicableFees { get; set; }
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<TransactionHistory> TransactionHistories { get; set; }
        public DbSet<InvoiceAdjustment> InvoiceAdjustments { get; set; }
        public DbSet<Announcement> Announcements { get; set; }
        public DbSet<AnnouncementRecipient> AnnouncementRecipients { get; set; }
        public DbSet<Department> Departments { get; set; }
        public DbSet<EmailConfiguration> EmailConfigurations { get; set; }
        public DbSet<Cohort> Cohorts { get; set; }
        public DbSet<Campus> Campuses { get; set; }
        public DbSet<RoleScreenPermission> RoleScreenPermissions { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<TeacherSectionCourse>()
                .HasOne(ts => ts.Teacher)
                .WithMany(t => t.TeacherAssignments)
                .HasForeignKey(ts => ts.TeacherId)
                .OnDelete(DeleteBehavior.Restrict);



            builder.Entity<TeacherSectionCourse>()
                .HasOne(ts => ts.Section)
                .WithMany(s => s.TeacherAssignments)
                .HasForeignKey(ts => ts.SectionId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<TeacherSectionCourse>()
                .HasOne(ts => ts.Course)
                .WithMany(c => c.TeacherAssignments)
                .HasForeignKey(ts => ts.CourseId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<TeacherSectionCourse>()
                .HasIndex(ts => new { ts.TeacherId, ts.SectionId, ts.CourseId })
                .IsUnique();
            // one student cant assign to same course in same section with same teacher
            builder.Entity<StudentEnrollments>()
       .HasIndex(se => new { se.StudentId, se.StudentEnrollmentId })
       .IsUnique();


            builder.Entity<Attendance>()
    .HasIndex(a => new { a.StudentEnrollmentId, a.TeacherSectionCourseId, a.AttendanceDate })
    .IsUnique();


            builder.Entity<ExamResult>()
    .HasOne(x => x.Exam)
    .WithMany()
    .HasForeignKey(x => x.ExamId)
    .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<ExamResult>()
                .HasOne(x => x.Student)
                .WithMany()
                .HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            builder.Entity<ExamResult>()
    .HasIndex(x => new { x.ExamId, x.StudentId })
    .IsUnique();


            // Fee : Properties configuration for decimal precision
            builder.Entity<FeeType>().Property(f => f.Amount).HasColumnType("decimal(10,2)");
            builder.Entity<Invoice>().Property(i => i.AmountPaid).HasColumnType("decimal(10,2)");
            builder.Entity<Invoice>().Property(i => i.Discount).HasColumnType("decimal(10,2)");
            builder.Entity<Invoice>().Property(i => i.LateFee).HasColumnType("decimal(10,2)");
            builder.Entity<InvoiceAdjustment>().Property(a => a.Amount).HasColumnType("decimal(10,2)");

            builder.Entity<TransactionHistory>().Property(t => t.Amount).HasColumnType("decimal(10,2)");

            // Fee:
            // Unique constraint on invoice number — prevents duplicate invoice numbers
            builder.HasSequence<long>("InvoiceNumbers");
            builder.Entity<Invoice>().Property(i => i.InvoiceNum).HasMaxLength(30);
            builder.Entity<Invoice>().HasIndex(i => i.InvoiceNum).IsUnique();

            // One live invoice per student, fee and period; a cancelled invoice can be billed again
            builder.Entity<Invoice>().Property(i => i.Month).HasMaxLength(20);
            builder.Entity<Invoice>().Property(i => i.Year).HasMaxLength(10);
            builder.Entity<Invoice>()
                .HasIndex(i => new { i.StudentId, i.FeeTypeId, i.Month, i.Year })
                .IsUnique()
                .HasFilter("[IsVoided] = 0");

            // A reference can only be used once, so a double-submitted payment is recorded once
            builder.Entity<TransactionHistory>()
                .HasIndex(t => t.TransactionReference)
                .IsUnique()
                .HasFilter("[TransactionReference] <> ''");
            builder.Entity<TransactionHistory>()
                .HasIndex(t => t.ReversesTransactionId)
                .IsUnique();

            builder.Entity<FeeCategory>().HasIndex(c => c.Name).IsUnique();
            builder.Entity<FeeType>().HasIndex(f => new { f.FeeCategoryId, f.Name }).IsUnique();
            builder.Entity<ApplicableFee>().HasIndex(a => new { a.StudentId, a.FeeTypeId }).IsUnique();

            builder.Entity<InvoiceAdjustment>()
                .HasOne(a => a.Invoice)
                .WithMany(i => i.Adjustments)
                .HasForeignKey(a => a.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);

            // Prevent accidental cascade-delete chains across financial records —
            // deleting a student should NOT silently delete their payment history
            builder.Entity<ApplicableFee>()
                .HasOne(af => af.Student)
                .WithMany()
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<Invoice>()
                .HasOne(i => i.Student)
                .WithMany()
                .OnDelete(DeleteBehavior.Restrict);

            // TransactionHistory -> Invoice: invoice can have many transaction history records
            // Invoice currently doesn't declare a collection navigation property, so configure the relationship
            // using WithMany() without a lambda to avoid requiring an Invoice.Navigation property.
            builder.Entity<TransactionHistory>()
                .HasOne(th => th.Invoice)
                .WithMany()
                .HasForeignKey(th => th.InvoiceId)
                .OnDelete(DeleteBehavior.Restrict);
            // Ids match the rows already stored by the first migration. A new Guid here would
            // make the next migration delete and recreate every role, which breaks user assignments.
            builder.Entity<IdentityRole>().HasData(
        new IdentityRole
        {
            Id = "020948e0-89af-47f4-8390-f5b981c5efeb",
            Name = "Admin",
            NormalizedName = "ADMIN",
            ConcurrencyStamp = null
        },
        new IdentityRole
        {
            Id = "df455b3b-6bad-47b5-ae5a-731c689cb65c",
            Name = "Teacher",
            NormalizedName = "TEACHER",
            ConcurrencyStamp = null
        },
        new IdentityRole
        {
            Id = "6573eb0c-a0a9-44c4-ab3e-dd34e27118bb",
            Name = "Student",
            NormalizedName = "STUDENT",
            ConcurrencyStamp = null
        },
        new IdentityRole
        {
            Id = "2f26aa8b-039c-41e1-b5cf-c45faea9bc2e",
            Name = "HOD",
            NormalizedName = "HOD",
            ConcurrencyStamp = null
        },
        new IdentityRole
        {
            Id = "c25e4412-77d1-45a6-ad10-9fc3d536f7ba",
            Name = "CourseCoordinator",
            NormalizedName = "COURSECOORDINATOR",
            ConcurrencyStamp = null
        }
            );

            builder.Entity<ExamType>().Property(type => type.IsActive).HasDefaultValue(true);

            builder.Entity<Announcement>()
                .Property(a => a.Title)
                .HasMaxLength(200)
                .IsRequired();

        builder.Entity<Announcement>()
            .Property(a => a.Body)
            .IsRequired();

        builder.Entity<Announcement>()
            .Property(a => a.SenderRole)
            .HasMaxLength(20)
            .IsRequired();

        builder.Entity<Announcement>()
            .HasIndex(a => a.CreatedAt);

        // Avoid SQL Server multiple cascade paths:
        // AspNetUsers -> Announcements -> Recipients AND AspNetUsers -> Recipients
        builder.Entity<Announcement>()
            .HasOne(a => a.Sender)
            .WithMany()
            .HasForeignKey(a => a.SenderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Announcement>()
            .HasMany(a => a.Recipients)
            .WithOne(ar => ar.Announcement)
            .HasForeignKey(ar => ar.AnnouncementId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<AnnouncementRecipient>()
            .HasOne(ar => ar.User)
            .WithMany()
            .HasForeignKey(ar => ar.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<AnnouncementRecipient>()
            .HasIndex(ar => new { ar.UserId, ar.IsRead });

        builder.Entity<AnnouncementRecipient>()
            .HasIndex(ar => new { ar.AnnouncementId, ar.UserId })
            .IsUnique();

        // Dispatcher: find claimable jobs; worker: page through pending recipients
        builder.Entity<Announcement>()
            .HasIndex(a => new { a.Status, a.NextAttemptAt });

        builder.Entity<Announcement>()
            .HasIndex(a => new { a.SenderId, a.CreatedAt });

        builder.Entity<AnnouncementRecipient>()
            .HasIndex(ar => new { ar.AnnouncementId, ar.DeliveryStatus });

        builder.Entity<Announcement>()
            .HasOne(a => a.Section)
            .WithMany()
            .HasForeignKey(a => a.SectionId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<Department>()
            .HasIndex(d => d.Name)
            .IsUnique();

        // A department in use cannot be deleted; deactivate it instead
        builder.Entity<Teacher>()
            .HasIndex(t => t.IdentificationNumber)
            .IsUnique();

        builder.Entity<RoleScreenPermission>()
            .HasIndex(p => new { p.RoleName, p.Screen })
            .IsUnique();

        builder.Entity<Teacher>()
            .HasOne(t => t.Department)
            .WithMany(d => d.Teachers)
            .HasForeignKey(t => t.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Student>()
            .HasOne(s => s.Department)
            .WithMany(d => d.Students)
            .HasForeignKey(s => s.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Student code: unique and digits only (1-10), enforced by the database as well as the API
        builder.Entity<Student>()
            .HasIndex(s => s.StudentCode)
            .IsUnique();

        builder.Entity<Student>()
            .ToTable(t => t.HasCheckConstraint(
                "CK_Students_StudentCode_Digits",
                "LEN([StudentCode]) BETWEEN 1 AND 10 AND [StudentCode] NOT LIKE '%[^0-9]%'"));

        builder.Entity<Cohort>()
            .HasIndex(c => c.Name)
            .IsUnique();

        builder.Entity<Campus>()
            .HasIndex(c => c.Name)
            .IsUnique();

        builder.Entity<Student>()
            .HasOne(s => s.Cohort)
            .WithMany(c => c.Students)
            .HasForeignKey(s => s.CohortId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Student>()
            .HasOne(s => s.Campus)
            .WithMany(c => c.Students)
            .HasForeignKey(s => s.CampusId)
            .OnDelete(DeleteBehavior.Restrict);
    }
    }
}
