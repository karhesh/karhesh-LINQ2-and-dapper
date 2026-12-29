using System.Text;
using LmsLinq;
using LmsLinq.Data;
using LmsLinq.Models;

Console.OutputEncoding = Encoding.UTF8;

var db = LmsDb.CreateSeeded(seed: 42);

// Q01
Console.WriteLine("=== Q01 ===");
var q01 = db.CourseList
    .Where(course =>
        course.Department.Code == "AI" &&
        course.IsActive &&
        course.CreditHours >= 3 &&
        course.Modules.Any(module => module.IsPublished))
    .OrderByDescending(course => course.CreditHours)
    .ThenBy(course => course.Title)
    .Select(course => new
    {
        course.Code,
        course.Title,
        course.CreditHours,
        PublishedModules = course.Modules.Count(module => module.IsPublished)
    })
    .ToList();

foreach (var row in q01)
{
    Console.WriteLine($"{row.Code} | {row.Title} | {row.CreditHours} | {row.PublishedModules}");
}

// Q02
Console.WriteLine("\n=== Q02 ===");
var q02 = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING" && section.Course.Department.Code == "CS")
    .SelectMany(
        section => section.Instructors,
        (section, assignment) => new { Section = section, assignment.Instructor })
    .GroupBy(item => item.Instructor)
    .Select(group => new
    {
        Instructor = $"{group.Key.User.FirstName} {group.Key.User.LastName}",
        AcademicTitle = group.Key.AcademicTitle ?? "",
        Sections = group.Count(),
        DifferentCourses = group.Select(item => item.Section.CourseId).Distinct().Count()
    })
    .OrderByDescending(row => row.Sections)
    .ThenBy(row => row.Instructor)
    .ToList();

foreach (var row in q02)
{
    Console.WriteLine($"{row.Instructor} | {row.AcademicTitle} | {row.Sections} | {row.DifferentCourses}");
}

// Q03
Console.WriteLine("\n=== Q03 ===");
var q03 = db.EnrollmentList
    .Where(enrollment => enrollment.FinalScore.HasValue)
    .GroupBy(enrollment => new
    {
        enrollment.Section.Term.StartDate,
        enrollment.Section.Term.TermCode,
        DepartmentCode = enrollment.Section.Course.Department.Code
    })
    .Where(group => group.Count() >= 50)
    .Select(group => new
    {
        group.Key.StartDate,
        Term = group.Key.TermCode,
        Department = group.Key.DepartmentCode,
        Graded = group.Count(),
        AverageScore = group.Average(enrollment => enrollment.FinalScore!.Value)
    })
    .OrderBy(row => row.StartDate)
    .ThenByDescending(row => row.AverageScore)
    .ToList();

foreach (var row in q03)
{
    Console.WriteLine($"{row.Term} | {row.Department} | {row.Graded} | {row.AverageScore:F2}");
}

// Q04
Console.WriteLine("\n=== Q04 ===");
var q04 = db.InvoiceList
    .AggregateBy(
        invoice => invoice.Student,
        seed: (Invoices: 0, Owed: 0m),
        (accumulator, invoice) => (
            accumulator.Invoices + 1,
            accumulator.Owed + (invoice.TotalAmount - invoice.PaidAmount)))
    .Where(entry => entry.Value.Owed > 15_000m)
    .OrderByDescending(entry => entry.Value.Owed)
    .ThenBy(entry => entry.Key.StudentNumber)
    .Select(entry => new
    {
        entry.Key.StudentNumber,
        StudentName = $"{entry.Key.User.FirstName} {entry.Key.User.LastName}",
        entry.Value.Invoices,
        entry.Value.Owed
    })
    .ToList();

foreach (var row in q04)
{
    Console.WriteLine($"{row.StudentNumber} | {row.StudentName} | {row.Invoices} | {row.Owed:N0}");
}

// Q05
Console.WriteLine("\n=== Q05 ===");
var q05 = db.AcademicTermList
    .LeftJoin(
        db.InvoiceList,
        term => term.Id,
        invoice => invoice.TermId,
        (term, invoice) => new { Term = term, Invoice = invoice })
    .GroupBy(pair => new { pair.Term.StartDate, pair.Term.TermCode })
    .OrderBy(group => group.Key.StartDate)
    .Select(group => new
    {
        Term = group.Key.TermCode,
        Invoices = group.Count(pair => pair.Invoice != null),
        Billed = group.Sum(pair => pair.Invoice?.TotalAmount ?? 0m),
        Collected = group.Sum(pair => pair.Invoice?.PaidAmount ?? 0m)
    })
    .ToList();

