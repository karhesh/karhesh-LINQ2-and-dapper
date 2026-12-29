using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

Console.OutputEncoding = Encoding.UTF8;

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false)
    .Build();

var connectionString = configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found in appsettings.json.");

RepoDb.SqlServerGlobalConfiguration.UseSqlServer(RepoDb.GlobalConfiguration.Setup());

// D01
Console.WriteLine("=== D01 ===");
{
    using var connection = new SqlConnection(connectionString);

    var filteredPage1 = await SearchCoursesAsync(
        connection,
        departmentCode: "CS",
        titleWord: "data",
        minCreditHours: 3,
        pageNumber: 1,
        pageSize: 10);

    foreach (var course in filteredPage1)
    {
        Console.WriteLine($"1 | {course.Code} | {course.Title} | {course.CreditHours} | {course.DepartmentName}");
    }

    var unfilteredPage2 = await SearchCoursesAsync(
        connection,
        departmentCode: null,
        titleWord: null,
        minCreditHours: null,
        pageNumber: 2,
        pageSize: 10);

    foreach (var course in unfilteredPage2)
    {
        Console.WriteLine($"2 | {course.Code} | {course.Title} | {course.CreditHours} | {course.DepartmentName}");
    }
}

// D02
Console.WriteLine("\n=== D02 ===");
{
    using var connection = new SqlConnection(connectionString);

    // Why SingleOrDefault and not FirstOrDefault for an e-mail?
    // An e-mail address must uniquely identify a single user account.
    // QuerySingleOrDefaultAsync returns null when 0 rows match, returns the user when 1 row matches,
    // and throws an exception if 2+ rows share the same e-mail — immediately catching a duplicate-account
    // data integrity bug instead of silently picking an arbitrary row like FirstOrDefault would.
    var existingEmail = await connection.QueryFirstAsync<string>(
        "SELECT TOP 1 Email FROM [identity].Users WHERE IsDeleted = 0 ORDER BY Id");

    foreach (var emailToTry in new[] { existingEmail, "ghost@simulation.academy" })
    {
        var user = await connection.QuerySingleOrDefaultAsync<LoginUser>(
            """
            SELECT Id, FirstName, Status
            FROM [identity].Users
            WHERE Email = @Email AND IsDeleted = 0
            """,
            new { Email = emailToTry });

        if (user is not null)
        {
            Console.WriteLine($"welcome {user.FirstName}");
        }
        else
        {
            Console.WriteLine("wrong e-mail or password");
        }
    }
}

// D03
Console.WriteLine("\n=== D03 ===");
{
    using var connection = new SqlConnection(connectionString);

    const string courseCode = "CS999";
    var existingCourseId = await connection.QueryFirstOrDefaultAsync<int?>(
        "SELECT Id FROM academic.Courses WHERE Code = @Code",
        new { Code = courseCode });

    int courseId;
    if (existingCourseId.HasValue)
    {
        courseId = existingCourseId.Value;
        Console.WriteLine($"{courseCode} already exists (Id {courseId})");
    }
    else
    {
        var csDepartmentId = await connection.QuerySingleAsync<int>(
            "SELECT Id FROM academic.Departments WHERE Code = @Code",
            new { Code = "CS" });

        courseId = await connection.ExecuteScalarAsync<int>(
            """
            INSERT INTO academic.Courses (DepartmentId, Code, Title, CreditHours)
            OUTPUT INSERTED.Id
            VALUES (@DepartmentId, @Code, @Title, @CreditHours)
            """,
            new
            {
                DepartmentId = csDepartmentId,
                Code = courseCode,
                Title = "Cloud Security",
                CreditHours = 3m
            });

        Console.WriteLine($"created {courseCode}, Id {courseId}");
    }

    const string updatedTitle = "Cloud Security Engineering";
    const decimal updatedHours = 4m;

    var updatedRows = await connection.ExecuteAsync(
        """
        UPDATE academic.Courses
        SET Title = @Title,
            CreditHours = @CreditHours
        WHERE Id = @Id
          AND (Title <> @Title OR CreditHours <> @CreditHours)
        """,
        new
        {
            Id = courseId,
            Title = updatedTitle,
            CreditHours = updatedHours
        });

    Console.WriteLine(updatedRows == 0
        ? "0 rows updated: already up to date"
        : $"{updatedRows} {(updatedRows == 1 ? "row" : "rows")} updated");

    var verifiedCourse = await connection.QuerySingleAsync<CourseSummary>(
        """
        SELECT Code, Title, CreditHours
        FROM academic.Courses
        WHERE Id = @Id
        """,
        new { Id = courseId });

    Console.WriteLine($"{verifiedCourse.Code} | {verifiedCourse.Title} | {verifiedCourse.CreditHours:0.##} h");
}

