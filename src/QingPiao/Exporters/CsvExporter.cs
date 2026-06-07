using System.Text;
using QingPiao.Parsers;

namespace QingPiao.Exporters;

public static class CsvExporter
{
    public static void Export(List<Invoice> invoices, string outputPath)
    {
        using var writer = new StreamWriter(outputPath, false, new UTF8Encoding(true));

        writer.WriteLine("发票号码,开票日期,购买方,购买方税号,销售方,销售方税号,金额,税额,价税合计,文件,状态");

        foreach (var invoice in invoices)
        {
            writer.WriteLine(string.Join(",",
                EscapeCsv(invoice.InvoiceNumber),
                EscapeCsv(invoice.IssueDate),
                EscapeCsv(invoice.BuyerName),
                EscapeCsv(invoice.BuyerTaxID),
                EscapeCsv(invoice.SellerName),
                EscapeCsv(invoice.SellerTaxID),
                EscapeCsv(invoice.Amount),
                EscapeCsv(invoice.TaxAmount),
                EscapeCsv(invoice.Total),
                EscapeCsv(invoice.FileName),
                invoice.IsDuplicate ? "重复" : "新增"));
        }
    }

    public static void ExportManual(List<ParseResult> manualItems, string outputPath)
    {
        using var writer = new StreamWriter(outputPath, false, new UTF8Encoding(true));

        writer.WriteLine("文件名,原因,发票号码,开票日期,购买方,销售方,金额,税额,价税合计");

        foreach (var item in manualItems)
        {
            writer.WriteLine(string.Join(",",
                EscapeCsv(item.FileName ?? ""),
                EscapeCsv(item.Reason ?? ""),
                "",
                "",
                "",
                "",
                "",
                "",
                ""));
        }
    }

    public static void ExportItems(List<Invoice> invoices, string outputPath)
    {
        using var writer = new StreamWriter(outputPath, false, new UTF8Encoding(true));

        writer.WriteLine("发票号码,项目名称,规格型号,单位,数量,单价,金额,税率,税额");

        foreach (var invoice in invoices)
        {
            foreach (var item in invoice.Items)
            {
                writer.WriteLine(string.Join(",",
                    EscapeCsv(item.InvoiceNumber),
                    EscapeCsv(item.ItemName),
                    EscapeCsv(item.Specification),
                    EscapeCsv(item.Unit),
                    EscapeCsv(item.Quantity),
                    EscapeCsv(item.UnitPrice),
                    EscapeCsv(item.Amount),
                    EscapeCsv(item.TaxRate),
                    EscapeCsv(item.TaxAmount)));
            }
        }
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "";

        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }
}
