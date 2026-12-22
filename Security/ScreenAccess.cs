using Auth.Model.Entities;

namespace Auth.Security
{
    public static class ScreenAccess
    {
        public static readonly string[] BuiltInRoles = ["Admin", "HOD", "Teacher", "Student"];

        public static bool IsBuiltIn(string role) => BuiltInRoles.Contains(role);

        /// <summary>Empty string means the path is always allowed for a signed-in custom role. Null means no screen matches.</summary>
        public static string? ScreenFor(string path)
        {
            var value = path.ToLowerInvariant();
            if (value.StartsWith("/api/auth") || value.StartsWith("/api/roles/me")) return "";

            (string prefix, string screen)[] map =
            [
                ("/api/student/alumni", "Alumni"),
                ("/api/examtype", "Exam types"),
                ("/api/examresult", "Exams"),
                ("/api/exam", "Exams"),
                ("/api/attendance", "Attendance"),
                ("/api/teachersectioncourse", "Teacher Mapping"),
                ("/api/admin/teachers", "Teachers"),
                ("/api/admin/email-settings", "Email Setup"),
                ("/api/email", "Email Setup"),
                ("/api/student", "Students"),
                ("/api/courses", "Courses"),
                ("/api/sections", "Sections"),
                ("/api/departments", "Departments"),
                ("/api/cohorts", "Cohorts"),
                ("/api/campuses", "Campuses"),
                ("/api/roles", "Roles"),
                ("/api/users", "User Management"),
                ("/api/notifications", "Notifications"),
                ("/hubs/notifications", "Notifications"),
                ("/api/dashboard", "Dashboard"),
                ("/api/feetype", "Fee Management"),
                ("/api/feecategory", "Fee Management"),
                ("/api/invoice", "Fee Management"),
                ("/api/transaction", "Fee Management"),
                ("/api/applicablefee", "Fee Management"),
                ("/api/feereport", "Fee Management"),
                ("/api/studentfee", "Fee Management"),
                ("/api/uploads", "Uploads"),
            ];

            foreach (var (prefix, screen) in map)
            {
                if (value.StartsWith(prefix)) return screen;
            }
            return null;
        }

        public static bool Allows(IEnumerable<RoleScreenPermission> rows, string? screen, string method, string path)
        {
            if (screen == "") return true;
            if (screen == null) return false;

            var matched = rows.Where(row => row.Screen == screen).ToList();
            if (screen == "Uploads")
            {
                matched = rows.Where(row => row.Screen is "Students" or "Teachers").ToList();
            }
            if (matched.Count == 0) return false;

            return method.ToUpperInvariant() switch
            {
                "GET" or "HEAD" => matched.Any(row => row.CanRead || (screen == "Uploads" && (row.CanCreate || row.CanUpdate))),
                "POST" => matched.Any(row => row.CanCreate || (screen == "Uploads" && row.CanUpdate)),
                "PUT" or "PATCH" => matched.Any(row => row.CanUpdate),
                "DELETE" => matched.Any(row => row.CanDelete),
                _ => false
            };
        }
    }
}