// D04
Console.WriteLine("\n=== D04 ===");
{
    using var connection = new SqlConnection(connectionString);

    var dashboard = await connection.QuerySingleAsync<Dashboard>(
        """
        SELECT
            (SELECT COUNT(*)
             FROM [identity].StudentProfiles studentProfile
             JOIN [identity].Users userAccount ON userAccount.Id = studentProfile.UserId
             WHERE userAccount.Status = @ActiveUserStatus
               AND userAccount.IsDeleted = 0) AS ActiveStudents,
            (SELECT COUNT(*)
             FROM delivery.Sections section
             WHERE section.TermId = (
                 SELECT TOP 1 term.Id
                 FROM delivery.AcademicTerms term
                 WHERE term.Status = @CurrentTermStatus
                 ORDER BY term.StartDate DESC
             )
               AND section.Status IN @OpenSectionStatuses) AS OpenSections,
            (SELECT COUNT(*)
             FROM finance.Invoices invoice
             WHERE invoice.TotalAmount > invoice.PaidAmount
               AND invoice.Status <> @VoidInvoiceStatus) AS UnpaidInvoices
        """,
        new
        {
            ActiveUserStatus = (byte)1,
            CurrentTermStatus = (byte)1,
            OpenSectionStatuses = new[] { 1, 2 },
            VoidInvoiceStatus = (byte)6
        });

    Console.WriteLine($"{dashboard.ActiveStudents} | {dashboard.OpenSections} | {dashboard.UnpaidInvoices}");
}

// D05
Console.WriteLine("\n=== D05 ===");
{
    using var connection = new SqlConnection(connectionString);

    var currentTermId = await connection.QuerySingleAsync<int>(
        """
        SELECT TOP 1 Id
        FROM delivery.AcademicTerms
        WHERE Status = @Status
        ORDER BY StartDate DESC
        """,
        new { Status = (byte)1 });

    var oldStopwatch = Stopwatch.StartNew();
    var oldLines = new List<string>();
    {
        var sections = await connection.QueryAsync<Section>(
            "SELECT * FROM delivery.Sections WHERE TermId = @TermId",
            new { TermId = currentTermId });

        foreach (var section in sections)
        {
            var course = await connection.QueryFirstAsync<Course>(
                "SELECT * FROM academic.Courses WHERE Id = @Id",
                new { Id = section.CourseId });

            var students = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM delivery.Enrollments WHERE SectionId = @Id",
                new { Id = section.Id });

            oldLines.Add($"{section.SectionCode} | {course.Code} | {course.Title} | {students}");
        }
    }
    oldStopwatch.Stop();

    // This code suffers from the N+1 query problem (specifically 2N+1 queries):
    // 1 query fetches all N sections, then the foreach loop executes 2 additional database round-trips
    // per section (one SELECT * on academic.Courses and one COUNT(*) on delivery.Enrollments).
    // As the term grows, the number of SQL round-trips scales linearly (1 + 2N), and each COUNT(*)
    // repeatedly hits the large Enrollments table while SELECT * pulls unneeded columns.

    var newStopwatch = Stopwatch.StartNew();
    var newRows = (await connection.QueryAsync<SectionListRow>(
        """
        SELECT
            section.SectionCode,
            course.Code AS CourseCode,
            course.Title AS CourseTitle,
            COUNT(enrollment.Id) AS Students
        FROM delivery.Sections section
        JOIN academic.Courses course ON course.Id = section.CourseId
        LEFT JOIN delivery.Enrollments enrollment ON enrollment.SectionId = section.Id
        WHERE section.TermId = @TermId
        GROUP BY section.Id, section.SectionCode, course.Code, course.Title
        ORDER BY section.Id
        """,
        new { TermId = currentTermId })).ToList();
    newStopwatch.Stop();

    foreach (var row in newRows)
    {
        Console.WriteLine($"{row.SectionCode} | {row.CourseCode} | {row.CourseTitle} | {row.Students}");
    }

    Console.WriteLine($"old ({oldLines.Count} rows) took {oldStopwatch.ElapsedMilliseconds} ms");
    Console.WriteLine($"new ({newRows.Count} rows) took {newStopwatch.ElapsedMilliseconds} ms");
}

