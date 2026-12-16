using System.IO;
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
        var sheet = workbook.Worksheets.Add("ParkSystems Price List");
        sheet.PageSetup.PageOrientation = XLPageOrientation.Portrait;
        sheet.Cell("A1").Value = "PARKSYSTEMS PRICE LIST CONFIGURATION";
        sheet.Range("A1:E1").Merge().Style.Font.Bold = true;
        sheet.Range("A1:E1").Style.Font.FontSize = 16;
        if (project.IncludeCustomer) { sheet.Cell("A3").Value = "Customer"; sheet.Cell("B3").Value = project.Customer; }
        if (project.IncludeProjectName) { sheet.Cell("D3").Value = "Project"; sheet.Cell("E3").Value = project.ProjectName; }
        if (project.IncludeReferenceNo) { sheet.Cell("A4").Value = "Reference No."; sheet.Cell("B4").Value = project.ReferenceNo; }
        if (project.IncludePreparedBy) { sheet.Cell("D4").Value = "Prepared By"; sheet.Cell("E4").Value = project.PreparedBy; }
        sheet.Cell("A5").Value = "Product"; sheet.Cell("B5").Value = groupName;
        sheet.Cell("D5").Value = "Model"; sheet.Cell("E5").Value = equipmentName;
        sheet.Cell("A9").Value = "No.";
        sheet.Cell("B9").Value = "Part No.";
        sheet.Range("C9:D9").Merge();
        sheet.Cell("C9").Value = "Part Name";
        sheet.Cell("E9").Value = "Qty";
        var header = sheet.Range("A9:E9");
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.White;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        header.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        header.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        header.Style.Border.OutsideBorderColor = XLColor.Black;
        header.Style.Border.InsideBorderColor = XLColor.Black;
        var row = 10;
        var index = 1;
        foreach (var categoryGroup in lines.GroupBy(item =>
                     string.IsNullOrWhiteSpace(item.CategoryLabel) ? item.Category : item.CategoryLabel))
        {
            sheet.Range(row, 1, row, 5).Merge();
            sheet.Cell(row, 1).Value = categoryGroup.Key;
            sheet.Range(row, 1, row, 5).Style.Font.Bold = true;
            sheet.Range(row, 1, row, 5).Style.Fill.BackgroundColor = XLColor.FromHtml("#CCFFCC");
            sheet.Range(row, 1, row, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            sheet.Range(row, 1, row, 5).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            sheet.Range(row, 1, row, 5).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            sheet.Range(row, 1, row, 5).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            sheet.Range(row, 1, row, 5).Style.Border.OutsideBorderColor = XLColor.Black;
            sheet.Range(row, 1, row, 5).Style.Border.InsideBorderColor = XLColor.Black;
            row++;

            foreach (var item in categoryGroup)
            {
                sheet.Cell(row, 1).Value = index++;
                var partNoCell = sheet.Cell(row, 2);
                partNoCell.Value = item.PartNo;
                partNoCell.Style.Font.Bold = true;
                partNoCell.Style.Font.FontSize = 13;
                sheet.Range(row, 3, row, 4).Merge();
                var detailsCell = sheet.Cell(row, 3);
                var detailsRichText = detailsCell.GetRichText().AddText(item.PartName);
                detailsRichText.SetBold();
                detailsRichText.SetFontSize(13);
                var spacer = detailsCell.GetRichText().AddText("\n\n");
                spacer.SetFontSize(11);
                foreach (var segment in DescriptionMarkupParser.Parse(item.Description))
                {
                    var richText = detailsCell.GetRichText().AddText(segment.Text);
                    richText.SetFontSize(11);
                    if (segment.Bold) richText.SetBold();
                    if (segment.Script == DescriptionScript.Superscript)
                        richText.SetVerticalAlignment(XLFontVerticalTextAlignmentValues.Superscript);
                    else if (segment.Script == DescriptionScript.Subscript)
                        richText.SetVerticalAlignment(XLFontVerticalTextAlignmentValues.Subscript);
                }
                sheet.Cell(row, 5).Value = item.IsFixed ? "(Default)" : item.Quantity.HasValue ? item.Quantity.Value : "";
                sheet.Row(row).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
                sheet.Row(row).Style.Alignment.WrapText = true;
                sheet.Range(row, 1, row, 5).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                sheet.Range(row, 1, row, 5).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                sheet.Range(row, 1, row, 5).Style.Border.OutsideBorderColor = XLColor.Black;
                sheet.Range(row, 1, row, 5).Style.Border.InsideBorderColor = XLColor.Black;
                row++;
            }
        }
        sheet.Cell(row + 1, 1).Value = "Notes";
        sheet.Cell(row + 1, 2).Value = project.Notes;
        sheet.Columns(1, 5).AdjustToContents();
        sheet.Column(5).Width = 12;
        sheet.Column(3).Width = Math.Max(sheet.Column(3).Width, 28);
        sheet.Column(4).Width = Math.Max(sheet.Column(4).Width, 24);
        sheet.SheetView.FreezeRows(9);
        sheet.RangeUsed()!.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        sheet.RangeUsed()!.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        sheet.RangeUsed()!.Style.Border.OutsideBorderColor = XLColor.Black;
        sheet.RangeUsed()!.Style.Border.InsideBorderColor = XLColor.Black;
        workbook.SaveAs(path);
    }

    private static byte[] LoadPdfLogo()
    {
        using var stream = typeof(DocumentExportService).Assembly
            .GetManifestResourceStream("AFMSpecificationTool.Assets.parksystems-logo.png")
            ?? throw new InvalidOperationException("The embedded ParkSystems logo resource was not found.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    public static void ExportPdf(SpecificationProject project, string path, string groupName, string equipmentName)
    {
        var lines = project.Lines.Where(x => x.Included).OrderBy(x => x.SortOrder).ToList();
        var logoBytes = LoadPdfLogo();
        Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(9));
                page.Header().Column(header =>
                {
                    header.Item().Row(row =>
                    {
                        row.RelativeItem().AlignMiddle()
                            .Text("PARKSYSTEMS PRICE LIST CONFIGURATION").FontSize(18).Bold();
                        row.ConstantItem(92).Height(42).AlignRight().Image(logoBytes).FitArea();
                    });
                    header.Item().PaddingTop(5).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });
                page.Content().PaddingVertical(12).Column(col =>
                {
                    var metadata = new List<string>();
                    if (project.IncludeCustomer) metadata.Add($"Customer: {project.Customer}");
                    if (project.IncludeProjectName) metadata.Add($"Project: {project.ProjectName}");
                    if (project.IncludeReferenceNo) metadata.Add($"Reference: {project.ReferenceNo}");
                    metadata.Add($"Product: {groupName}");
                    metadata.Add($"Model: {equipmentName}");
                    if (project.IncludePreparedBy) metadata.Add($"Prepared by: {project.PreparedBy}");
                    foreach (var metadataLine in metadata.Chunk(3))
                    {
                        col.Item().PaddingTop(4).Row(row =>
                        {
                            foreach (var value in metadataLine)
                                row.RelativeItem().Text(value);
                            for (var i = metadataLine.Length; i < 3; i++)
                                row.RelativeItem();
                        });
                    }
                    col.Item().PaddingTop(12).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(28);
                            columns.RelativeColumn(1.0f);
                            columns.RelativeColumn(5.2f);
                            columns.ConstantColumn(42);
                        });
                        table.Header(header =>
                        {
                            foreach (var title in new[] { "No.", "Part No.", "Part Name", "Qty" })
                                header.Cell().Background(Colors.White).Border(0.5f).BorderColor(Colors.Black)
                                    .Padding(5).AlignCenter().Text(title).Bold();
                        });
                        var index = 1;
                        foreach (var categoryGroup in lines.GroupBy(item =>
                                     string.IsNullOrWhiteSpace(item.CategoryLabel) ? item.Category : item.CategoryLabel))
                        {
                            table.Cell().ColumnSpan(4).Background("#CCFFCC")
                                .Border(0.5f).BorderColor(Colors.Black)
                                .Padding(5).AlignCenter().Text(categoryGroup.Key).Bold();

                            foreach (var item in categoryGroup)
                            {
                                table.Cell().Border(0.5f).BorderColor(Colors.Black).Padding(5)
                                    .Text((index++).ToString());
                                table.Cell().Border(0.5f).BorderColor(Colors.Black).Padding(5)
                                    .Text(item.PartNo).FontSize(11).Bold();

                                table.Cell().Border(0.5f).BorderColor(Colors.Black).Padding(5).Column(details =>
                                {
                                    details.Item().Text(item.PartName).FontSize(11).Bold();
                                    details.Item().Text(" ");
                                    details.Item().Text(text =>
                                    {
                                        foreach (var segment in DescriptionMarkupParser.Parse(item.Description))
                                        {
                                            var span = text.Span(segment.Text);
                                            if (segment.Bold) span.Bold();
                                            if (segment.Script == DescriptionScript.Superscript) span.Superscript();
                                            else if (segment.Script == DescriptionScript.Subscript) span.Subscript();
                                        }
                                    });
                                });

                                table.Cell().Border(0.5f).BorderColor(Colors.Black).Padding(5)
                                    .Text(item.IsFixed ? "" : item.Quantity?.ToString("0.##") ?? "");
                            }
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