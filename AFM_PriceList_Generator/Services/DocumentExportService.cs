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
        sheet.Range("A1:G1").Merge().Style.Font.Bold = true;
        sheet.Range("A1:G1").Style.Font.FontSize = 16;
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
        sheet.Cell("E9").Value = "Q'ty";
        sheet.Cell("F9").Value = "Unit Price ($)";
        sheet.Cell("G9").Value = "Total ($)";
        var header = sheet.Range("A9:G9");
sheet.Range("F9:G9").Style.Fill.BackgroundColor = XLColor.FromHtml("#FFFF99");
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.White;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        header.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        header.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        header.Style.Border.OutsideBorderColor = XLColor.Black;
        header.Style.Border.InsideBorderColor = XLColor.Black;
        sheet.Range("F9:G9").Style.Fill.BackgroundColor = XLColor.FromHtml("#FFFF99");
        var row = 10;
        var index = 1;
        foreach (var categoryGroup in lines.GroupBy(item =>
                     string.IsNullOrWhiteSpace(item.CategoryLabel) ? item.Category : item.CategoryLabel))
        {
            sheet.Range(row, 1, row, 7).Merge();
            sheet.Cell(row, 1).Value = categoryGroup.Key;
            sheet.Range(row, 1, row, 7).Style.Font.Bold = true;
            sheet.Range(row, 1, row, 7).Style.Font.FontSize = 11;
            sheet.Range(row, 1, row, 7).Style.Fill.BackgroundColor = XLColor.FromHtml("#CCFFCC");
            sheet.Range(row, 1, row, 7).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            sheet.Range(row, 1, row, 7).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            sheet.Range(row, 1, row, 7).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            sheet.Range(row, 1, row, 7).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            sheet.Range(row, 1, row, 7).Style.Border.OutsideBorderColor = XLColor.Black;
            sheet.Range(row, 1, row, 7).Style.Border.InsideBorderColor = XLColor.Black;
            row++;

            foreach (var item in categoryGroup)
            {
                sheet.Cell(row, 1).Value = index++;
                var partNoCell = sheet.Cell(row, 2);
                partNoCell.Value = item.PartNo;
                partNoCell.Style.Font.Bold = true;
                partNoCell.Style.Font.FontSize = 11;
                sheet.Range(row, 3, row, 4).Merge();
                var detailsCell = sheet.Cell(row, 3);
                var detailsRichText = detailsCell.GetRichText().AddText(item.PartName);
                detailsRichText.SetBold();
                detailsRichText.SetFontSize(11);
                var spacer = detailsCell.GetRichText().AddText("\n\n");
                spacer.SetFontSize(9);
                foreach (var segment in DescriptionMarkupParser.Parse(item.Description))
                {
                    var richText = detailsCell.GetRichText().AddText(segment.Text);
                    richText.SetFontSize(9);
                    if (segment.Bold) richText.SetBold();
                    if (segment.Script == DescriptionScript.Superscript)
                        richText.SetVerticalAlignment(XLFontVerticalTextAlignmentValues.Superscript);
                    else if (segment.Script == DescriptionScript.Subscript)
                        richText.SetVerticalAlignment(XLFontVerticalTextAlignmentValues.Subscript);
                }
                sheet.Cell(row, 5).Value = item.IsFixed ? "(Default)" : item.Quantity.HasValue ? item.Quantity.Value : "";
                sheet.Cell(row, 6).Style.Fill.BackgroundColor = XLColor.FromHtml("#FFFF99");
                sheet.Cell(row, 7).Style.Fill.BackgroundColor = XLColor.FromHtml("#FFFF99");
                sheet.Row(row).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
                sheet.Row(row).Style.Alignment.WrapText = true;
                sheet.Range(row, 1, row, 7).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                sheet.Range(row, 1, row, 7).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                sheet.Range(row, 1, row, 7).Style.Border.OutsideBorderColor = XLColor.Black;
                sheet.Range(row, 1, row, 7).Style.Border.InsideBorderColor = XLColor.Black;
                row++;
            }
        }
        sheet.Cell(row + 1, 1).Value = "Notes";
        sheet.Cell(row + 1, 2).Value = project.Notes;
        sheet.Columns(1, 7).AdjustToContents();
        var noWidthReduction = sheet.Column(1).Width * 0.2;
        sheet.Column(1).Width *= 0.8;
        sheet.Column(2).Width = sheet.Column(2).Width * 1.2 + noWidthReduction;
        sheet.Column(5).Width = 7.68;
        sheet.Column(6).Width = 16;
        sheet.Column(7).Width = 16;
        sheet.Column(3).Width = Math.Max(sheet.Column(3).Width, 28);
        sheet.Column(4).Width = Math.Max(sheet.Column(4).Width, 24);
        sheet.SheetView.FreezeRows(9);
        var usedRange = sheet.RangeUsed()!;
        usedRange.Style.Border.LeftBorder = XLBorderStyleValues.None;
        usedRange.Style.Border.RightBorder = XLBorderStyleValues.None;
        usedRange.Style.Border.InsideBorder = XLBorderStyleValues.None;
        usedRange.Style.Border.TopBorder = XLBorderStyleValues.None;
        // Keep vertical separators from the right edge of Part Name through the left edge of Total ($).
        for (var column = 5; column <= 7; column++)
        {
            var verticalRange = sheet.Range(9, column, usedRange.LastRow().RowNumber(), column);
            verticalRange.Style.Border.LeftBorder = XLBorderStyleValues.Thin;
            verticalRange.Style.Border.LeftBorderColor = XLColor.FromHtml("#D9D9D9");
        }
        for (var borderRow = usedRange.FirstRow().RowNumber(); borderRow <= usedRange.LastRow().RowNumber(); borderRow++)
        {
            var horizontalBorder = sheet.Range(borderRow, 1, borderRow, 7);
            horizontalBorder.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            horizontalBorder.Style.Border.BottomBorderColor = XLColor.FromHtml("#D9D9D9");
        }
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
                page.DefaultTextStyle(x => x.FontSize(7));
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
                            columns.ConstantColumn(22.4f);
                            columns.RelativeColumn(1.4f);
                            columns.RelativeColumn(5.2f);
                            columns.ConstantColumn(26.88f);
                            columns.RelativeColumn(1.2f);
                            columns.RelativeColumn(1.2f);
                        });
                        table.Header(header =>
                        {
                            var columnIndex = 0;
                            foreach (var title in new[] { "No.", "Part No.", "Part Name", "Q'ty", "Unit Price ($)", "Total ($)" })
                            {
                                var cell = header.Cell().Background(columnIndex >= 4 ? "#FFFF99" : Colors.White)
                                    .BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2);
                                if (columnIndex >= 3)
                                    cell.BorderLeft(0.5f).BorderColor(Colors.Grey.Lighten2);
                                cell.Padding(5).AlignCenter().Text(title).Bold();
                                columnIndex++;
                            }
                        });
                        var index = 1;
                        foreach (var categoryGroup in lines.GroupBy(item =>
                                     string.IsNullOrWhiteSpace(item.CategoryLabel) ? item.Category : item.CategoryLabel))
                        {
                            table.Cell().ColumnSpan(6).Background("#CCFFCC")
                                .BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2)
                                .Padding(5).AlignCenter().Text(categoryGroup.Key).FontSize(9).Bold();

                            foreach (var item in categoryGroup)
                            {
                                table.Cell().ShowEntire().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5)
                                    .Text((index++).ToString());
                                table.Cell().ShowEntire().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5)
                                    .Text(item.PartNo).FontSize(9).Bold();

                                table.Cell().ShowEntire().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Column(details =>
                                {
                                    details.Item().Text(item.PartName).FontSize(9).Bold();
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

                                table.Cell().ShowEntire().BorderLeft(0.5f).BorderColor(Colors.Grey.Lighten2)
                                    .BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5)
                                    .Text(item.IsFixed ? "" : item.Quantity?.ToString("0.##") ?? "");
                                table.Cell().ShowEntire().Background("#FFFF99").BorderLeft(0.5f).BorderColor(Colors.Grey.Lighten2)
                                    .BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Text("");
                                table.Cell().ShowEntire().Background("#FFFF99").BorderLeft(0.5f).BorderColor(Colors.Grey.Lighten2)
                                    .BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Text("");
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