using QingPiao.Exporters;
using QingPiao.Parsers;
using QingPiao.Utils;

namespace QingPiao.Services;

/// <summary>
/// 发票业务服务
/// </summary>
public class InvoiceService
{
    private readonly CompanyLibrary _companyLib;
    private readonly bool _debug;

    public InvoiceService(CompanyLibrary companyLib, bool debug = false)
    {
        _companyLib = companyLib;
        _debug = debug;
    }

    public int InvoiceCount => _companyLib.InvoiceCount;
    public int ItemCount => _companyLib.InvoiceItemCount;

    /// <summary>
    /// 处理文件列表
    /// </summary>
    public (List<Invoice> Success, List<Invoice> Duplicates, List<ParseResult> Manual) ProcessFiles(List<string> files)
    {
        var successInvoices = new List<Invoice>();
        var duplicateInvoices = new List<Invoice>();
        var manualItems = new List<ParseResult>();

        for (int i = 0; i < files.Count; i++)
        {
            var file = files[i];
            var fileName = Path.GetFileName(file);
            var fileType = FileDetector.Detect(file);

            try
            {
                if (fileType == FileType.Pdf)
                {
                    var results = PdfInvoiceParser.ParseAll(file, _companyLib, _debug);
                    ProcessResults(results, successInvoices, duplicateInvoices, manualItems, fileName);
                }
                else if (fileType == FileType.Xml)
                {
                    var result = XmlInvoiceParser.Parse(file);
                    ProcessSingleResult(result, successInvoices, duplicateInvoices, manualItems, fileName);
                }
                else if (fileType == FileType.Ofd)
                {
                    var results = OfdInvoiceParser.ParseAll(file, _companyLib, _debug);
                    ProcessResults(results, successInvoices, duplicateInvoices, manualItems, fileName);
                }
                else
                {
                    manualItems.Add(ParseResult.NeedManual(file, "不支持的文件类型"));
                    Console.WriteLine($"  ⚠️ {fileName}  → 不支持的文件类型");
                }
            }
            catch (Exception ex)
            {
                manualItems.Add(ParseResult.NeedManual(file, $"处理失败: {ex.Message}"));
                Console.WriteLine($"  ❌ {fileName}  → 处理失败");
            }
        }

        // 保存新发票到数据库
        if (successInvoices.Count > 0)
        {
            SaveInvoices(successInvoices);
        }

        return (successInvoices, duplicateInvoices, manualItems);
    }

    private void ProcessResults(List<ParseResult> results, List<Invoice> successInvoices, List<Invoice> duplicateInvoices, List<ParseResult> manualItems, string fileName)
    {
        foreach (var result in results)
        {
            ProcessSingleResult(result, successInvoices, duplicateInvoices, manualItems, fileName);
        }
    }

    private void ProcessSingleResult(ParseResult result, List<Invoice> successInvoices, List<Invoice> duplicateInvoices, List<ParseResult> manualItems, string fileName)
    {
        if (result.Success && result.Invoice != null)
        {
            // 查重检查
            if (IsDuplicate(result.Invoice))
            {
                result.Invoice.IsDuplicate = true;
                duplicateInvoices.Add(result.Invoice);
                Console.WriteLine($"  🔄 {fileName}  → {result.Invoice.InvoiceNumber} (重复)");
            }
            else
            {
                successInvoices.Add(result.Invoice);
                Console.WriteLine($"  ✅ {fileName}  → {result.Invoice.InvoiceNumber}");
            }

            // 自动学习公司信息
            AutoLearnCompany(result.Invoice);
        }
        else
        {
            manualItems.Add(result);
            Console.WriteLine($"  ⚠️ {fileName}  → {result.Reason}");
        }
    }

    /// <summary>
    /// 检查发票是否重复
    /// </summary>
    public bool IsDuplicate(Invoice invoice)
    {
        return _companyLib.InvoiceExists(
            invoice.InvoiceNumber,
            invoice.BuyerTaxID,
            invoice.SellerTaxID
        );
    }

