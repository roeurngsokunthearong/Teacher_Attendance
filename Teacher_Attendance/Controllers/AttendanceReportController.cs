using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Teacher_Attendance.Models;
using Teacher_Attendance.Services;

namespace Teacher_Attendance.Controllers;

[Authorize]
public class AttendanceReportController(
    AttendanceDbContext context,
    IOracleAttendanceService oracleService,
    IAuditLogger? auditLogger = null) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int? year, int? month)
    {
        var targetYear = year ?? DateTime.Today.Year;
        var targetMonth = month ?? DateTime.Today.Month;

        ViewBag.Year = targetYear;
        ViewBag.Month = targetMonth;

        var teachers = await context.Teachers
            .AsNoTracking()
            .Where(t => t.Status != "STOPPED")
            .OrderBy(t => t.TeacherCode)
            .ToListAsync();

        return View(teachers);
    }

    [HttpGet]
    public async Task<IActionResult> ExportAttendanceExcel(int? year, int? month)
    {
        var targetYear = year ?? DateTime.Today.Year;
        var targetMonth = month ?? DateTime.Today.Month;

        var teachers = await context.Teachers
            .AsNoTracking()
            .Where(t => t.Status != "STOPPED")
            .OrderBy(t => t.TeacherCode)
            .ToListAsync();

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add($"Attendance_{targetYear}_{targetMonth:D2}");
        ws.ShowGridLines = true;

        // ពណ៌អត្តសញ្ញាណ BELTEI
        var navy = XLColor.FromHtml("#1E3A8A");
        var gold = XLColor.FromHtml("#D97706");
        var skyBorder = XLColor.FromHtml("#CBD5E1");
        var zebra = XLColor.FromHtml("#EFF6FF");
        var totalFill = XLColor.FromHtml("#DBEAFE");

        // 1. Logo សាលា
        var logoPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "beltei-logo.png");
        if (System.IO.File.Exists(logoPath))
        {
            await using var logoStream = System.IO.File.OpenRead(logoPath);
            ws.AddPicture(logoStream)
                .MoveTo(ws.Cell("A1"), 8, 4)
                .WithSize(68, 80);
        }

        // 2. ក្បាលសំបុត្រខ្មែរ - អង់គ្លេស
        var khTitle = ws.Range("B1:H1").Merge();
        khTitle.Value = "សាកលវិទ្យាល័យ ប៊ែលធី អន្តរជាតិ";
        khTitle.Style.Font.FontName = "Khmer OS Siemreap";
        khTitle.Style.Font.Bold = true;
        khTitle.Style.Font.FontSize = 16;
        khTitle.Style.Font.FontColor = navy;
        khTitle.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        khTitle.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        var enTitle = ws.Range("B2:H2").Merge();
        enTitle.Value = "BELTEI INTERNATIONAL UNIVERSITY";
        enTitle.Style.Font.FontName = "Calibri";
        enTitle.Style.Font.Bold = true;
        enTitle.Style.Font.FontSize = 13;
        enTitle.Style.Font.FontColor = gold;
        enTitle.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        enTitle.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        var motto = ws.Range("B3:H3").Merge();
        motto.Value = "គុណភាព ប្រសិទ្ធភាព ឧត្តមភាព សីលធម៌ គុណធម៌ | QUALITY, EFFICIENCY, EXCELLENCE, MORALITY, VIRTUE";
        motto.Style.Font.FontName = "Khmer OS Siemreap";
        motto.Style.Font.Italic = true;
        motto.Style.Font.FontSize = 9;
        motto.Style.Font.FontColor = XLColor.Gray;
        motto.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        motto.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        ws.Range("A4:H4").Style.Border.BottomBorder = XLBorderStyleValues.Thick;
        ws.Range("A4:H4").Style.Border.BottomBorderColor = gold;

        // 3. ចំណងជើងរបាយការណ៍
        var reportTitle = ws.Range("A6:H6").Merge();
        reportTitle.Value = $"របាយការណ៍វត្តមានគ្រូបង្រៀនប្រចាំខែ {targetMonth:D2}/{targetYear} (Monthly Attendance Report)";
        reportTitle.Style.Font.FontName = "Khmer OS Siemreap";
        reportTitle.Style.Font.Bold = true;
        reportTitle.Style.Font.FontSize = 12;
        reportTitle.Style.Font.FontColor = navy;
        reportTitle.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        reportTitle.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        // 4. ក្បាលតារាង
        string[] headers = ["No.", "TeacherCode", "FullName", "Department", "ShiftName", "Year", "Month", "MonthlyLateCount"];
        const int headerRow = 8;
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(headerRow, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.FontName = "Calibri";
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = navy;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin);
            cell.Style.Border.SetOutsideBorderColor(navy);
        }
        ws.Row(headerRow).Height = 24;

        // 5. ទិន្នន័យ
        const int startDataRow = 9;
        var row = startDataRow;
        var no = 1;

        foreach (var t in teachers)
        {
            var lateCount = await oracleService.GetMonthlyLateCountAsync(t.TeacherId, targetYear, targetMonth);

            ws.Cell(row, 1).Value = no++;
            ws.Cell(row, 2).Value = t.TeacherCode;
            ws.Cell(row, 3).Value = t.FullName;
            ws.Cell(row, 4).Value = string.IsNullOrWhiteSpace(t.Department) ? "-" : t.Department;
            ws.Cell(row, 5).Value = string.IsNullOrWhiteSpace(t.ShiftName) ? "-" : t.ShiftName;
            ws.Cell(row, 6).Value = targetYear;
            ws.Cell(row, 7).Value = targetMonth;
            ws.Cell(row, 8).Value = lateCount;

            var rowRange = ws.Range(row, 1, row, 8);
            if (row % 2 == 0) rowRange.Style.Fill.BackgroundColor = zebra;
            rowRange.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin);
            rowRange.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin);
            rowRange.Style.Border.SetInsideBorderColor(skyBorder);
            rowRange.Style.Border.SetOutsideBorderColor(navy);
            rowRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            rowRange.Style.Font.FontName = "Calibri";

            ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(row, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(row, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(row, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(row, 7).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            var lateCell = ws.Cell(row, 8);
            lateCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            lateCell.Style.NumberFormat.Format = "#,##0";
            lateCell.Style.Font.Bold = true;
            lateCell.Style.Font.FontColor = lateCount == 0
                ? XLColor.FromHtml("#15803D")
                : lateCount <= 2
                    ? XLColor.FromHtml("#B45309")
                    : XLColor.FromHtml("#B91C1C");

            row++;
        }

        var hasRows = teachers.Count > 0;
        var endDataRow = hasRows ? row - 1 : startDataRow;

        // 6. ជួរសរុប (Formula SUM)
        var totalLabel = ws.Range(row, 1, row, 7).Merge();
        totalLabel.Value = "សរុបចំនួនយឺតទាំងអស់ (Total Monthly Late)";
        totalLabel.Style.Font.FontName = "Khmer OS Siemreap";
        totalLabel.Style.Font.Bold = true;
        totalLabel.Style.Font.FontColor = navy;
        totalLabel.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        totalLabel.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        var totalCell = ws.Cell(row, 8);
        totalCell.FormulaA1 = hasRows ? $"=SUM(H{startDataRow}:H{endDataRow})" : "0";
        totalCell.Style.Font.FontName = "Calibri";
        totalCell.Style.Font.Bold = true;
        totalCell.Style.Font.FontColor = navy;
        totalCell.Style.NumberFormat.Format = "#,##0";
        totalCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        totalCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        var totalRange = ws.Range(row, 1, row, 8);
        totalRange.Style.Fill.BackgroundColor = totalFill;
        totalRange.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin);

        // 7. កន្លែងចុះហត្ថលេខា
        var sigRow = row + 2;
        var dateRange = ws.Range($"F{sigRow}:H{sigRow}").Merge();
        dateRange.Value = $"រាជធានីភ្នំពេញ, ថ្ងៃទី {DateTime.Today:dd} ខែ {DateTime.Today:MM} ឆ្នាំ {DateTime.Today:yyyy}";
        dateRange.Style.Font.FontName = "Khmer OS Siemreap";
        dateRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        var signRange = ws.Range($"F{sigRow + 1}:H{sigRow + 1}").Merge();
        signRange.Value = "អ្នកធ្វើរបាយការណ៍ / ការិយាល័យសិក្សា";
        signRange.Style.Font.FontName = "Khmer OS Siemreap";
        signRange.Style.Font.Bold = true;
        signRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        ws.Columns().AdjustToContents();
        ws.Column(1).Width = Math.Max(ws.Column(1).Width, 12d);
        ws.Column(3).Width = Math.Max(ws.Column(3).Width, 24d);
        ws.Column(4).Width = Math.Max(ws.Column(4).Width, 22d);
        ws.Row(1).Height = 28;
        ws.Row(2).Height = 22;
        ws.Row(3).Height = 18;

        ws.SheetView.FreezeRows(headerRow);
        if (hasRows)
        {
            ws.Range(headerRow, 1, endDataRow, 8).SetAutoFilter();
        }

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "AttendanceReport",
                entityId: $"{targetYear}-{targetMonth:D2}",
                actionType: "EXPORT_EXCEL",
                newValue: $"Exported {teachers.Count} teachers to .xlsx");
        }

        await using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return File(
            ms.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"Attendance_Report_{targetYear}_{targetMonth:D2}.xlsx");
    }

    [HttpGet]
    public async Task<IActionResult> ExportAttendanceWord(int? year, int? month)
    {
        var targetYear = year ?? DateTime.Today.Year;
        var targetMonth = month ?? DateTime.Today.Month;

        var teachers = await context.Teachers
            .AsNoTracking()
            .Where(t => t.Status != "STOPPED")
            .OrderBy(t => t.TeacherCode)
            .ToListAsync();

        await using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, true))
        {
            var mainPart = doc.AddMainDocumentPart();
            mainPart.Document = new Document(new Body());
            var body = mainPart.Document.Body!;

            body.Append(CreateCenteredParagraph("សាកលវិទ្យាល័យ ប៊ែលធី អន្តរជាតិ", "1E3A8A", 32, true));
            body.Append(CreateCenteredParagraph("BELTEI INTERNATIONAL UNIVERSITY", "D97706", 24, true));
            body.Append(CreateCenteredParagraph(
                $"Monthly Attendance Report — {targetMonth:D2}/{targetYear}", "334155", 22, false));

            var table = new Table();
            table.Append(CreateTableBorders());
            table.Append(CreateTableRow(["Code", "Full Name", "Department", "Shift", "Late Days"], isHeader: true));

            var totalLate = 0;
            foreach (var t in teachers)
            {
                var lateCount = await oracleService.GetMonthlyLateCountAsync(t.TeacherId, targetYear, targetMonth);
                totalLate += lateCount;

                table.Append(CreateTableRow([
                    t.TeacherCode,
                    t.FullName,
                    string.IsNullOrWhiteSpace(t.Department) ? "-" : t.Department,
                    string.IsNullOrWhiteSpace(t.ShiftName) ? "-" : t.ShiftName,
                    lateCount.ToString()
                ], isHeader: false));
            }

            table.Append(CreateTableRow(["TOTAL", $"{teachers.Count} Teachers", "-", "-", totalLate.ToString()], isHeader: false));
            body.Append(table);
            mainPart.Document.Save();
        }

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "AttendanceReport",
                entityId: $"{targetYear}-{targetMonth:D2}",
                actionType: "EXPORT_WORD",
                newValue: $"Exported {teachers.Count} teachers to .docx");
        }

        return File(
            ms.ToArray(),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            $"Attendance_Report_{targetYear}_{targetMonth:D2}.docx");
    }

    [HttpGet]
    public async Task<IActionResult> ExportTeacherWord(int teacherId, int? year, int? month)
    {
        var targetYear = year ?? DateTime.Today.Year;
        var targetMonth = month ?? DateTime.Today.Month;

        var teacher = await context.Teachers
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TeacherId == teacherId);

        if (teacher is null)
        {
            TempData["Error"] = "Teacher not found.";
            return RedirectToAction(nameof(Index), new { year = targetYear, month = targetMonth });
        }

        var lateCount = await oracleService.GetMonthlyLateCountAsync(teacher.TeacherId, targetYear, targetMonth);

        await using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, true))
        {
            var mainPart = doc.AddMainDocumentPart();
            mainPart.Document = new Document(new Body());
            var body = mainPart.Document.Body!;

            body.Append(CreateCenteredParagraph("សាកលវិទ្យាល័យ ប៊ែលធី អន្តរជាតិ", "1E3A8A", 32, true));
            body.Append(CreateCenteredParagraph("BELTEI INTERNATIONAL UNIVERSITY", "D97706", 24, true));
            body.Append(CreateCenteredParagraph(
                $"Individual Teacher Attendance Report ({targetMonth:D2}/{targetYear})", "334155", 22, false));

            var table = new Table();
            table.Append(CreateTableBorders());

            string[][] rows =
            [
                ["Teacher Code", teacher.TeacherCode],
                ["Full Name", teacher.FullName],
                ["Department", string.IsNullOrWhiteSpace(teacher.Department) ? "-" : teacher.Department],
                ["Shift", string.IsNullOrWhiteSpace(teacher.ShiftName) ? "-" : teacher.ShiftName],
                ["Status", string.IsNullOrWhiteSpace(teacher.Status) ? "-" : teacher.Status],
                ["Report Period", $"{targetMonth:D2}/{targetYear}"],
                ["Monthly Late Days", lateCount.ToString()]
            ];

            foreach (var r in rows)
            {
                table.Append(CreateTableRow(r, isHeader: false));
            }

            body.Append(table);
            mainPart.Document.Save();
        }

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "AttendanceReport",
                entityId: $"{teacher.TeacherCode}-{targetYear}-{targetMonth:D2}",
                actionType: "EXPORT_TEACHER_WORD",
                newValue: $"Exported individual report for {teacher.FullName}");
        }

        var safeCode = string.Concat(teacher.TeacherCode.Where(char.IsLetterOrDigit));
        return File(
            ms.ToArray(),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            $"Attendance_{safeCode}_{targetYear}_{targetMonth:D2}.docx");
    }

    private static Paragraph CreateCenteredParagraph(string text, string hexColor, int halfPointsSize, bool bold)
    {
        var runProps = new RunProperties(
            new Color { Val = hexColor },
            new FontSize { Val = halfPointsSize.ToString() });
        if (bold) runProps.Append(new Bold());

        return new Paragraph(
            new ParagraphProperties(new Justification { Val = JustificationValues.Center }),
            new Run(runProps, new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
    }

    private static TableBorders CreateTableBorders() => new(
        new TopBorder { Val = BorderValues.Single, Size = 6, Color = "1E3A8A" },
        new BottomBorder { Val = BorderValues.Single, Size = 6, Color = "1E3A8A" },
        new LeftBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
        new RightBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
        new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
        new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" });

    private static TableRow CreateTableRow(string[] cells, bool isHeader)
    {
        var row = new TableRow();
        foreach (var text in cells)
        {
            var tcPr = new TableCellProperties(
                new TableCellMargin(
                    new TopMargin { Width = "90", Type = TableWidthUnitValues.Dxa },
                    new BottomMargin { Width = "90", Type = TableWidthUnitValues.Dxa },
                    new LeftMargin { Width = "120", Type = TableWidthUnitValues.Dxa },
                    new RightMargin { Width = "120", Type = TableWidthUnitValues.Dxa }));

            if (isHeader)
            {
                tcPr.Append(new Shading { Val = ShadingPatternValues.Clear, Fill = "1E3A8A" });
            }

            var runProps = new RunProperties(
                new Color { Val = isHeader ? "FFFFFF" : "0F172A" });
            if (isHeader) runProps.Append(new Bold());

            row.Append(new TableCell(
                tcPr,
                new Paragraph(new Run(runProps, new Text(text) { Space = SpaceProcessingModeValues.Preserve }))));
        }
        return row;
    }
}