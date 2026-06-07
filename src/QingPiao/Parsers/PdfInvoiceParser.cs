using System.Text;
using System.Text.RegularExpressions;
using QingPiao.Utils;
using UglyToad.PdfPig;

namespace QingPiao.Parsers;

// 发票类型枚举
public enum InvoiceType
{
    DigitalInvoice,  // 数电票：电子发票（普通发票）或电子发票（增值税专用发票）
    PaperInvoice,    // 纸电票：增值税电子普通发票或增值税电子专用发票
    Unknown          // 未知类型
}

public static partial class PdfInvoiceParser
{
    public static List<ParseResult> ParseAll(string filePath, CompanyLibrary? companyLib = null, bool debug = false)
    {
        var results = new List<ParseResult>();

        try
        {
            var pages = ExtractPages(filePath);

            if (pages.Count == 0)
            {
                results.Add(ParseResult.NeedManual(filePath, "图片PDF，无法提取文字"));
                return results;
            }

            var allText = string.Join(" ", pages);
            var text = CleanText(allText);

            if (debug)
            {
                Console.WriteLine();
                Console.WriteLine($"  [DEBUG] 文件: {Path.GetFileName(filePath)}");
                Console.WriteLine($"  [DEBUG] 页数: {pages.Count}");
                Console.WriteLine($"  [DEBUG] 清理后文字长度: {text.Length}");
                Console.WriteLine($"  [DEBUG] 提取内容:");
                Console.WriteLine($"  {text.Substring(0, Math.Min(text.Length, 600))}");
                Console.WriteLine();
            }

            if (text.Length < 10)
            {
                results.Add(ParseResult.NeedManual(filePath, "图片PDF，无法提取文字"));
                return results;
            }

            var invoiceTexts = SplitInvoices(text, debug);

            if (debug)
            {
                Console.WriteLine($"  [DEBUG] 识别到 {invoiceTexts.Count} 张发票");
            }

            foreach (var invoiceText in invoiceTexts)
            {
                var invoice = ParseInvoiceText(invoiceText, filePath, companyLib, debug);

                if (!string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
                {
                    results.Add(ParseResult.Succeed(invoice));
                }
                else
                {
                    results.Add(ParseResult.NeedManual(filePath, "未能识别发票号码"));
                }
            }

            if (results.Count == 0)
            {
                results.Add(ParseResult.NeedManual(filePath, "未能识别发票号码，可能为图片PDF"));
            }

            return results;
        }
        catch (Exception ex)
        {
            results.Clear();
            results.Add(ParseResult.NeedManual(filePath, $"PDF 解析失败: {ex.Message}"));
            return results;
        }
    }

    public static ParseResult Parse(string filePath, CompanyLibrary? companyLib = null, bool debug = false)
    {
        var results = ParseAll(filePath, companyLib, debug);
        return results[0];
    }

    private static List<string> ExtractPages(string filePath)
    {
        var pages = new List<string>();

        using var document = PdfDocument.Open(filePath);

        foreach (var page in document.GetPages())
        {
            var text = page.Text;
            if (!string.IsNullOrWhiteSpace(text))
            {
                pages.Add(text);
            }
        }

        return pages;
    }

    private static string CleanText(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return "";

        var sb = new StringBuilder();
        foreach (var c in rawText)
        {
            if (c == '\r' || c == '\n' || c == '\t')
                sb.Append(' ');
            else
                sb.Append(c);
        }

        var text = sb.ToString();
        while (text.Contains("  "))
            text = text.Replace("  ", " ");

        // 修复：在日期的"日"字后面添加空格，避免和公司名称连在一起
        text = Regex.Replace(text, @"(\d{4}年\d{1,2}月\d{1,2}日)([\u4e00-\u9fa5])", "$1 $2");

        // 修复：在"名称："后面添加空格
        text = text.Replace("名称：名称：", "名称： 名称： ");

        return text.Trim();
    }

    // 检测发票类型
    private static InvoiceType DetectInvoiceType(string text)
    {
        // 数电票特征：标题包含"电子发票（"，标签包含"信息"
        if (text.Contains("电子发票（") || text.Contains("电子发票("))
            return InvoiceType.DigitalInvoice;
        
        // 纸电票特征：标题包含"增值税电子"
        if (text.Contains("增值税电子"))
            return InvoiceType.PaperInvoice;
        
        return InvoiceType.Unknown;
    }

    private static List<string> SplitInvoices(string text, bool debug = false)
    {
        var invoices = new List<string>();

        var invoiceHeaders = new[]
        {
            "电子发票（增值税专用发票）",
            "电子发票（普通发票）",
            "增值税电子普通发票",
            "增值税电子专用发票"
        };

        var positions = new List<int>();
        foreach (var header in invoiceHeaders)
        {
            int index = 0;
            while ((index = text.IndexOf(header, index, StringComparison.OrdinalIgnoreCase)) != -1)
            {
                positions.Add(index);
                index += header.Length;
            }
        }

        positions.Sort();

        if (positions.Count <= 1)
        {
            invoices.Add(text);
            return invoices;
        }

        for (int i = 0; i < positions.Count; i++)
        {
            int start = positions[i];
            int end = (i + 1 < positions.Count) ? positions[i + 1] : text.Length;
            invoices.Add(text.Substring(start, end - start));
        }

        return invoices;
    }

    public static Invoice ParseInvoiceText(string text, string filePath, CompanyLibrary? companyLib, bool debug = false)
    {
        var invoice = new Invoice
        {
            FileName = Path.GetFileName(filePath)
        };

        // 0. 检测发票类型（数电票或纸电票）
        var invoiceType = DetectInvoiceType(text);
        if (debug)
        {
            Console.WriteLine($"  [DEBUG] 发票类型: {invoiceType}");
        }

        // 1. 提取发票号码和日期
        invoice.InvoiceNumber = ExtractInvoiceNumber(text);
        invoice.IssueDate = ExtractDate(text);

        // 2. 提取所有金额（￥或¥后面的数字）
        var moneyValues = ExtractMoneyValues(text);

        // 3. 提取公司名称和税号（使用公司库）
        var companies = ExtractCompaniesAndTaxIds(text, invoice.InvoiceNumber, companyLib, debug);

        // 4. 分配购买方和销售方（根据发票类型使用不同逻辑）
        AssignParties(companies, invoice, companyLib, debug, text, invoiceType);

        // 5. 分配金额
        AssignAmounts(moneyValues, invoice, debug);

        // 6. 提取明细项目
        invoice.Items = ExtractItems(text, invoice.InvoiceNumber, debug);

        return invoice;
    }

    private static string ExtractInvoiceNumber(string text)
    {
        var match = Regex.Match(text, @"发票号码[：:\s]*(\d{8,20})");
        if (match.Success)
            return match.Groups[1].Value;

        match = Regex.Match(text, @"票据号码[：:\s]*(\d{8,20})");
        if (match.Success)
            return match.Groups[1].Value;

        var kwIdx = text.IndexOf("发票号码", StringComparison.Ordinal);
        if (kwIdx >= 0)
        {
            var after = text.Substring(kwIdx + 4);
            match = Regex.Match(after, @"(\d{8,20})");
            if (match.Success)
                return match.Groups[1].Value;
        }

        // 尝试匹配独立的20位数字（数电票发票号码）
        match = Regex.Match(text, @"(?<!\d)(\d{20})(?!\d)");
        if (match.Success)
            return match.Groups[1].Value;

        // 尝试匹配独立的12位数字（纸电票发票号码）
        match = Regex.Match(text, @"(?<!\d)(\d{12})(?!\d)");
        if (match.Success)
            return match.Groups[1].Value;

        return "";
    }

    private static string ExtractDate(string text)
    {
        var match = Regex.Match(text, @"(\d{4}年\d{1,2}月\d{1,2}日)");
        if (match.Success)
            return match.Groups[1].Value;

        match = Regex.Match(text, @"(\d{4}-\d{1,2}-\d{1,2})");
        if (match.Success)
            return match.Groups[1].Value;

        // 支持 2022 12 27 格式
        match = Regex.Match(text, @"(\d{4})\s+(\d{1,2})\s+(\d{1,2})");
        if (match.Success)
            return $"{match.Groups[1].Value}年{match.Groups[2].Value}月{match.Groups[3].Value}日";

        return "";
    }

    private static List<string> ExtractMoneyValues(string text)
    {
        var values = new List<string>();
        var matches = MoneyPattern().Matches(text);

        foreach (Match m in matches)
        {
            var val = m.Groups[1].Value;
            if (val.Length <= 10 && !val.Contains("2025") && !val.Contains("2026"))
                values.Add(val);
        }

        return values;
    }

    private static List<(string Name, string TaxId, int Position)> ExtractCompaniesAndTaxIds(string text, string invoiceNumber, CompanyLibrary? companyLib, bool debug)
    {
        var result = new List<(string Name, string TaxId, int Position)>();

        // 找到所有公司名称
        var companyMatches = CompanyNamePattern().Matches(text);
        var companies = new List<(string Name, int Position)>();
        foreach (Match m in companyMatches)
        {
            var name = m.Groups[1].Value;
            if (name.Length >= 4 && !name.Contains("国家税务总局") && !name.Contains("税务局") && !name.Contains("银行"))
            {
                // 拆分连在一起的公司名
                var fixedName = FixCompanyName(name);
                if (fixedName != name)
                {
                    // 拆分后添加第一个公司名
                    companies.Add((fixedName, m.Index));
                    
                    // 添加第二个公司名（从第一个公司名之后开始）
                    var secondName = name.Substring(fixedName.Length);
                    if (!string.IsNullOrEmpty(secondName) && secondName.Length >= 4)
                    {
                        companies.Add((secondName, m.Index + fixedName.Length));
                    }
                }
                else
                {
                    companies.Add((name, m.Index));
                }
            }
        }

        // 找到所有税号（企业税号和身份证号）
        var taxIds = new List<(string Id, int Position, string Type)>();

        // 企业税号：18位
        foreach (Match m in CompanyTaxIdPattern().Matches(text))
        {
            var id = m.Groups[1].Value;
            // 排除发票号码和包含ujph的测试数据
            if (id != invoiceNumber && !id.Contains("ujph"))
            {
                // 包含字母的18位字符串一定是税号
                bool hasLetter = id.Any(c => char.IsLetter(c));
                // 纯数字的18位字符串，检查前后是否是数字（排除银行账号等长数字串的一部分）
                bool isIsolated = !hasLetter && 
                    (m.Index == 0 || !char.IsDigit(text[m.Index - 1])) &&
                    (m.Index + 18 >= text.Length || !char.IsDigit(text[m.Index + 18]));
                
                if (hasLetter || isIsolated)
                    taxIds.Add((id, m.Index, "company"));
            }
        }

        // 身份证号：18位，最后一位可以是X
        var personalNames = new List<(string Name, string Id, int Position)>();
        foreach (Match m in PersonalIdPattern().Matches(text))
        {
            var id = m.Groups[1].Value;
            if (id != invoiceNumber)
            {
                taxIds.Add((id, m.Index, "personal"));
                
                // 尝试提取个人姓名（身份证号前的2-4个中文字符）
                var nameMatch = Regex.Match(text.Substring(Math.Max(0, m.Index - 10), Math.Min(10, m.Index)), @"([\u4e00-\u9fa5]{2,4})$");
                if (nameMatch.Success)
                {
                    var personalName = nameMatch.Groups[1].Value;
                    // 排除一些常见的非姓名词汇
                    if (!personalName.Contains("公司") && !personalName.Contains("名称") && 
                        !personalName.Contains("税务") && !personalName.Contains("地址"))
                    {
                        personalNames.Add((personalName, id, m.Index - nameMatch.Groups[1].Length));
                    }
                }
            }
        }

        // 旧版税号/身份证号：15位
        foreach (Match m in OldIdPattern().Matches(text))
        {
            var id = m.Groups[1].Value;
            if (id != invoiceNumber)
            {
                // 检查前面是否有"银行"、"账号"、"账户"等关键词，排除银行账号
                var before = text.Substring(Math.Max(0, m.Index - 20), Math.Min(20, m.Index));
                if (!before.Contains("银行") && !before.Contains("账号") && !before.Contains("账户"))
                    taxIds.Add((id, m.Index, "old"));
            }
        }

        // 按位置排序
        taxIds.Sort((a, b) => a.Position.CompareTo(b.Position));

        // 校验税号
        if (debug)
        {
            Console.WriteLine($"  [DEBUG] 公司名称: {string.Join(", ", companies.Select(c => c.Name))}");
            Console.WriteLine($"  [DEBUG] 税号: {string.Join(", ", taxIds.Select(t => $"{t.Id}({t.Type})"))}");
            
            foreach (var taxId in taxIds)
            {
                var validation = TaxIdValidator.Validate(taxId.Id);
                if (validation.IsValid)
                    Console.WriteLine($"  [DEBUG] 税号校验通过: {taxId.Id} ({validation.IdType})");
                else
                    Console.WriteLine($"  [DEBUG] 税号校验失败: {taxId.Id} - {validation.ErrorMessage}");
            }
        }

        // 按位置顺序配对公司名称和税号
        // 先按位置排序
        companies.Sort((a, b) => a.Position.CompareTo(b.Position));
        taxIds.Sort((a, b) => a.Position.CompareTo(b.Position));

        int companyIdx = 0;
        int taxIdx = 0;
        while (companyIdx < companies.Count || taxIdx < taxIds.Count)
        {
            string name = companyIdx < companies.Count ? companies[companyIdx].Name : "";
            string taxId = taxIdx < taxIds.Count ? taxIds[taxIdx].Id : "";
            int companyPos = companyIdx < companies.Count ? companies[companyIdx].Position : int.MaxValue;
            int taxPos = taxIdx < taxIds.Count ? taxIds[taxIdx].Position : int.MaxValue;

            if (taxIdx < taxIds.Count && (companyIdx >= companies.Count || taxPos < companyPos))
            {
                // 税号在公司名称之前，先添加税号
                result.Add(("", taxId, taxPos));
                taxIdx++;
            }
            else if (companyIdx < companies.Count)
            {
                if (taxIdx < taxIds.Count && Math.Abs(taxPos - companyPos) < 100)
                {
                    // 公司名称和税号距离较近，配对它们
                    result.Add((name, taxId, companyPos));
                    companyIdx++;
                    taxIdx++;
                }
                else
                {
                    // 只有公司名称，没有税号
                    result.Add((name, "", companyPos));
                    companyIdx++;
                }
            }
        }

        // 使用公司库验证和补充信息
        if (companyLib != null && companyLib.Count > 0)
        {
            for (int i = 0; i < result.Count; i++)
            {
                var item = result[i];
                
                // 如果有税号但没有名称，从公司库查找
                if (string.IsNullOrEmpty(item.Name) && !string.IsNullOrEmpty(item.TaxId))
                {
                    var company = companyLib.FindByTaxId(item.TaxId);
                    if (company != null)
                    {
                        result[i] = (company.Name, company.TaxId, item.Position);
                        if (debug)
                            Console.WriteLine($"  [DEBUG] 公司库补充: {company.Name} -> {company.TaxId}");
                    }
                }
                
                // 如果有名称但没有税号，从公司库查找
                if (!string.IsNullOrEmpty(item.Name) && string.IsNullOrEmpty(item.TaxId))
                {
                    var company = companyLib.FindByName(item.Name);
                    if (company != null)
                    {
                        result[i] = (item.Name, company.TaxId, item.Position);
                        if (debug)
                            Console.WriteLine($"  [DEBUG] 公司库补充税号: {item.Name} -> {company.TaxId}");
                    }
                }
            }
        }

        // 添加个人姓名（格式：个人（***））
        foreach (var pn in personalNames)
        {
            // 检查是否已经有对应的税号条目
            var existingIdx = result.FindIndex(r => r.TaxId == pn.Id);
            if (existingIdx >= 0)
            {
                // 更新现有条目的名称
                var existing = result[existingIdx];
                if (string.IsNullOrEmpty(existing.Name))
                {
                    result[existingIdx] = ($"个人（{pn.Name}）", existing.TaxId, existing.Position);
                    if (debug)
                        Console.WriteLine($"  [DEBUG] 添加个人姓名: 个人（{pn.Name}） -> {pn.Id}");
                }
            }
            else
            {
                // 添加新条目
                result.Add(($"个人（{pn.Name}）", pn.Id, pn.Position));
                if (debug)
                    Console.WriteLine($"  [DEBUG] 添加个人姓名: 个人（{pn.Name}） -> {pn.Id}");
            }
        }

        return result;
    }

    private static void AssignParties(List<(string Name, string TaxId, int Position)> companies, Invoice invoice, CompanyLibrary? companyLib, bool debug, string? text = null, InvoiceType invoiceType = InvoiceType.Unknown)
    {
        // 过滤掉没有名称的条目和字段标签
        var fieldLabels = new HashSet<string> { "名称", "统一社会", "统一社会信用", "规格型号", "项目名称" };
        var validCompanies = companies.Where(c =>
            !string.IsNullOrEmpty(c.Name) &&
            (c.Name.Length >= 4 || c.Name.StartsWith("个人（")) &&  // 允许个人姓名格式
            !fieldLabels.Contains(c.Name)
        ).ToList();

        // 拆分连在一起的公司名
        for (int i = 0; i < validCompanies.Count; i++)
        {
            var (name, taxId, position) = validCompanies[i];
            var fixedName = FixCompanyName(name);
            if (fixedName != name)
            {
                validCompanies[i] = (fixedName, taxId, position);
            }
        }

        // 验证税号长度（15-18位）
        for (int i = 0; i < validCompanies.Count; i++)
        {
            var (name, taxId, position) = validCompanies[i];
            if (!string.IsNullOrEmpty(taxId) && (taxId.Length < 15 || taxId.Length > 18))
            {
                validCompanies[i] = (name, "", position); // 清除无效税号
            }
        }

        // 去重：如果同一家公司出现多次，保留第一次出现的位置
        // 注意：
        // 1. 完全相同的名称是重复
        // 2. 位置相近的子字符串是重复（如"XX贸易有限公司"和"贸易有限公司"）
        // 3. 分公司关系不是重复（如"XX有限公司"和"XX有限公司酒店管理分公司"）
        var deduplicatedCompanies = new List<(string Name, string TaxId, int Position)>();
        foreach (var company in validCompanies.OrderBy(c => c.Position))
        {
            bool isDuplicate = false;
            foreach (var existing in deduplicatedCompanies)
            {
                // 检查是否是完全相同的名称
                if (company.Name == existing.Name)
                {
                    isDuplicate = true;
                    break;
                }
                
                // 检查是否是位置相近的子字符串（位置差小于10）
                // 例如"上海京东世纪贸易有限公司"@433 和 "世纪贸易有限公司"@445
                if (Math.Abs(company.Position - existing.Position) < 10)
                {
                    if (existing.Name.Contains(company.Name) || company.Name.Contains(existing.Name))
                    {
                        isDuplicate = true;
                        break;
                    }
                }
                
                // 检查是否是分公司关系：一个名称包含另一个名称，且以"分公司"结尾
                // 例如"XX有限公司酒店管理分公司"包含"XX有限公司"
                // 这种情况不是重复，而是不同的实体
            }
            if (!isDuplicate)
            {
                deduplicatedCompanies.Add(company);
            }
        }
        validCompanies = deduplicatedCompanies;

        if (debug)
        {
            Console.WriteLine($"  [DEBUG] 有效公司: {string.Join(", ", validCompanies.Select(c => $"{c.Name}@{c.Position}"))}");
        }

        // 基于发票文本中的标签位置分配购买方和销售方
        // 根据发票类型使用不同的解析逻辑
        // 传递完整的 companies 列表（包含独立税号），用于数电票的税号位置判断
        var (buyerCompanies, sellerCompanies) = ClassifyCompaniesByLabel(validCompanies, text, debug, invoiceType, companies);

        if (buyerCompanies.Count > 0)
        {
            invoice.BuyerName = buyerCompanies[0].Name;
            invoice.BuyerTaxID = buyerCompanies[0].TaxId;
        }
        if (sellerCompanies.Count > 0)
        {
            invoice.SellerName = sellerCompanies[0].Name;
            invoice.SellerTaxID = sellerCompanies[0].TaxId;
        }

        // 验证购买方和销售方不能相同
        if (!string.IsNullOrEmpty(invoice.BuyerName) && !string.IsNullOrEmpty(invoice.SellerName))
        {
            if (invoice.BuyerName == invoice.SellerName)
            {
                // 如果名称相同，尝试使用税号区分
                if (!string.IsNullOrEmpty(invoice.BuyerTaxID) && !string.IsNullOrEmpty(invoice.SellerTaxID) &&
                    invoice.BuyerTaxID != invoice.SellerTaxID)
                {
                    // 税号不同，说明是不同的公司，保持原样
                }
                else
                {
                    // 名称相同且税号相同或为空，清空销售方
                    invoice.SellerName = "";
                    invoice.SellerTaxID = "";
                }
            }
        }

        // 验证购买方和销售方税号不能相同
        if (!string.IsNullOrEmpty(invoice.BuyerTaxID) && !string.IsNullOrEmpty(invoice.SellerTaxID) &&
            invoice.BuyerTaxID == invoice.SellerTaxID)
        {
            if (debug)
                Console.WriteLine($"  [DEBUG] 警告: 购买方和销售方税号相同 {invoice.BuyerTaxID}，清空销售方税号");
            invoice.SellerTaxID = "";
        }

        // 如果标签判断未能分配，回退到位置顺序
        if (string.IsNullOrEmpty(invoice.BuyerName) && string.IsNullOrEmpty(invoice.SellerName) && validCompanies.Count >= 2)
        {
            invoice.BuyerName = validCompanies[0].Name;
            invoice.BuyerTaxID = validCompanies[0].TaxId;
            invoice.SellerName = validCompanies[1].Name;
            invoice.SellerTaxID = validCompanies[1].TaxId;
        }
        else if (string.IsNullOrEmpty(invoice.BuyerName) && validCompanies.Count >= 1)
        {
            invoice.BuyerName = validCompanies[0].Name;
            invoice.BuyerTaxID = validCompanies[0].TaxId;
        }

        // 如果税号还是空的，从所有税号中找（验证长度）
        if (string.IsNullOrEmpty(invoice.BuyerTaxID) || string.IsNullOrEmpty(invoice.SellerTaxID))
        {
            var allTaxIds = companies.Where(c => !string.IsNullOrEmpty(c.TaxId) && c.TaxId.Length >= 15 && c.TaxId.Length <= 18)
                .Select(c => c.TaxId).Distinct().ToList();
            if (allTaxIds.Count >= 2)
            {
                if (string.IsNullOrEmpty(invoice.BuyerTaxID))
                    invoice.BuyerTaxID = allTaxIds[0];
                if (string.IsNullOrEmpty(invoice.SellerTaxID))
                {
                    // 确保销售方税号与购买方不同
                    var sellerCandidate = allTaxIds.FirstOrDefault(t => t != invoice.BuyerTaxID);
                    if (!string.IsNullOrEmpty(sellerCandidate))
                        invoice.SellerTaxID = sellerCandidate;
                }
            }
            else if (allTaxIds.Count == 1 && string.IsNullOrEmpty(invoice.BuyerTaxID))
            {
                invoice.BuyerTaxID = allTaxIds[0];
            }
        }

        // 使用公司库验证和补充信息
        if (companyLib != null && companyLib.Count > 0)
        {
            // 验证购买方
            if (!string.IsNullOrEmpty(invoice.BuyerTaxID))
            {
                var buyer = companyLib.FindByTaxId(invoice.BuyerTaxID);
                if (buyer != null && string.IsNullOrEmpty(invoice.BuyerName))
                {
                    invoice.BuyerName = buyer.Name;
                    if (debug)
                        Console.WriteLine($"  [DEBUG] 公司库补充购买方名称: {buyer.Name}");
                }
            }

            // 验证销售方
            if (!string.IsNullOrEmpty(invoice.SellerTaxID))
            {
                var seller = companyLib.FindByTaxId(invoice.SellerTaxID);
                if (seller != null && string.IsNullOrEmpty(invoice.SellerName))
                {
                    invoice.SellerName = seller.Name;
                    if (debug)
                        Console.WriteLine($"  [DEBUG] 公司库补充销售方名称: {seller.Name}");
                }
            }
        }
    }

    private static (List<(string Name, string TaxId, int Position)> Buyers, List<(string Name, string TaxId, int Position)> Sellers)
        ClassifyCompaniesByLabel(List<(string Name, string TaxId, int Position)> companies, string? text, bool debug, InvoiceType invoiceType = InvoiceType.Unknown, List<(string Name, string TaxId, int Position)>? allCompanies = null)
    {
        var buyers = new List<(string Name, string TaxId, int Position)>();
        var sellers = new List<(string Name, string TaxId, int Position)>();

        if (string.IsNullOrWhiteSpace(text) || companies.Count == 0)
            return (buyers, sellers);

        // 根据发票类型查找不同的标签
        int buyerLabelPos = -1;
        int sellerLabelPos = -1;

        if (invoiceType == InvoiceType.DigitalInvoice)
        {
            // 数电票：查找"购买方信息"和"销售方信息"
            int pos = text.IndexOf("购买方信息", StringComparison.Ordinal);
            if (pos >= 0)
                buyerLabelPos = pos;

            pos = text.IndexOf("销售方信息", StringComparison.Ordinal);
            if (pos >= 0)
                sellerLabelPos = pos;
        }
        else
        {
            // 纸电票或未知类型：查找"购买方"和"销售方"（不带"信息"）
            int pos = text.IndexOf("购买方", StringComparison.Ordinal);
            if (pos >= 0)
                buyerLabelPos = pos;

            pos = text.IndexOf("销售方", StringComparison.Ordinal);
            if (pos >= 0)
                sellerLabelPos = pos;
        }

        if (debug)
        {
            Console.WriteLine($"  [DEBUG] 购买方标签位置: {buyerLabelPos}, 销售方标签位置: {sellerLabelPos}");
        }

        // 两个标签都找不到，无法判断
        if (buyerLabelPos < 0 && sellerLabelPos < 0)
            return (buyers, sellers);

        // 只找到一个标签时，检查是否所有公司都在标签之后
        if (buyerLabelPos >= 0 && sellerLabelPos < 0)
        {
            bool allAfterBuyer = companies.All(c => c.Position > buyerLabelPos);
            if (allAfterBuyer && companies.Count >= 2)
            {
                // 所有公司都在购买方标签之后，按顺序分配（第一个是购买方，第二个是销售方）
                buyers.Add(companies[0]);
                sellers.Add(companies[1]);
            }
            else
            {
                foreach (var c in companies)
                {
                    if (c.Position > buyerLabelPos)
                        buyers.Add(c);
                    else
                        sellers.Add(c);
                }
            }
            return (buyers, sellers);
        }
        if (sellerLabelPos >= 0 && buyerLabelPos < 0)
        {
            bool allAfterSeller = companies.All(c => c.Position > sellerLabelPos);
            if (allAfterSeller && companies.Count >= 2)
            {
                // 所有公司都在销售方标签之后，按顺序分配（第一个是购买方，第二个是销售方）
                buyers.Add(companies[0]);
                sellers.Add(companies[1]);
            }
            else
            {
                foreach (var c in companies)
                {
                    if (c.Position > sellerLabelPos)
                        sellers.Add(c);
                    else
                        buyers.Add(c);
                }
            }
            return (buyers, sellers);
        }

        // 两个标签都找到，根据发票类型使用不同的分类策略
        int maxLabelPos = Math.Max(buyerLabelPos, sellerLabelPos);
        bool allAfterLabels = companies.All(c => c.Position > maxLabelPos);

        if (allAfterLabels && companies.Count >= 2)
        {
            // 所有公司都在两个标签之后，按发票类型分别处理
            switch (invoiceType)
            {
                case InvoiceType.DigitalInvoice:
                    // 数电票：使用税号位置法分类
                    return ClassifyDigitalInvoice(companies, allCompanies, debug);
                case InvoiceType.PaperInvoice:
                    // 纸电票：购买方总是列在销售方之前（单列布局，文本顺序正确）
                    buyers.Add(companies[0]);
                    sellers.Add(companies[1]);
                    break;
                default:
                    // 未知类型：尝试税号位置法，失败则回退到标签顺序
                    var result = ClassifyDigitalInvoice(companies, allCompanies, debug);
                    if (result.Buyers.Count > 0 && result.Sellers.Count > 0)
                        return result;
                    bool buyerFirst = buyerLabelPos < sellerLabelPos;
                    if (buyerFirst)
                    {
                        buyers.Add(companies[0]);
                        sellers.Add(companies[1]);
                    }
                    else
                    {
                        sellers.Add(companies[0]);
                        buyers.Add(companies[1]);
                    }
                    break;
            }
        }
        else
        {
            // 公司可能在标签之间
            bool buyerFirst = buyerLabelPos < sellerLabelPos;
            foreach (var c in companies)
            {
                if (buyerFirst)
                {
                    if (c.Position >= buyerLabelPos && c.Position < sellerLabelPos)
                        buyers.Add(c);
                    else if (c.Position >= sellerLabelPos)
                        sellers.Add(c);
                    else
                        buyers.Add(c);
                }
                else
                {
                    if (c.Position >= sellerLabelPos && c.Position < buyerLabelPos)
                        sellers.Add(c);
                    else if (c.Position >= buyerLabelPos)
                        buyers.Add(c);
                    else
                        sellers.Add(c);
                }
            }
        }

        return (buyers, sellers);
    }

    /// <summary>
    /// 数电票购买方/销售方分类（两列布局专用）
    /// 
    /// 数电票是两列布局：左列=购买方，右列=销售方。
    /// PdfPig 从左到右读取文本，导致购买方税号（左列）在文本中出现在销售方税号（右列）之前。
    /// 因此不能用公司名称的文本位置来判断，而应该用税号的文本位置来判断：
    /// - 第一个税号 = 购买方税号（左列先读到）
    /// - 第二个税号 = 销售方税号
    /// </summary>
    private static (List<(string Name, string TaxId, int Position)> Buyers, List<(string Name, string TaxId, int Position)> Sellers)
        ClassifyDigitalInvoice(List<(string Name, string TaxId, int Position)> companies, List<(string Name, string TaxId, int Position)>? allCompanies, bool debug)
    {
        var buyers = new List<(string Name, string TaxId, int Position)>();
        var sellers = new List<(string Name, string TaxId, int Position)>();

        if (allCompanies != null && companies.Count == 2)
        {
            // 获取所有税号（包括独立条目），按文本位置排序
            var allTaxIds = allCompanies
                .Where(c => !string.IsNullOrEmpty(c.TaxId) && c.TaxId.Length >= 15 && c.TaxId.Length <= 18)
                .OrderBy(c => c.Position)
                .DistinctBy(c => c.TaxId)
                .ToList();

            if (allTaxIds.Count >= 2)
            {
                var firstTaxId = allTaxIds[0].TaxId;   // 购买方税号（左列先读到）
                var secondTaxId = allTaxIds[1].TaxId;   // 销售方税号

                var company0TaxId = companies[0].TaxId;
                var company1TaxId = companies[1].TaxId;

                // 根据公司配对的税号判断其角色
                bool company0IsSeller = (company0TaxId == secondTaxId);
                bool company1IsBuyer = (company1TaxId == firstTaxId);
                bool company0IsBuyer = (company0TaxId == firstTaxId);
                bool company1IsSeller = (company1TaxId == secondTaxId);

                if (company0IsSeller || company1IsBuyer)
                {
                    // 公司0配对了销售方税号，或公司1配对了购买方税号
                    sellers.Add(companies[0]);
                    buyers.Add(companies[1]);
                }
                else if (company0IsBuyer || company1IsSeller)
                {
                    // 公司0配对了购买方税号，或公司1配对了销售方税号
                    buyers.Add(companies[0]);
                    sellers.Add(companies[1]);
                }
                else
                {
                    // 无法通过税号配对判断，回退到税号位置顺序
                    // 文本中先出现的税号是购买方（左列），对应的公司是购买方
                    buyers.Add(companies[0]);
                    sellers.Add(companies[1]);
                }

                if (debug)
                {
                    Console.WriteLine($"  [DEBUG] 数电票税号位置法: 购买方税号={firstTaxId}, 销售方税号={secondTaxId}");
                    Console.WriteLine($"  [DEBUG] 购买方={buyers[0].Name}, 销售方={sellers[0].Name}");
                }
            }
            else
            {
                // 税号不足，无法用税号位置法，按顺序分配
                buyers.Add(companies[0]);
                sellers.Add(companies[1]);
            }
        }
        else
        {
            // 数据不足，按顺序分配
            buyers.Add(companies[0]);
            sellers.Add(companies[1]);
        }

        return (buyers, sellers);
    }

    private static void AssignAmounts(List<string> moneyValues, Invoice invoice, bool debug)
    {
        if (debug)
        {
            Console.WriteLine($"  [DEBUG] 金额值: {string.Join(", ", moneyValues)}");
        }

        if (moneyValues.Count == 0)
            return;

        // 找价税合计：最大的值通常是价税合计
        var total = FindTotalFromText(moneyValues);
        if (!string.IsNullOrEmpty(total))
        {
            invoice.Total = total;

            // 从列表中移除价税合计，剩下的第一个是金额，第二个是税额
            var remaining = moneyValues.Where(v => v != total).ToList();
            if (remaining.Count >= 2)
            {
                invoice.Amount = remaining[0];
                invoice.TaxAmount = remaining[1];
            }
            else if (remaining.Count == 1)
            {
                invoice.Amount = remaining[0];
            }
        }
        else if (moneyValues.Count >= 3)
        {
            invoice.Amount = moneyValues[moneyValues.Count - 3];
            invoice.TaxAmount = moneyValues[moneyValues.Count - 2];
            invoice.Total = moneyValues[moneyValues.Count - 1];
        }
        else if (moneyValues.Count == 2)
        {
            invoice.Amount = moneyValues[0];
            invoice.TaxAmount = moneyValues[1];
        }
    }

    private static string FindTotalFromText(List<string> moneyValues)
    {
        if (moneyValues.Count == 0)
            return "";

        var parsed = new List<(string Original, decimal Value)>();
        foreach (var val in moneyValues)
        {
            if (decimal.TryParse(val.Replace(",", ""), out var num))
                parsed.Add((val, num));
        }

        if (parsed.Count > 0)
        {
            return parsed.OrderByDescending(p => p.Value).First().Original;
        }

        return moneyValues.Last();
    }

    private static List<InvoiceItem> ExtractItems(string text, string invoiceNumber, bool debug)
    {
        var items = new List<InvoiceItem>();

        // 找到所有 *中文* 格式的项目名称边界
        var namePattern = new Regex(@"\*([\u4e00-\u9fa5][^*]{1,30})\*");
        var itemBoundaries = new List<(int Index, int Length, string Name)>();
        foreach (Match m in namePattern.Matches(text))
        {
            var name = m.Groups[1].Value;
            // 过滤密码区等非项目名称
            if (name.Contains("+") || name.Contains("-") || name.Contains(">") || name.Contains("<"))
                continue;
            if (name.Length < 2)
                continue;
            itemBoundaries.Add((m.Index, m.Length, name));
        }

        if (debug)
        {
            Console.WriteLine($"  [DEBUG] 找到 {itemBoundaries.Count} 个项目名称");
        }

        for (int i = 0; i < itemBoundaries.Count; i++)
        {
            var boundary = itemBoundaries[i];
            int textStart = boundary.Index + boundary.Length;
            int textEnd = (i + 1 < itemBoundaries.Count) ? itemBoundaries[i + 1].Index : text.Length;
            var itemText = text.Substring(textStart, textEnd - textStart).Trim();

            // 找税率（带%的数字）
            var rateMatch = Regex.Match(itemText, @"(\d+)%");
            if (rateMatch.Success)
            {
                var taxRate = rateMatch.Value;
                var afterRate = itemText.Substring(rateMatch.Index + rateMatch.Length).Trim();
                var beforeRate = itemText.Substring(0, rateMatch.Index).Trim();

                // 税率之后提取税额
                var afterRateNumbers = Regex.Matches(afterRate, @"(\d+(?:\.\d+)*)");
                string amount = "";
                string taxAmount = "";

                // 税率之前的数字
                var beforeNumbers = Regex.Matches(beforeRate, @"(\d+(?:\.\d+)*)");

                if (beforeNumbers.Count >= 1)
                {
                    var lastNum = beforeNumbers[beforeNumbers.Count - 1].Value;
                    // 检查是否是两个数字连在一起（如 879.65114.35）
                    var dotCount = lastNum.Count(c => c == '.');
                    if (dotCount >= 2)
                    {
                        // 金额总是2位小数，在第一个小数点后2位分割
                        var firstDot = lastNum.IndexOf('.');
                        var splitPos = firstDot + 3; // .XX 后面分割
                        if (splitPos < lastNum.Length)
                        {
                            amount = lastNum.Substring(0, splitPos);
                            taxAmount = lastNum.Substring(splitPos);
                        }
                        else
                        {
                            amount = lastNum;
                        }
                    }
                    else
                    {
                        amount = lastNum;
                    }
                }

                // 税率之后的数字是税额（如果之前没有从连写数字中提取到）
                if (string.IsNullOrEmpty(taxAmount) && afterRateNumbers.Count >= 1)
                {
                    var firstAfterNum = afterRateNumbers[0].Value;
                    var dotCount = firstAfterNum.Count(c => c == '.');
                    if (dotCount >= 2)
                    {
                        // 连写数字：金额.税额（2位小数）
                        var firstDot = firstAfterNum.IndexOf('.');
                        var splitPos = firstDot + 3;
                        if (string.IsNullOrEmpty(amount))
                            amount = firstAfterNum.Substring(0, splitPos);
                        taxAmount = firstAfterNum.Substring(splitPos);
                    }
                    else
                    {
                        taxAmount = firstAfterNum;
                    }
                }

                // 如果还没有金额，从税率之后的数字中提取
                if (string.IsNullOrEmpty(amount) && afterRateNumbers.Count >= 2)
                {
                    amount = afterRateNumbers[0].Value;
                    taxAmount = afterRateNumbers[1].Value;
                }

                items.Add(new InvoiceItem
                {
                    InvoiceNumber = invoiceNumber,
                    ItemName = $"*{boundary.Name}*",
                    Amount = amount,
                    TaxRate = taxRate,
                    TaxAmount = taxAmount
                });
            }
            else
            {
                // 尝试匹配免税或不征税
                var exemptMatch = Regex.Match(itemText, @"(免税|不征税|不征增值税)");
                if (exemptMatch.Success)
                {
                    var afterExempt = itemText.Substring(exemptMatch.Index + exemptMatch.Length).Trim();
                    var afterNumbers = Regex.Matches(afterExempt, @"(\d+(?:\.\d+)?)");

                    string amount = afterNumbers.Count >= 1 ? afterNumbers[0].Value : "";
                    string taxAmount = afterNumbers.Count >= 2 ? afterNumbers[1].Value : "";

                    items.Add(new InvoiceItem
                    {
                        InvoiceNumber = invoiceNumber,
                        ItemName = $"*{boundary.Name}*",
                        Amount = amount,
                        TaxRate = exemptMatch.Value,
                        TaxAmount = taxAmount
                    });
                }
            }
        }

        if (debug && items.Count > 0)
        {
            Console.WriteLine($"  [DEBUG] 明细项目: {items.Count} 个");
            foreach (var item in items)
            {
                Console.WriteLine($"    - {item.ItemName}: 金额={item.Amount} 税率={item.TaxRate} 税额={item.TaxAmount}");
            }
        }

        return items;
    }

    [GeneratedRegex(@"[￥¥]\s*([\d,]+(?:\.\d{1,2})?)")]
    private static partial Regex MoneyPattern();

    [GeneratedRegex(@"([\u4e00-\u9fa5]{4,}(?:（[\u4e00-\u9fa5]+）)?[\u4e00-\u9fa5]*(?:有限公司|股份有限公司|集团|公司|企业|商店|商行|工作室|修理店|分公司|研究院|民宿|酒店|旅馆|宾馆|饭店|餐厅|食堂))")]
    private static partial Regex CompanyNamePattern();

    // 企业税号：18位，必须包含字母（统一社会信用代码）
    // 格式：2位登记管理部门 + 6位行政区划码 + 9位组织机构码 + 1位校验码
    // 使用前瞻断言而不是后瞻断言，允许连续匹配
    [GeneratedRegex(@"([0-9A-Z]{2}[0-9]{6}[0-9A-Z]{10})")]
    private static partial Regex CompanyTaxIdPattern();

    // 身份证号：18位，第1位是1-6，最后一位可以是X
    [GeneratedRegex(@"(?<![0-9])([1-6][0-9]{16}[0-9Xx])(?![0-9])")]
    private static partial Regex PersonalIdPattern();

    // 旧版税号/身份证号：15位纯数字
    [GeneratedRegex(@"(?<![0-9])([1-9][0-9]{14})(?![0-9])")]
    private static partial Regex OldIdPattern();

    private static readonly HashSet<string> CompanySuffixes = new()
    {
        "公司", "店", "馆", "部", "行", "中心", "厂", "铺",
        "所", "院", "社", "处", "站", "场", "园", "室",
        "厅", "局", "委", "办", "队", "组", "团"
    };

    private static readonly HashSet<string> ProvincePrefixes = new()
    {
        "北京", "天津", "上海", "重庆",
        "河北", "山西", "辽宁", "吉林", "黑龙江",
        "江苏", "浙江", "安徽", "福建", "江西", "山东",
        "河南", "湖北", "湖南", "广东", "海南",
        "四川", "贵州", "云南", "陕西", "甘肃", "青海",
        "台湾", "内蒙古", "广西", "西藏", "宁夏", "新疆",
        "香港", "澳门"
    };

    private static string FixCompanyName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return name;

        // 检查是否以行政区划开头
        bool startsWithRegion = false;
        foreach (var prefix in ProvincePrefixes)
        {
            if (name.StartsWith(prefix))
            {
                startsWithRegion = true;
                break;
            }
        }

        // 如果不以行政区划开头，可能是大写金额，尝试移除
        if (!startsWithRegion)
        {
            var cleaned = Regex.Replace(name, @"^[零壹贰叁肆伍陆柒捌玖拾佰仟万亿元角分整圆]+", "");
            if (!string.IsNullOrEmpty(cleaned) && cleaned.Length >= 4)
            {
                name = cleaned;
            }
        }

        // 检查是否包含2个"公司"但不包含"分公司"
        int companyCount = 0;
        int idx = 0;
        while ((idx = name.IndexOf("公司", idx, StringComparison.OrdinalIgnoreCase)) != -1)
        {
            companyCount++;
            idx += 2;
        }

        bool hasFenGongSi = name.Contains("分公司");

        // 如果包含2个"公司"但不包含"分公司"，则拆分
        if (companyCount >= 2 && !hasFenGongSi)
        {
            int firstCompany = name.IndexOf("公司", StringComparison.OrdinalIgnoreCase);
            if (firstCompany >= 0)
            {
                // 返回第一个公司名（包含"公司"两个字）
                return name.Substring(0, firstCompany + 2);
            }
        }

        // 检查长度是否过长
        if (name.Length > 30)
        {
            // 尝试提取第一个公司名
            var match = Regex.Match(name, @"^(.+?(?:股份)?有限公司)");
            if (match.Success && match.Groups[1].Value.Length >= 4)
                return match.Groups[1].Value;

            // 尝试提取到第一个结尾字符
            foreach (var suffix in CompanySuffixes)
            {
                int suffixIdx = name.IndexOf(suffix, StringComparison.OrdinalIgnoreCase);
                if (suffixIdx >= 4)
                {
                    return name.Substring(0, suffixIdx + suffix.Length);
                }
            }
        }

        return name;
    }
}
