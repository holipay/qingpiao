using QingPiao.Exporters;
using QingPiao.Parsers;
using QingPiao.Utils;

namespace QingPiao.Services;

/// <summary>
/// 数据库管理服务
/// </summary>
public class DatabaseService
{
    private readonly CompanyLibrary _companyLib;

    public DatabaseService(CompanyLibrary companyLib)
    {
        _companyLib = companyLib;
    }

    /// <summary>
    /// 显示统计信息
    /// </summary>
    public void ShowStats()
    {
        Console.WriteLine();
        Console.WriteLine("  数据库统计");
        Console.WriteLine("  ─────────────────────────");
        Console.WriteLine($"  公司数量: {_companyLib.Count}");
        Console.WriteLine($"  发票数量: {_companyLib.InvoiceCount}");
        Console.WriteLine($"  明细数量: {_companyLib.InvoiceItemCount}");
        Console.WriteLine();
    }

    /// <summary>
    /// 列出发票
    /// </summary>
    public void ListInvoices(int limit = 20)
    {
        var invoices = _companyLib.GetAllInvoices(limit);

        Console.WriteLine();
        Console.WriteLine($"  发票列表（最近 {limit} 条）");
        Console.WriteLine("  ─────────────────────────────────────────────────────────────────────────────────────────────────────────────");
        Console.WriteLine($"  {"发票号码",-22} {"日期",-12} {"购买方",-20} {"销售方",-20} {"金额",10} {"文件",-15}");
        Console.WriteLine("  ─────────────────────────────────────────────────────────────────────────────────────────────────────────────");

        foreach (var inv in invoices)
        {
            var buyer = TruncateString(inv.BuyerName, 18);
            var seller = TruncateString(inv.SellerName, 18);
            Console.WriteLine($"  {inv.InvoiceNumber,-22} {inv.IssueDate,-12} {buyer,-20} {seller,-20} {inv.Total,10} {inv.FileName,-15}");
        }

        Console.WriteLine("  ─────────────────────────────────────────────────────────────────────────────────────────────────────────────");
        Console.WriteLine($"  共 {invoices.Count} 条");
        Console.WriteLine();
    }

    /// <summary>
    /// 显示发票明细
    /// </summary>
    public void ShowItems(string invoiceNumber)
    {
        var invoice = _companyLib.GetInvoiceByNumber(invoiceNumber);
        if (invoice == null)
        {
            Console.WriteLine($"  ❌ 未找到发票: {invoiceNumber}");
            return;
        }

        var items = _companyLib.GetInvoiceItems(invoiceNumber);

        Console.WriteLine();
        Console.WriteLine($"  发票详情: {invoiceNumber}");
        Console.WriteLine("  ─────────────────────────────────────────────────");
        Console.WriteLine($"  开票日期: {invoice.IssueDate}");
        Console.WriteLine($"  购买方: {invoice.BuyerName} ({invoice.BuyerTaxID})");
        Console.WriteLine($"  销售方: {invoice.SellerName} ({invoice.SellerTaxID})");
        Console.WriteLine($"  金额: {invoice.Amount}  税额: {invoice.TaxAmount}  价税合计: {invoice.Total}");
        Console.WriteLine($"  文件: {invoice.FileName}");
        Console.WriteLine("  ─────────────────────────────────────────────────");

        if (items.Count > 0)
        {
            Console.WriteLine($"  {"项目名称",-30} {"金额",10} {"税率",8} {"税额",10}");
            Console.WriteLine("  ──────────────────────────────────────────────────────────────────");

            foreach (var item in items)
            {
                Console.WriteLine($"  {item.ItemName,-30} {item.Amount,10} {item.TaxRate,8} {item.TaxAmount,10}");
            }
        }
        else
        {
            Console.WriteLine("  无明细记录");
        }

        Console.WriteLine();
    }

    /// <summary>
    /// 删除发票
    /// </summary>
    public bool DeleteInvoice(string invoiceNumber)
    {
        var invoice = _companyLib.GetInvoiceByNumber(invoiceNumber);
        if (invoice == null)
        {
            Console.WriteLine($"  ❌ 未找到发票: {invoiceNumber}");
            return false;
        }

        _companyLib.DeleteInvoice(invoiceNumber);

        Console.WriteLine($"  ✅ 已删除发票: {invoiceNumber}");
        return true;
    }

    /// <summary>
    /// 清空数据库
    /// </summary>
    public void ClearDatabase(bool confirm = false)
    {
        if (!confirm)
        {
            Console.WriteLine();
            Console.WriteLine("  ⚠️ 确认清空数据库？所有发票记录将被删除！");
            Console.Write("  输入 'yes' 确认: ");
            var input = Console.ReadLine()?.Trim().ToLower();
            if (input != "yes")
            {
                Console.WriteLine("  已取消");
                return;
            }
        }

        var count = _companyLib.ClearInvoices();

        Console.WriteLine();
        Console.WriteLine($"  ✅ 已清空数据库");
        Console.WriteLine($"  删除发票: {count} 条");
        Console.WriteLine();
    }

    /// <summary>
    /// 导出数据库到CSV
    /// </summary>
    public void ExportDatabase(string outputPath)
    {
        var invoices = _companyLib.GetAllInvoices(10000);

        if (invoices.Count == 0)
        {
            Console.WriteLine("  数据库为空，无内容可导出");
            return;
        }

        // 为每个发票加载明细
        foreach (var invoice in invoices)
        {
            invoice.Items = _companyLib.GetInvoiceItems(invoice.InvoiceNumber);
        }

        // 导出发票
        CsvExporter.Export(invoices, outputPath);

        // 导出明细
        var hasItems = invoices.Any(i => i.Items.Count > 0);
        if (hasItems)
        {
            var itemsPath = Path.Combine(
                Path.GetDirectoryName(outputPath) ?? "",
                Path.GetFileNameWithoutExtension(outputPath) + "_items.csv");
            CsvExporter.ExportItems(invoices, itemsPath);
            Console.WriteLine($"  明细已导出到 {itemsPath}");
        }

        Console.WriteLine($"  ✅ 数据库已导出到 {outputPath}");
        Console.WriteLine($"  发票数量: {invoices.Count}");
    }

    private static string TruncateString(string text, int maxLength)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        if (text.Length <= maxLength)
            return text;
        return text.Substring(0, maxLength - 2) + "..";
    }
}