// D06
Console.WriteLine("\n=== D06 ===");
{
    using var connection = new SqlConnection(connectionString);

    var currentTermId = await connection.QuerySingleAsync<int>(
        """
        SELECT TOP 1 Id
        FROM delivery.AcademicTerms
        WHERE Status = @Status
        ORDER BY StartDate DESC
        """,
        new { Status = (byte)1 });

    // How did Dapper know where the Course columns start?
    // Dapper's default splitOn column name is "Id". As Dapper reads columns from left to right,
    // it maps columns into Section until it reaches the next column named "Id" (course.Id),
    // where it automatically splits and begins mapping the remaining columns into Course.
    var sectionsWithCourses = await connection.QueryAsync<Section, Course, Section>(
        """
        SELECT
            section.Id,
            section.CourseId,
            section.TermId,
            section.SectionCode,
            section.Capacity,
            section.Location,
            section.Status,
            course.Id,
            course.DepartmentId,
            course.Code,
            course.Title,
            course.CreditHours,
            course.IsActive
        FROM delivery.Sections section
        JOIN academic.Courses course ON course.Id = section.CourseId
        WHERE section.TermId = @TermId
        ORDER BY section.SectionCode
        """,
        (section, course) =>
        {
            section.Course = course;
            return section;
        },
        new { TermId = currentTermId });

    foreach (var section in sectionsWithCourses)
    {
        Console.WriteLine($"{section.SectionCode} → {section.Course.Title}");
    }
}

// D07
Console.WriteLine("\n=== D07 ===");
{
    using var connection = new SqlConnection(connectionString);

    var currentTermId = await connection.QuerySingleAsync<int>(
        """
        SELECT TOP 1 Id
        FROM delivery.AcademicTerms
        WHERE Status = @Status
        ORDER BY StartDate DESC
        """,
        new { Status = (byte)1 });

    // What happens if you remove splitOn, and why?
    // Without splitOn, Dapper defaults to splitting each object on a column named "Id".
    // Because neither the StudentProfile columns (starting at StudentNumber) nor the User columns
    // (starting at FirstName) start with an "Id" column, Dapper cannot find the split boundaries
    // for StudentProfile and User and fails to map them (throwing an ArgumentException / returning
    // null/empty objects for the second and third types).
    var topUnpaidInvoices = await connection.QueryAsync<Invoice, StudentProfile, User, Invoice>(
        """
        SELECT TOP (@TopCount)
            invoice.Id,
            invoice.InvoiceNumber,
            invoice.TotalAmount,
            invoice.PaidAmount,
            invoice.Status,
            studentProfile.StudentNumber,
            studentProfile.CurrentGpa,
            userAccount.FirstName,
            userAccount.LastName,
            userAccount.Email
        FROM finance.Invoices invoice
        JOIN [identity].StudentProfiles studentProfile ON studentProfile.Id = invoice.StudentId
        JOIN [identity].Users userAccount ON userAccount.Id = studentProfile.UserId
        WHERE invoice.TermId = @TermId
          AND invoice.TotalAmount > invoice.PaidAmount
          AND invoice.Status <> @VoidStatus
        ORDER BY (invoice.TotalAmount - invoice.PaidAmount) DESC, invoice.Id
        """,
        (invoice, studentProfile, userAccount) =>
        {
            studentProfile.User = userAccount;
            invoice.Student = studentProfile;
            return invoice;
        },
        new
        {
            TopCount = 10,
            TermId = currentTermId,
            VoidStatus = (byte)6
        },
        splitOn: "StudentNumber,FirstName");

    foreach (var invoice in topUnpaidInvoices)
    {
        var remaining = invoice.TotalAmount - invoice.PaidAmount;
        Console.WriteLine(
            $"{invoice.InvoiceNumber} | {invoice.Student.StudentNumber} | {invoice.Student.User.FirstName} {invoice.Student.User.LastName} | {invoice.Student.User.Email} | {remaining:N2}");
    }
}

