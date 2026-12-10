using AFMSpecificationTool.Models;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AFMSpecificationTool.Services;

public static class DocumentExportService
{
    static DocumentExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public static void ExportExcel(SpecificationProject project, string path, string groupName, string equipmentName)
    {
        var lines = project.Lines.Where(x => x.Included).OrderBy(x => x.SortOrder).ToList();
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("AFM Specification");
        sheet.Cell("A1").Value = "AFM CUSTOMER SPECIFICATION";
        sheet.Range("A1:G1").Merge().Style.Font.Bold = true;
        sheet.Range("A1:G1").Style.Font.FontSize = 16;
        sheet.Cell("A3").Value = "Customer"; sheet.Cell("B3").Value = project.Customer;
        sheet.Cell("D3").Value = "Project"; sheet.Cell("E3").Value = project.ProjectName;
        sheet.Cell("A4").Value = "Reference No."; sheet.Cell("B4").Value = project.ReferenceNo;
        sheet.Cell("D4").Value = "Prepared By"; sheet.Cell("E4").Value = project.PreparedBy;
        sheet.Cell("A5").Value = "Product Group"; sheet.Cell("B5").Value = groupName;
        sheet.Cell("D5").Value = "Equipment"; sheet.Cell("E5").Value = equipmentName;
        sheet.Cell("A7").Value = "No.";
        sheet.Cell("B7").Value = "Category";
        sheet.Cell("C7").Value = "Part No.";
        sheet.Cell("D7").Value = "Part Name";
        sheet.Cell("E7").Value = "Selection";
        sheet.Cell("F7").Value = "Qty";
        sheet.Cell("G7").Value = "Description";
        var header = sheet.Range("A7:G7");
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F3F5");
        var row = 8;
        foreach (var item in lines)
        {
            sheet.Cell(row, 1).Value = row - 7;
            sheet.Cell(row, 2).Value = string.IsNullOrWhiteSpace(item.CategoryLabel) ? item.Category : item.CategoryLabel;
            sheet.Cell(row, 3).Value = item.PartNo;
            sheet.Cell(row, 4).Value = item.PartName;
            sheet.Cell(row, 5).Value = item.SelectionCode;
            sheet.Cell(row, 6).Value = item.Quantity;
            sheet.Cell(row, 7).Value = item.Description;
            sheet.Row(row).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            sheet.Row(row).Style.Alignment.WrapText = true;
            row++;
        }
        sheet.Cell(row + 1, 1).Value = "Notes";
        sheet.Cell(row + 1, 2).Value = project.Notes;
        sheet.Columns().AdjustToContents();
        sheet.Column(7).Width = 55;
        sheet.Column(4).Width = Math.Max(sheet.Column(4).Width, 28);
        sheet.SheetView.FreezeRows(7);
        sheet.RangeUsed()!.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        sheet.RangeUsed()!.Style.Border.InsideBorder = XLBorderStyleValues.Hair;
        workbook.SaveAs(path);
    }

    public static void ExportPdf(SpecificationProject project, string path, string groupName, string equipmentName)
    {
        var lines = project.Lines.Where(x => x.Included).OrderBy(x => x.SortOrder).ToList();
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9));
                page.Header().Column(col =>
                {
                    col.Item().Text("AFM CUSTOMER SPECIFICATION").FontSize(18).Bold();
                    col.Item().PaddingTop(5).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });
                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Text($"Customer: {project.Customer}");
                        row.RelativeItem().Text($"Project: {project.ProjectName}");
                        row.RelativeItem().Text($"Reference: {project.ReferenceNo}");
                    });
                    col.Item().PaddingTop(4).Row(row =>
                    {
                        row.RelativeItem().Text($"Group: {groupName}");
                        row.RelativeItem().Text($"Equipment: {equipmentName}");
                        row.RelativeItem().Text($"Prepared by: {project.PreparedBy}");
                    });
                    col.Item().PaddingTop(12).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(28); columns.RelativeColumn(1.2f);
                            columns.RelativeColumn(1.2f); columns.RelativeColumn(2);
                            columns.RelativeColumn(1.2f); columns.ConstantColumn(42); columns.RelativeColumn(2.2f);
                        });
                        table.Header(header =>
                        {
                            foreach (var title in new[] { "No.", "Category", "Part No.", "Part Name", "Selection", "Qty", "Description" })
                                header.Cell().Background(Colors.Grey.Lighten3).Padding(5).Text(title).Bold();
                        });
                        var index = 1;
                        foreach (var item in lines)
                        {
                            var values = new[] { (index++).ToString(), string.IsNullOrWhiteSpace(item.CategoryLabel) ? item.Category : item.CategoryLabel,
                                item.PartNo, item.PartName, item.SelectionCode, item.Quantity.ToString("0.##"), item.Description };
                            foreach (var value in values)
                                table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Text(value);
                        }
                    });
                    if (!string.IsNullOrWhiteSpace(project.Notes))
                        col.Item().PaddingTop(12).Text($"Notes: {project.Notes}");
                });
                page.Footer().AlignRight().Text(text =>
                {
                    text.Span("Generated ");
                    text.Span(DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                    text.Span("    |    Page ");
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            });
        }).GeneratePdf(path);
    }
}