foreach (var row in q05)
{
    Console.WriteLine($"{row.Term} | {row.Invoices} | {row.Billed:N0} | {row.Collected:N0}");
}

// Q06
Console.WriteLine("\n=== Q06 ===");
var failedEnrollments = db.EnrollmentList
    .Where(enrollment => enrollment.EnrollmentStatus.Code == "FAILED");
var passedEnrollments = db.EnrollmentList
    .Where(enrollment => enrollment.EnrollmentStatus.Code == "COMPLETED" && enrollment.FinalScore.HasValue);

var q06 = failedEnrollments
    .Join(
        passedEnrollments,
        failed => new { failed.StudentId, failed.Section.CourseId },
        passed => new { passed.StudentId, passed.Section.CourseId },
        (failed, passed) => new { Failed = failed, Passed = passed })
    .Where(pair => pair.Passed.Section.Term.StartDate > pair.Failed.Section.Term.StartDate)
    .OrderBy(pair => pair.Failed.Student.StudentNumber)
    .ThenBy(pair => pair.Failed.Section.Course.Code)
    .ThenBy(pair => pair.Failed.Section.Term.StartDate)
    .ThenBy(pair => pair.Passed.Section.Term.StartDate)
    .DistinctBy(pair => (pair.Failed.StudentId, pair.Failed.Section.CourseId))
    .Select(pair => new
    {
        pair.Failed.Student.StudentNumber,
        CourseCode = pair.Failed.Section.Course.Code,
        FailedIn = pair.Failed.Section.Term.TermCode,
        PassedIn = pair.Passed.Section.Term.TermCode,
        PassingScore = pair.Passed.FinalScore!.Value
    })
    .ToList();

foreach (var row in q06)
{
    Console.WriteLine($"{row.StudentNumber} | {row.CourseCode} | {row.FailedIn} | {row.PassedIn} | {row.PassingScore:F2}");
}

// Q07
Console.WriteLine("\n=== Q07 ===");
var targetStudent = db.StudentList.Single(student => student.StudentNumber == "S202000001");
var activeMembership = targetStudent.Memberships.First(membership => membership.IsActive && !membership.IsDeleted);
var completedCourseIds = targetStudent.Enrollments
    .Where(enrollment => enrollment.EnrollmentStatus.Code == "COMPLETED")
    .Select(enrollment => enrollment.Section.CourseId);

var q07 = activeMembership.Program.ProgramCourses
    .Where(programCourse => programCourse.IsRequired)
    .ExceptBy(completedCourseIds, programCourse => programCourse.CourseId)
    .OrderBy(programCourse => programCourse.RecommendedTerm)
    .ThenBy(programCourse => programCourse.Course.Code)
    .Select(programCourse => new
    {
        programCourse.RecommendedTerm,
        CourseCode = programCourse.Course.Code,
        CourseTitle = programCourse.Course.Title
    })
    .ToList();

foreach (var row in q07)
{
    Console.WriteLine($"{row.RecommendedTerm} | {row.CourseCode} | {row.CourseTitle}");
}

// Q08
Console.WriteLine("\n=== Q08 ===");
var busiestSection = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING")
    .MaxBy(section => section.Enrollments.Count)!;

var sectionInstructors = busiestSection.Instructors
    .Select(assignment => new
    {
        Section = busiestSection.SectionCode,
        Role = "Instructor",
        assignment.Instructor.User.Email
    })
    .OrderBy(contact => contact.Email);

var sectionStudents = busiestSection.Enrollments
    .Where(enrollment => enrollment.EnrollmentStatus.Code == "ENROLLED")
    .Select(enrollment => new
    {
        Section = busiestSection.SectionCode,
        Role = "Student",
        enrollment.Student.User.Email
    })
    .OrderBy(contact => contact.Email);

var q08 = sectionInstructors
    .UnionBy(sectionStudents, contact => contact.Email, StringComparer.OrdinalIgnoreCase)
    .ToList();

foreach (var row in q08)
{
    Console.WriteLine($"{row.Section} | {row.Role} | {row.Email}");
}

// Q09
Console.WriteLine("\n=== Q09 ===");
var scoresByStudentAndCourse = db.EnrollmentList
    .Where(enrollment => enrollment.EnrollmentStatus.Code == "COMPLETED" && enrollment.FinalScore.HasValue)
    .ToLookup(
        enrollment => (enrollment.StudentId, enrollment.Section.CourseId),
        enrollment => enrollment.FinalScore!.Value);