// D08
Console.WriteLine("\n=== D08 ===");
{
    using var connection = new SqlConnection(connectionString);
    await connection.OpenAsync();

    var oldestUnpaid = await connection.QuerySingleAsync<Invoice>(
        """
        SELECT TOP 1 Id, InvoiceNumber, TotalAmount, PaidAmount, Status
        FROM finance.Invoices
        WHERE TotalAmount > PaidAmount
          AND Status NOT IN @ExcludedStatuses
        ORDER BY CreatedAtUtc, Id
        """,
        new { ExcludedStatuses = new[] { 4, 6 } });

    var cashierUserId = await connection.QuerySingleAsync<long>(
        "SELECT TOP 1 Id FROM [identity].Users WHERE IsDeleted = 0 ORDER BY Id");

    var cashMethodId = await connection.QuerySingleAsync<byte>(
        "SELECT Id FROM ref.PaymentMethods WHERE Code = @Code",
        new { Code = "CASH" });

    var initialRemaining = oldestUnpaid.TotalAmount - oldestUnpaid.PaidAmount;
    var firstPayment = Math.Min(500m, initialRemaining > 500m ? 500m : Math.Round(initialRemaining / 2m, 2));

    await TryRecordPaymentAsync(connection, oldestUnpaid.Id, oldestUnpaid.InvoiceNumber, firstPayment, cashMethodId, cashierUserId);

    var remainingAfterFirst = await connection.ExecuteScalarAsync<decimal>(
        "SELECT TotalAmount - PaidAmount FROM finance.Invoices WHERE Id = @Id",
        new { oldestUnpaid.Id });

    await TryRecordPaymentAsync(connection, oldestUnpaid.Id, oldestUnpaid.InvoiceNumber, remainingAfterFirst + 1000m, cashMethodId, cashierUserId);

    await TryRecordPaymentAsync(connection, oldestUnpaid.Id, oldestUnpaid.InvoiceNumber, 0m, cashMethodId, cashierUserId);

    await TryRecordPaymentAsync(connection, oldestUnpaid.Id, oldestUnpaid.InvoiceNumber, remainingAfterFirst, cashMethodId, cashierUserId);
}

// D09
Console.WriteLine("\n=== D09 ===");
{
    using var connection = new SqlConnection(connectionString);

    var termStats = await connection.QueryAsync<TermStats>(
        """
        SELECT
            term.TermCode,
            SUM(CASE WHEN status.Code = @EnrolledCode THEN 1 ELSE 0 END) AS Enrolled,
            SUM(CASE WHEN status.Code = @CompletedCode THEN 1 ELSE 0 END) AS Completed,
            SUM(CASE WHEN status.Code = @FailedCode THEN 1 ELSE 0 END) AS Failed,
            AVG(enrollment.FinalScore) AS AverageScore
        FROM delivery.Enrollments enrollment
        JOIN delivery.Sections section ON section.Id = enrollment.SectionId
        JOIN academic.Courses course ON course.Id = section.CourseId
        JOIN delivery.AcademicTerms term ON term.Id = section.TermId
        JOIN ref.EnrollmentStatuses status ON status.Id = enrollment.EnrollmentStatusId
        WHERE course.Code = @CourseCode
        GROUP BY term.Id, term.TermCode, term.StartDate
        HAVING COUNT(*) >= @MinEnrollments
        ORDER BY term.StartDate
        """,
        new
        {
            CourseCode = "CS101",
            EnrolledCode = "ENROLLED",
            CompletedCode = "COMPLETED",
            FailedCode = "FAILED",
            MinEnrollments = 20
        });

    foreach (var stat in termStats)
    {
        var avgText = stat.AverageScore.HasValue ? $"{stat.AverageScore.Value:F2}" : "N/A";
        Console.WriteLine($"{stat.TermCode} | {stat.Enrolled} | {stat.Completed} | {stat.Failed} | {avgText}");
    }
}

