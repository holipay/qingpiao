using ClosedXML.Excel;
using QingPiao.Parsers;

namespace QingPiao.Exporters;

public static class ExcelExporter
{
    public static void Export(List<Invoice> invoices, string outputPath)
    {
        using var workbook = new XLWorkbook();

        // Sheet1: 发票汇总
        var worksheet = workbook.Worksheets.Add("发票汇总");
        SetHeaders(worksheet);
        FillData(worksheet, invoices);
        FormatWorksheet(worksheet);

        // Sheet2: 发票明细
        var itemsWorksheet = workbook.Worksheets.Add("发票明细");
        SetItemsHeaders(itemsWorksheet);
        FillItemsData(itemsWorksheet, invoices);
        FormatWorksheet(itemsWorksheet);

        workbook.SaveAs(outputPath);
    }

    public static void ExportManual(List<ParseResult> manualItems, string outputPath)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("待人工处理");

        SetManualHeaders(worksheet);
        FillManualData(worksheet, manualItems);
        FormatManualWorksheet(worksheet);

        workbook.SaveAs(outputPath);
    }

    private static void SetHeaders(IXLWorksheet worksheet)
    {
        var headers = new[]
        {
            "发票号码", "开票日期", "购买方", "购买方税号",
            "销售方", "销售方税号", "金额", "税额", "价税合计", "文件", "状态"
        };

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = worksheet.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightGray;
        }
    }

    private static void FillData(IXLWorksheet worksheet, List<Invoice> invoices)
    {
        for (int i = 0; i < invoices.Count; i++)
        {
            var invoice = invoices[i];
            var row = i + 2;

            // 发票号码 - 文本格式
            worksheet.Cell(row, 1).SetValue(invoice.InvoiceNumber);
            worksheet.Cell(row, 1).Style.NumberFormat.Format = "@";

            worksheet.Cell(row, 2).Value = invoice.IssueDate;
            worksheet.Cell(row, 3).Value = invoice.BuyerName;

            // 购买方税号 - 文本格式
            worksheet.Cell(row, 4).SetValue(invoice.BuyerTaxID);
            worksheet.Cell(row, 4).Style.NumberFormat.Format = "@";

            worksheet.Cell(row, 5).Value = invoice.SellerName;

            // 销售方税号 - 文本格式
            worksheet.Cell(row, 6).SetValue(invoice.SellerTaxID);
            worksheet.Cell(row, 6).Style.NumberFormat.Format = "@";

            worksheet.Cell(row, 7).Value = invoice.Amount;
            worksheet.Cell(row, 8).Value = invoice.TaxAmount;
            worksheet.Cell(row, 9).Value = invoice.Total;
            worksheet.Cell(row, 10).Value = invoice.FileName;

            // 状态列
            if (invoice.IsDuplicate)
            {
                worksheet.Cell(row, 11).Value = "重复";
                worksheet.Cell(row, 11).Style.Font.FontColor = XLColor.Red;
            }
            else
            {
                worksheet.Cell(row, 11).Value = "新增";
                worksheet.Cell(row, 11).Style.Font.FontColor = XLColor.Green;
            }
        }
    }

    private static void FormatWorksheet(IXLWorksheet worksheet)
    {
        worksheet.Columns().AdjustToContents();
    }

    private static void SetItemsHeaders(IXLWorksheet worksheet)
    {
        var headers = new[]
        {
            "发票号码", "项目名称", "规格型号", "单位", "数量", "单价", "金额", "税率", "税额"
        };

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = worksheet.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightBlue;
        }
    }

    private static void FillItemsData(IXLWorksheet worksheet, List<Invoice> invoices)
    {
        int row = 2;
        foreach (var invoice in invoices)
        {
            foreach (var item in invoice.Items)
            {
                // 发票号码 - 文本格式
                worksheet.Cell(row, 1).SetValue(item.InvoiceNumber);
                worksheet.Cell(row, 1).Style.NumberFormat.Format = "@";

                worksheet.Cell(row, 2).Value = item.ItemName;
                worksheet.Cell(row, 3).Value = item.Specification;
                worksheet.Cell(row, 4).Value = item.Unit;
                worksheet.Cell(row, 5).Value = item.Quantity;
                worksheet.Cell(row, 6).Value = item.UnitPrice;
                worksheet.Cell(row, 7).Value = item.Amount;
                worksheet.Cell(row, 8).Value = item.TaxRate;
                worksheet.Cell(row, 9).Value = item.TaxAmount;

                row++;
            }
        }
    }

    private static void SetManualHeaders(IXLWorksheet worksheet)
    {
        var headers = new[]
        {
            "文件名", "原因", "发票号码", "开票日期",
            "购买方", "销售方", "金额", "税额", "价税合计"
        };

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = worksheet.Cell(1, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.LightYellow;
        }
    }

    private static void FillManualData(IXLWorksheet worksheet, List<ParseResult> manualItems)
    {
        for (int i = 0; i < manualItems.Count; i++)
        {
            var item = manualItems[i];
            var row = i + 2;

            worksheet.Cell(row, 1).Value = item.FileName ?? "";
            worksheet.Cell(row, 2).Value = item.Reason ?? "";
            worksheet.Cell(row, 3).Value = "";
            worksheet.Cell(row, 4).Value = "";
            worksheet.Cell(row, 5).Value = "";
            worksheet.Cell(row, 6).Value = "";
            worksheet.Cell(row, 7).Value = "";
            worksheet.Cell(row, 8).Value = "";
            worksheet.Cell(row, 9).Value = "";
        }
    }

    private static void FormatManualWorksheet(IXLWorksheet worksheet)
    {
        worksheet.Columns().AdjustToContents();
    }
}