var q09 = db.EnrollmentList
    .Where(enrollment =>
        enrollment.Section.Term.TermCode == "2026-SPRING" &&
        enrollment.EnrollmentStatus.Code == "ENROLLED" &&
        enrollment.Section.Course.Department.Code == "CS")
    .SelectMany(
        enrollment => enrollment.Section.Course.Prerequisites,
        (enrollment, prerequisite) => new { Enrollment = enrollment, Prerequisite = prerequisite })
    .Where(item => !scoresByStudentAndCourse[(item.Enrollment.StudentId, item.Prerequisite.PrerequisiteCourseId)]
        .Any(score => score >= item.Prerequisite.MinimumGradePercent))
    .OrderBy(item => item.Enrollment.Section.Course.Code)
    .ThenBy(item => item.Enrollment.Student.StudentNumber)
    .ThenBy(item => item.Prerequisite.PrerequisiteCourse.Code)
    .Select(item => new
    {
        item.Enrollment.Student.StudentNumber,
        EnrolledCourse = item.Enrollment.Section.Course.Code,
        MissingPrerequisite = item.Prerequisite.PrerequisiteCourse.Code,
        MinimumGrade = item.Prerequisite.MinimumGradePercent
    })
    .ToList();

foreach (var row in q09)
{
    Console.WriteLine($"{row.StudentNumber} | {row.EnrolledCourse} | {row.MissingPrerequisite} | {row.MinimumGrade}");
}

// Q10
Console.WriteLine("\n=== Q10 ===");
var currentTerm = db.AcademicTermList
    .Where(term => term.Status == 1)
    .MaxBy(term => term.StartDate)!;

var currentTermSectionsById = db.SectionList
    .Where(section => section.TermId == currentTerm.Id)
    .ToDictionary(section => section.Id);

var q10 = db.EnrollmentList
    .Where(enrollment =>
        currentTermSectionsById.ContainsKey(enrollment.SectionId) &&
        enrollment.EnrollmentStatus.CountsTowardCapacity)
    .GroupBy(enrollment => enrollment.SectionId)
    .Select(group =>
    {
        var section = currentTermSectionsById[group.Key];
        var enrolledCount = group.Count();
        return new
        {
            Section = section.SectionCode,
            CourseCode = section.Course.Code,
            section.Capacity,
            Enrolled = enrolledCount,
            OverBy = enrolledCount - section.Capacity
        };
    })
    .Where(row => row.OverBy > 0)
    .OrderByDescending(row => row.OverBy)
    .ThenBy(row => row.Section)
    .ToList();

foreach (var row in q10)
{
    Console.WriteLine($"{row.Section} | {row.CourseCode} | {row.Capacity} | {row.Enrolled} | {row.OverBy}");
}

// Q11
Console.WriteLine("\n=== Q11 ===");
var csSpring2025Graded = db.EnrollmentList
    .Where(enrollment =>
        enrollment.Section.Term.TermCode == "2025-SPRING" &&
        enrollment.Section.Course.Department.Code == "CS" &&
        enrollment.FinalGrade != null)
    .ToList();

var totalCsSpring2025 = csSpring2025Graded.Count;

var q11 = csSpring2025Graded
    .CountBy(enrollment => enrollment.FinalGrade!)
    .OrderBy(gradeCount => gradeCount.Key)
    .Select(gradeCount => new
    {
        Grade = gradeCount.Key,
        Students = gradeCount.Value,
        Percent = gradeCount.Value * 100.0 / totalCsSpring2025
    })
    .ToList();

foreach (var row in q11)
{
    Console.WriteLine($"{row.Grade} | {row.Students} | {row.Percent:F1}%");
}

// Q12
Console.WriteLine("\n=== Q12 ===");
var q12 = db.ProgramList
    .Where(program => program.IsActive && !program.IsDeleted)
    .OrderBy(program => program.Code)
    .Select(program => new
    {
        ProgramCode = program.Code,
        StudyPath = program.ProgramCourses
            .Where(programCourse => programCourse.IsRequired)
            .OrderBy(programCourse => programCourse.RecommendedTerm)
            .ThenBy(programCourse => programCourse.Course.Code)
            .Take(5)
            .Select(programCourse => programCourse.Course.Code)
            .Aggregate((path, courseCode) => $"{path} → {courseCode}")
    })
    .ToList();

foreach (var row in q12)
{
    Console.WriteLine($"{row.ProgramCode} | {row.StudyPath}");
}