// D10
Console.WriteLine("\n=== D10 ===");
{
    using var connection = new SqlConnection(connectionString);

    string[] codesToRetire = ["CS999", "OLD101", "OLD102"];

    for (var run = 1; run <= 2; run++)
    {
        var retiredCount = await connection.ExecuteAsync(
            """
            UPDATE academic.Courses
            SET IsActive = 0
            WHERE Code IN @Codes
              AND IsActive = 1
            """,
            new { Codes = codesToRetire });

        var label = run == 1 ? "first" : "second";
        Console.WriteLine($"{label}: {retiredCount} {(retiredCount == 1 ? "course" : "courses")} retired");
    }
}

// B01
Console.WriteLine("\n=== B01 ===");
{
    using var connection = new SqlConnection(connectionString);
    await connection.OpenAsync();

    var excelPath = FindStudentUpdatesExcelPath();

    var existingStudents = (await connection.QueryAsync<ExistingStudentGpa>(
        "SELECT StudentNumber, CurrentGpa FROM [identity].StudentProfiles")).ToList();

    var existingStudentNumbers = new HashSet<string>(
        existingStudents.Select(student => student.StudentNumber),
        StringComparer.OrdinalIgnoreCase);

    var currentGpaByStudentNumber = existingStudents.ToDictionary(
        student => student.StudentNumber,
        student => student.CurrentGpa,
        StringComparer.OrdinalIgnoreCase);

    int rowsInFile = 0;
    int unknownStudentRejects = 0;
    int invalidGpaRejects = 0;
    int duplicatesRemoved = 0;
    var validUpdatesByStudent = new Dictionary<string, StudentProfileUpdate>(StringComparer.OrdinalIgnoreCase);

    using (var workbook = new XLWorkbook(excelPath))
    {
        var worksheet = workbook.Worksheet("Students");
        var lastRowUsed = worksheet.LastRowUsed()?.RowNumber() ?? 1;

        for (var rowNumber = 2; rowNumber <= lastRowUsed; rowNumber++)
        {
            var row = worksheet.Row(rowNumber);
            var rawStudentNumber = row.Cell(1).GetString();
            var rawGpa = row.Cell(2).GetString().Trim();
            var rawPhone = row.Cell(3).GetString().Trim();

            if (string.IsNullOrWhiteSpace(rawStudentNumber) &&
                string.IsNullOrWhiteSpace(rawGpa) &&
                string.IsNullOrWhiteSpace(rawPhone))
            {
                continue;
            }

            rowsInFile++;

            var studentNumber = rawStudentNumber.Trim();

            decimal? parsedGpa = null;
            if (!string.IsNullOrEmpty(rawGpa))
            {
                if (!decimal.TryParse(rawGpa, NumberStyles.Number, CultureInfo.InvariantCulture, out var gpaValue) ||
                    gpaValue < 0m || gpaValue > 4m)
                {
                    invalidGpaRejects++;
                    Console.WriteLine($"Rejected row {rowNumber}: invalid GPA '{rawGpa}' for student '{studentNumber}'");
                    continue;
                }

                parsedGpa = gpaValue;
            }

            if (!existingStudentNumbers.Contains(studentNumber))
            {
                unknownStudentRejects++;
                if (unknownStudentRejects <= 20)
                {
                    Console.WriteLine($"Rejected row {rowNumber}: unknown student number '{studentNumber}'");
                }
                continue;
            }

            var finalGpa = parsedGpa ?? currentGpaByStudentNumber[studentNumber];
            string? finalPhone = string.IsNullOrEmpty(rawPhone) ? null : rawPhone;

            if (validUpdatesByStudent.ContainsKey(studentNumber))
            {
                duplicatesRemoved++;
            }

            validUpdatesByStudent[studentNumber] = new StudentProfileUpdate
            {
                StudentNumber = studentNumber,
                CurrentGpa = finalGpa,
                EmergencyContactPhone = finalPhone
            };
        }
    }

    if (unknownStudentRejects > 20)
    {
        Console.WriteLine($"... ({unknownStudentRejects - 20:N0} additional unknown student number rows omitted from console output)");
    }

    var updatesToSave = validUpdatesByStudent.Values.ToList();
    int updatedInDatabase = 0;

    if (updatesToSave.Count > 0)
    {
        var updateTable = new DataTable();
        updateTable.Columns.Add("StudentNumber", typeof(string));
        updateTable.Columns.Add("CurrentGpa", typeof(decimal));
        updateTable.Columns.Add("EmergencyContactPhone", typeof(string));

        foreach (var update in updatesToSave)
        {
            updateTable.Rows.Add(
                update.StudentNumber,
                update.CurrentGpa.HasValue ? update.CurrentGpa.Value : DBNull.Value,
                update.EmergencyContactPhone is not null ? update.EmergencyContactPhone : DBNull.Value);
        }

        using var bulkTransaction = connection.BeginTransaction();
        try
        {
            updatedInDatabase = await RepoDb.SqlConnectionExtension.BulkUpdateAsync(
                connection,
                "[identity].[StudentProfiles]",
                updateTable,
                qualifiers: RepoDb.Field.From("StudentNumber"),
                transaction: bulkTransaction);

            bulkTransaction.Commit();
        }
        catch
        {
            bulkTransaction.Rollback();
            throw;
        }
    }

    var totalRejected = unknownStudentRejects + invalidGpaRejects;
    Console.WriteLine($"Rows in file: {rowsInFile:N0}");
    Console.WriteLine($"Rejected: {totalRejected:N0} ({unknownStudentRejects:N0} unknown student number, {invalidGpaRejects:N0} invalid GPA)");
    Console.WriteLine($"Duplicates removed: {duplicatesRemoved:N0}");
    Console.WriteLine($"Sent to database: {updatesToSave.Count:N0}");
    Console.WriteLine($"Updated in database: {updatedInDatabase:N0}");
}