    /// <summary>
    /// 保存发票到数据库
    /// </summary>
    public void SaveInvoices(List<Invoice> invoices)
    {
        int savedCount = 0;
        foreach (var invoice in invoices)
        {
            // 检查发票是否已存在
            if (_companyLib.InvoiceExists(invoice.InvoiceNumber, invoice.BuyerTaxID, invoice.SellerTaxID))
            {
                if (_debug)
                    Console.WriteLine($"  [DEBUG] 发票已存在，跳过: {invoice.InvoiceNumber}");
                continue;
            }

            // 保存发票主数据
            if (_companyLib.AddInvoice(invoice))
            {
                savedCount++;

                // 保存发票明细
                if (invoice.Items.Count > 0)
                {
                    foreach (var item in invoice.Items)
                    {
                        _companyLib.AddInvoiceItem(item);
                    }
                }
            }

            // 自动学习公司信息
            AutoLearnCompany(invoice);
        }

        if (_debug)
        {
            Console.WriteLine($"  [DEBUG] 已保存 {savedCount} 条新发票记录");
        }
    }

    /// <summary>
    /// 自动学习公司信息
    /// </summary>
    private void AutoLearnCompany(Invoice invoice)
    {
        _companyLib.AutoLearn(
            invoice.BuyerName,
            invoice.BuyerTaxID,
            invoice.SellerName,
            invoice.SellerTaxID,
            _debug
        );
    }

    /// <summary>
    /// 导出结果
    /// </summary>
    public void ExportResults(List<Invoice> invoices, List<ParseResult> manualItems, string outputPath, string format)
    {
        try
        {
            var directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var isCsv = format.Equals("csv", StringComparison.OrdinalIgnoreCase);

            if (invoices.Count > 0)
            {
                if (isCsv)
                {
                    CsvExporter.Export(invoices, outputPath);

                    // 导出明细文件
                    var hasItems = invoices.Any(i => i.Items.Count > 0);
                    if (hasItems)
                    {
                        var itemsPath = GetItemsOutputPath(outputPath, isCsv);
                        CsvExporter.ExportItems(invoices, itemsPath);
                        Console.WriteLine($"  明细已保存到 {itemsPath}");
                    }
                }
                else
                    ExcelExporter.Export(invoices, outputPath);

                Console.WriteLine();
                Console.WriteLine($"  结果已保存到 {outputPath}");
            }

            if (manualItems.Count > 0)
            {
                var manualPath = GetManualOutputPath(outputPath, isCsv);

                if (isCsv)
                    CsvExporter.ExportManual(manualItems, manualPath);
                else
                    ExcelExporter.ExportManual(manualItems, manualPath);

                Console.WriteLine($"  待人工处理清单已保存到 {manualPath}");
            }

            Console.WriteLine();
        }
        catch (Exception ex)
        {
            Console.WriteLine();
            Console.WriteLine($"  ❌ 导出失败: {ex.Message}");
            if (_debug)
                Console.WriteLine(ex.StackTrace);
        }
    }

    private static string GetManualOutputPath(string outputPath, bool isCsv)
    {
        var directory = Path.GetDirectoryName(outputPath) ?? "";
        var fileNameWithoutExt = Path.GetFileNameWithoutExtension(outputPath);
        var extension = isCsv ? ".csv" : ".xlsx";
        return Path.Combine(directory, $"{fileNameWithoutExt}_manual{extension}");
    }

    private static string GetItemsOutputPath(string outputPath, bool isCsv)
    {
        var directory = Path.GetDirectoryName(outputPath) ?? "";
        var fileNameWithoutExt = Path.GetFileNameWithoutExtension(outputPath);
        var extension = isCsv ? ".csv" : ".xlsx";
        return Path.Combine(directory, $"{fileNameWithoutExt}_items{extension}");
    }
}