// Q13
Console.WriteLine("\n=== Q13 ===");
var q13 = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING" && section.Course.Department.Code == "CS")
    .GroupBy(section => section.Course.Code)
    .Where(group => group.Count() > 1)
    .OrderBy(group => group.Key)
    .Select(group =>
    {
        var sectionCounts = group
            .Select(section => new
            {
                section.SectionCode,
                Students = section.Enrollments.Count
            })
            .ToList();

        var busiest = sectionCounts.MaxBy(sectionCount => sectionCount.Students)!;
        var quietest = sectionCounts.MinBy(sectionCount => sectionCount.Students)!;

        return new
        {
            CourseCode = group.Key,
            BusiestSection = busiest.SectionCode,
            BusiestStudents = busiest.Students,
            QuietestSection = quietest.SectionCode,
            QuietestStudents = quietest.Students
        };
    })
    .ToList();

foreach (var row in q13)
{
    Console.WriteLine($"{row.CourseCode} | {row.BusiestSection} | {row.BusiestStudents} | {row.QuietestSection} | {row.QuietestStudents}");
}

// Q14
Console.WriteLine("\n=== Q14 ===");
var q14 = db.EnrollmentList
    .Where(enrollment =>
        enrollment.Section.Course.Code == "CS101" &&
        enrollment.Section.Term.TermCode == "2026-SPRING" &&
        enrollment.EnrollmentStatus.Code == "ENROLLED")
    .Select(enrollment => enrollment.Student)
    .OrderBy(student => student.User.LastName)
    .ThenBy(student => student.User.FirstName)
    .ThenBy(student => student.StudentNumber)
    .Chunk(40)
    .Select((hallStudents, hallIndex) => new
    {
        Hall = $"Hall {hallIndex + 1}",
        SeatsUsed = hallStudents.Length,
        FirstStudent = hallStudents[0].StudentNumber,
        LastStudent = hallStudents[^1].StudentNumber
    })
    .ToList();

foreach (var row in q14)
{
    Console.WriteLine($"{row.Hall} | {row.SeatsUsed} | {row.FirstStudent} | {row.LastStudent}");
}

// Q15
Console.WriteLine("\n=== Q15 ===");
var gpaLeaderboard = db.StudentList
    .Where(student => student.CurrentGpa.HasValue)
    .OrderByDescending(student => student.CurrentGpa)
    .ThenBy(student => student.StudentNumber)
    .Index()
    .Select(entry => new
    {
        Rank = entry.Index + 1,
        entry.Item.StudentNumber,
        StudentName = $"{entry.Item.User.FirstName} {entry.Item.User.LastName}",
        Gpa = entry.Item.CurrentGpa!.Value
    })
    .ToList();

var q15Page3 = gpaLeaderboard.Skip(20).Take(10);
var q15Rank100 = gpaLeaderboard.ElementAtOrDefault(99);

foreach (var row in q15Page3)
{
    Console.WriteLine($"{row.Rank} | {row.StudentNumber} | {row.StudentName} | {row.Gpa:F2}");
}
if (q15Rank100 != null)
{
    Console.WriteLine($"{q15Rank100.Rank} | {q15Rank100.StudentNumber} | {q15Rank100.StudentName} | {q15Rank100.Gpa:F2}");
}

// Q16
Console.WriteLine("\n=== Q16 ===");
var mostGradedCourse = db.EnrollmentList
    .Where(enrollment => enrollment.FinalScore.HasValue)
    .GroupBy(enrollment => enrollment.Section.Course)
    .MaxBy(group => group.Count())!
    .Key;

var lastFourGradedTerms = db.EnrollmentList
    .Where(enrollment => enrollment.Section.CourseId == mostGradedCourse.Id && enrollment.FinalScore.HasValue)
    .GroupBy(enrollment => enrollment.Section.Term)
    .OrderBy(group => group.Key.StartDate)
    .Select(group => new
    {
        group.Key.TermCode,
        AverageScore = group.Average(enrollment => enrollment.FinalScore!.Value)
    })
    .TakeLast(4)
    .ToList();

var q16 = lastFourGradedTerms
    .Zip(
        lastFourGradedTerms.Skip(1),
        (previousTerm, currentTermInfo) => new
        {
            CourseCode = mostGradedCourse.Code,
            Term = currentTermInfo.TermCode,
            currentTermInfo.AverageScore,
            Change = currentTermInfo.AverageScore - previousTerm.AverageScore
        })
    .ToList();

foreach (var row in q16)
{
    Console.WriteLine($"{row.CourseCode} | {row.Term} | {row.AverageScore:F2} | {row.Change:+0.00;-0.00;0.00}");
}