static async Task<IEnumerable<CourseRow>> SearchCoursesAsync(
    SqlConnection connection,
    string? departmentCode,
    string? titleWord,
    decimal? minCreditHours,
    int pageNumber,
    int pageSize = 10)
{
    var parameters = new DynamicParameters();
    var whereConditions = new List<string>();

    if (!string.IsNullOrWhiteSpace(departmentCode))
    {
        whereConditions.Add("department.Code = @DepartmentCode");
        parameters.Add("DepartmentCode", departmentCode.Trim());
    }

    if (!string.IsNullOrWhiteSpace(titleWord))
    {
        whereConditions.Add("course.Title LIKE @TitlePattern");
        parameters.Add("TitlePattern", $"%{titleWord.Trim()}%");
    }

    if (minCreditHours.HasValue)
    {
        whereConditions.Add("course.CreditHours >= @MinCreditHours");
        parameters.Add("MinCreditHours", minCreditHours.Value);
    }

    parameters.Add("PageNumber", pageNumber);
    parameters.Add("PageSize", pageSize);

    var whereClause = whereConditions.Count > 0
        ? "WHERE " + string.Join(" AND ", whereConditions)
        : string.Empty;

    var sql = $"""
        SELECT
            course.Code,
            course.Title,
            course.CreditHours,
            department.Name AS DepartmentName
        FROM academic.Courses course
        JOIN academic.Departments department ON department.Id = course.DepartmentId
        {whereClause}
        ORDER BY course.Title, course.Code
        OFFSET (@PageNumber - 1) * @PageSize ROWS
        FETCH NEXT @PageSize ROWS ONLY
        """;

    return await connection.QueryAsync<CourseRow>(sql, parameters);
}