// Q17
Console.WriteLine("\n=== Q17 ===");
var mobileWalletStudentIds = db.PaymentList
    .Where(payment => payment.PaymentMethod.Code == "WALLET")
    .Select(payment => payment.Invoice.StudentId)
    .ToHashSet();

var q17 = db.InvoiceList
    .Where(invoice =>
        mobileWalletStudentIds.Contains(invoice.StudentId) &&
        invoice.TotalAmount > invoice.PaidAmount)
    .GroupBy(invoice => invoice.Student)
    .Select(group => new
    {
        group.Key.StudentNumber,
        StudentName = $"{group.Key.User.FirstName} {group.Key.User.LastName}",
        OpenInvoices = group.Count(),
        Remaining = group.Sum(invoice => invoice.TotalAmount - invoice.PaidAmount)
    })
    .OrderByDescending(row => row.Remaining)
    .ThenBy(row => row.StudentNumber)
    .ToList();

foreach (var row in q17)
{
    Console.WriteLine($"{row.StudentNumber} | {row.StudentName} | {row.OpenInvoices} | {row.Remaining:N0}");
}

// Q18
Console.WriteLine("\n=== Q18 ===");
var q18 = db.EnrollmentList
    .OrderByDescending(enrollment => enrollment.EnrolledAtUtc)
    .ThenByDescending(enrollment => enrollment.Id)
    .DistinctBy(enrollment => enrollment.StudentId)
    .Where(enrollment => enrollment.EnrollmentStatus.Code is "DROPPED" or "WITHDRAWN")
    .OrderBy(enrollment => enrollment.Student.StudentNumber)
    .Select(enrollment => new
    {
        enrollment.Student.StudentNumber,
        CourseCode = enrollment.Section.Course.Code,
        Status = enrollment.EnrollmentStatus.Name,
        EnrolledOn = enrollment.EnrolledAtUtc
    })
    .ToList();

foreach (var row in q18)
{
    Console.WriteLine($"{row.StudentNumber} | {row.CourseCode} | {row.Status} | {row.EnrolledOn:yyyy-MM-dd}");
}

// Q19
Console.WriteLine("\n=== Q19 ===");
var q19 = db.AttemptAnswerList
    .Where(answer => answer.SelectedChoice != null)
    .GroupBy(answer => answer.Question)
    .Where(group => group.Count() >= 50)
    .Select(group =>
    {
        var totalAnswers = group.Count();
        var correctAnswers = group.Count(answer => answer.SelectedChoice!.IsCorrect);
        var prompt = group.Key.Prompt;
        return new
        {
            QuestionId = group.Key.Id,
            Prompt = prompt.Length > 30 ? prompt[..30] + "…" : prompt,
            Answers = totalAnswers,
            CorrectPercent = correctAnswers * 100.0 / totalAnswers
        };
    })
    .OrderBy(row => row.CorrectPercent)
    .ThenBy(row => row.QuestionId)
    .Take(10)
    .ToList();

foreach (var row in q19)
{
    Console.WriteLine($"{row.QuestionId} | {row.Prompt} | {row.Answers} | {row.CorrectPercent:F1}%");
}

// Q20
Console.WriteLine("\n=== Q20 ===");
var q20 = db.ProgramMembershipList
    .Where(membership => membership.IsActive && !membership.IsDeleted)
    .Select(membership => new
    {
        Membership = membership,
        FirstTermRequiredCourses = membership.Program.ProgramCourses
            .Where(programCourse => programCourse.IsRequired && programCourse.RecommendedTerm == 1)
            .ToList()
    })
    .Where(item =>
        item.FirstTermRequiredCourses.Count > 0 &&
        item.FirstTermRequiredCourses.All(requiredCourse =>
            item.Membership.Student.Enrollments.Any(enrollment =>
                enrollment.Section.CourseId == requiredCourse.CourseId &&
                enrollment.EnrollmentStatus.Code == "COMPLETED" &&
                enrollment.FinalScore >= requiredCourse.Course.PassingScore)))
    .OrderBy(item => item.Membership.Program.Code)
    .ThenBy(item => item.Membership.Student.StudentNumber)
    .Select(item => new
    {
        ProgramCode = item.Membership.Program.Code,
        item.Membership.Student.StudentNumber,
        StudentName = $"{item.Membership.Student.User.FirstName} {item.Membership.Student.User.LastName}",
        FirstTermCourses = item.FirstTermRequiredCourses.Count
    })
    .ToList();

foreach (var row in q20)
{
    Console.WriteLine($"{row.ProgramCode} | {row.StudentNumber} | {row.StudentName} | {row.FirstTermCourses}");
}