static async Task TryRecordPaymentAsync(
    SqlConnection connection,
    long invoiceId,
    string invoiceNumber,
    decimal amount,
    byte paymentMethodId,
    long createdByUserId)
{
    if (amount <= 0)
    {
        Console.WriteLine("rejected: amount must be more than 0");
        return;
    }

    using var transaction = connection.BeginTransaction();
    try
    {
        var newPaymentId = await connection.ExecuteScalarAsync<long>(
            """
            INSERT INTO finance.Payments
                (InvoiceId, PaymentMethodId, Amount, CurrencyCode, ExternalReference, PaidAtUtc, CreatedByUserId, Kind, Status)
            OUTPUT INSERTED.Id
            VALUES
                (@InvoiceId, @PaymentMethodId, @Amount, @CurrencyCode, @ExternalReference, SYSUTCDATETIME(), @CreatedByUserId, @Kind, @Status)
            """,
            new
            {
                InvoiceId = invoiceId,
                PaymentMethodId = paymentMethodId,
                Amount = amount,
                CurrencyCode = "EGP",
                ExternalReference = $"CASH-{invoiceId}-{Guid.NewGuid():N}"[..32],
                CreatedByUserId = createdByUserId,
                Kind = (byte)1,
                Status = (byte)2
            },
            transaction: transaction);

        var updatedRows = await connection.ExecuteAsync(
            """
            UPDATE finance.Invoices
            SET PaidAmount = PaidAmount + @Amount
            WHERE Id = @Id
              AND TotalAmount - PaidAmount >= @Amount
            """,
            new { Id = invoiceId, Amount = amount },
            transaction: transaction);

        if (updatedRows == 0)
        {
            transaction.Rollback();

            var paymentCount = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM finance.Payments WHERE InvoiceId = @InvoiceId",
                new { InvoiceId = invoiceId });

            Console.WriteLine($"rolled back: payment is more than the remaining amount (payments still {paymentCount})");
            return;
        }

        var remaining = await connection.ExecuteScalarAsync<decimal>(
            "SELECT TotalAmount - PaidAmount FROM finance.Invoices WHERE Id = @Id",
            new { Id = invoiceId },
            transaction: transaction);

        if (remaining == 0m)
        {
            await connection.ExecuteAsync(
                "UPDATE finance.Invoices SET Status = @PaidStatus WHERE Id = @Id",
                new { Id = invoiceId, PaidStatus = (byte)4 },
                transaction: transaction);

            transaction.Commit();
            Console.WriteLine($"payment {newPaymentId} recorded, invoice {invoiceNumber} is fully paid");
        }
        else
        {
            transaction.Commit();
            Console.WriteLine($"payment {newPaymentId} recorded, remaining {remaining:N2} EGP");
        }
    }
    catch
    {
        transaction.Rollback();
        throw;
    }
}

static string FindStudentUpdatesExcelPath()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
        var candidate = Path.Combine(directory.FullName, "LmsLinq", "student-updates.xlsx");
        if (File.Exists(candidate))
        {
            return candidate;
        }

        directory = directory.Parent;
    }

    throw new FileNotFoundException("Could not locate LmsLinq/student-updates.xlsx from the application directory.");
}

public sealed record CourseRow(string Code, string Title, decimal CreditHours, string DepartmentName);
public sealed record LoginUser(long Id, string FirstName, byte Status);
public sealed record CourseSummary(string Code, string Title, decimal CreditHours);
public sealed record Dashboard(int ActiveStudents, int OpenSections, int UnpaidInvoices);
public sealed record SectionListRow(string SectionCode, string CourseCode, string CourseTitle, int Students);
public sealed record TermStats(string TermCode, int Enrolled, int Completed, int Failed, decimal? AverageScore);
public sealed record ExistingStudentGpa(string StudentNumber, decimal? CurrentGpa);

public sealed class Course
{
    public int Id { get; set; }
    public int DepartmentId { get; set; }
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public decimal CreditHours { get; set; }
    public bool IsActive { get; set; }
}

public sealed class Section
{
    public long Id { get; set; }
    public int CourseId { get; set; }
    public int TermId { get; set; }
    public string SectionCode { get; set; } = "";
    public short Capacity { get; set; }
    public string? Location { get; set; }
    public byte Status { get; set; }
    public Course Course { get; set; } = null!;
}

public sealed class User
{
    public long Id { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
}

public sealed class StudentProfile
{
    public long Id { get; set; }
    public string StudentNumber { get; set; } = "";
    public decimal? CurrentGpa { get; set; }
    public User User { get; set; } = null!;
}

public sealed class Invoice
{
    public long Id { get; set; }
    public string InvoiceNumber { get; set; } = "";
    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public byte Status { get; set; }
    public StudentProfile Student { get; set; } = null!;
}

[RepoDb.Attributes.Map("[identity].[StudentProfiles]")]
public sealed class StudentProfileUpdate
{
    public string StudentNumber { get; set; } = "";
    public decimal? CurrentGpa { get; set; }
    public string? EmergencyContactPhone { get; set; }
}
