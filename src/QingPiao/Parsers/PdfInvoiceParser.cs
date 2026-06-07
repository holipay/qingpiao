using System.Text;
using System.Text.RegularExpressions;
using QingPiao.Utils;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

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

            // ═══════════════════════════════════════════════════════════════
            // 检测多页发票（数电票专用）
            // ═══════════════════════════════════════════════════════════════
            // 多页发票特征：
            // 1. 在开票日期和销售方信息之间有"共X页 第Y页"字样
            // 2. 最后一页：X == Y
            // 3. 只有最后一页有"价税合计（大写）"和人民币大写数字
            // ═══════════════════════════════════════════════════════════════
            var cleanedPages = pages.Select(p => CleanText(p)).ToList();
            var multiPageInfo = DetectMultiPageInvoice(cleanedPages, debug);

            string text;
            int lastPageIndex = -1;

            if (multiPageInfo != null)
            {
                // 多页发票：合并所有页面，但记录最后一页的索引
                text = string.Join(" ", cleanedPages);
                lastPageIndex = multiPageInfo.Value.LastPageIndex;

                if (debug)
                {
                    Console.WriteLine($"  [DEBUG] 检测到多页发票: 共{multiPageInfo.Value.TotalPages}页, 最后一页: 第{multiPageInfo.Value.LastPageIndex + 1}页");
                }
            }
            else
            {
                // 单页发票或多发票：正常合并
                text = string.Join(" ", cleanedPages);
            }

            text = CleanText(text);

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

            // ═══════════════════════════════════════════════════════════════
            // 多页发票：不拆分，作为一张发票处理
            // 单页发票：可能包含多张发票，需要拆分
            // ═══════════════════════════════════════════════════════════════
            List<string> invoiceTexts;
            if (multiPageInfo != null)
            {
                // 多页发票：整份PDF就是一张发票，不拆分
                invoiceTexts = new List<string> { text };
            }
            else
            {
                // 单页发票：可能包含多张发票，需要拆分
                invoiceTexts = SplitInvoices(text, debug);
            }

            if (debug)
            {
                Console.WriteLine($"  [DEBUG] 识别到 {invoiceTexts.Count} 张发票");
            }

            foreach (var invoiceText in invoiceTexts)
            {
                var invoice = ParseInvoiceText(invoiceText, filePath, companyLib, debug, lastPageIndex, cleanedPages);

                // ═══════════════════════════════════════════════════════════════
                // 发票基本验证规则
                // ═══════════════════════════════════════════════════════════════
                // 1. 必须有发票号码
                // 2. 必须同时有购买方和销售方（缺一不可）
                // 3. 购买方和销售方不能相同
                // ═══════════════════════════════════════════════════════════════

                // 验证1: 发票号码
                if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
                {
                    results.Add(ParseResult.NeedManual(filePath, "未能识别发票号码"));
                    continue;
                }

                // 验证2: 必须同时有购买方和销售方
                bool hasBuyer = !string.IsNullOrWhiteSpace(invoice.BuyerName);
                bool hasSeller = !string.IsNullOrWhiteSpace(invoice.SellerName);

                if (!hasBuyer && !hasSeller)
                {
                    results.Add(ParseResult.NeedManual(filePath, $"发票 {invoice.InvoiceNumber}: 未能识别购买方和销售方"));
                    continue;
                }
                if (!hasBuyer)
                {
                    results.Add(ParseResult.NeedManual(filePath, $"发票 {invoice.InvoiceNumber}: 未能识别购买方"));
                    continue;
                }
                if (!hasSeller)
                {
                    results.Add(ParseResult.NeedManual(filePath, $"发票 {invoice.InvoiceNumber}: 未能识别销售方"));
                    continue;
                }

                // 验证3: 购买方和销售方不能相同
                if (invoice.BuyerName == invoice.SellerName)
                {
                    // 如果名称相同，检查税号是否不同
                    if (!string.IsNullOrWhiteSpace(invoice.BuyerTaxID) &&
                        !string.IsNullOrWhiteSpace(invoice.SellerTaxID) &&
                        invoice.BuyerTaxID != invoice.SellerTaxID)
                    {
                        // 税号不同，说明是不同的公司，可以接受
                    }
                    else
                    {
                        // 名称相同且税号也相同或缺失，说明提取有误
                        results.Add(ParseResult.NeedManual(filePath, $"发票 {invoice.InvoiceNumber}: 购买方和销售方相同（{invoice.BuyerName}）"));
                        continue;
                    }
                }

                // 验证通过
                results.Add(ParseResult.Succeed(invoice));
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

    /// <summary>
    /// 检测多页发票信息
    /// </summary>
    private static (int TotalPages, int CurrentPage, int LastPageIndex)? DetectMultiPageInvoice(List<string> pages, bool debug)
    {
        // 查找"共X页 第Y页"模式
        var pattern = @"共(\d+)页\s*第(\d+)页";
        int totalPages = 0;
        int lastPageIndex = -1;

        for (int i = 0; i < pages.Count; i++)
        {
            var match = Regex.Match(pages[i], pattern);
            if (match.Success)
            {
                int total = int.Parse(match.Groups[1].Value);
                int current = int.Parse(match.Groups[2].Value);

                if (total > 1)
                {
                    totalPages = total;

                    // 最后一页：X == Y
                    if (total == current)
                    {
                        lastPageIndex = i;
                    }

                    if (debug)
                    {
                        Console.WriteLine($"  [DEBUG] 页面 {i + 1}: 共{total}页 第{current}页");
                    }
                }
            }
        }

        if (totalPages > 1 && lastPageIndex >= 0)
        {
            return (totalPages, 0, lastPageIndex);
        }

        return null;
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
            var text = ExtractPageText(page);
            if (!string.IsNullOrWhiteSpace(text))
            {
                pages.Add(text);
            }
        }

        return pages;
    }

    private static string ExtractPageText(UglyToad.PdfPig.Content.Page page)
    {
        var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters).ToList();
        if (words.Count == 0)
            return "";

        var sb = new StringBuilder();

        // Group words into rows by Y-coordinate (top of bounding box, with tolerance)
        var rowTolerance = 5.0;
        var rows = new List<(double Y, List<(string Text, double Left, double Right)> Words)>();

        foreach (var w in words.OrderBy(w => w.BoundingBox.Top))
        {
            var y = w.BoundingBox.Top;
            var existingRow = rows.FirstOrDefault(r => Math.Abs(r.Y - y) < rowTolerance);
            if (existingRow.Words == null)
            {
                rows.Add((y, new List<(string, double, double)>
                {
                    (w.Text, w.BoundingBox.Left, w.BoundingBox.Right)
                }));
            }
            else
            {
                existingRow.Words.Add((w.Text, w.BoundingBox.Left, w.BoundingBox.Right));
            }
        }

        // Output rows top to bottom, words left to right
        foreach (var row in rows.OrderByDescending(r => r.Y))
        {
            var sortedWords = row.Words.OrderBy(w => w.Left).ToList();
            AppendWords(sb, sortedWords);
            sb.Append(' ');
        }

        return sb.ToString().Trim();
    }

    private static void AppendWords(StringBuilder sb, List<(string Text, double Left, double Right)> words)
    {
        for (int i = 0; i < words.Count; i++)
        {
            if (i > 0)
            {
                var gap = words[i].Left - words[i - 1].Right;
                if (gap > 5)
                    sb.Append(' ');
            }
            sb.Append(words[i].Text);
        }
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

        // 修复：合并被拆分的关键词（数电票两列布局中单字被分开）
        // 购 买 方 → 购买方
        text = Regex.Replace(text, @"购\s+买\s+方", "购买方");
        text = Regex.Replace(text, @"销\s+售\s+方", "销售方");
        text = Regex.Replace(text, @"信\s+息", "信息");
        text = Regex.Replace(text, @"购\s+买\s+方\s+信\s+息", "购买方信息");
        text = Regex.Replace(text, @"销\s+售\s+方\s+信\s+息", "销售方信息");

        // 修复：在日期的"日"字后面添加空格，避免和公司名称连在一起
        text = Regex.Replace(text, @"(\d{4}年\d{1,2}月\d{1,2}日)([\u4e00-\u9fa5])", "$1 $2");

        // 修复：在"名称："后面添加空格
        text = text.Replace("名称：名称：", "名称： 名称： ");

        return text.Trim();
    }

    /// <summary>
    /// 检测发票类型
    /// 
    /// ╔═══════════════════════════════════════════════════════════════════════════╗
    /// ║  数电票 vs 纸电票 关键区别                                              ║
    /// ╠═══════════════════════════════════════════════════════════════════════════╣
    /// ║  数电票（电子发票）:                                                    ║
    /// ║    - 标题: "电子发票（普通发票）" 或 "电子发票（增值税专用发票）"       ║
    /// ║    - 布局: 购买方信息 | 销售方信息  （左列=购买方，右列=销售方）        ║
    /// ║    - 无"密码区"                                                        ║
    /// ║                                                                         ║
    /// ║  纸电票（增值税电子发票）:                                              ║
    /// ║    - 标题: "增值税电子普通发票" 或 "增值税电子专用发票"                 ║
    /// ║    - 布局: 购买方信息 | 密码区    （左列=购买方，右列=密码区）          ║
    /// ║          销售方信息 | 备注        （左列=销售方，右列=备注）             ║
    /// ║    - 有"密码区"字样                                                    ║
    /// ╚═══════════════════════════════════════════════════════════════════════════╝
    /// </summary>
    private static InvoiceType DetectInvoiceType(string text)
    {
        // 纸电票特征：包含"密码区"（最可靠的判断依据）
        if (text.Contains("密码区"))
            return InvoiceType.PaperInvoice;
        
        // 纸电票特征：标题包含"增值税电子"
        if (text.Contains("增值税电子"))
            return InvoiceType.PaperInvoice;
        
        // 数电票特征：标题包含"电子发票（"（无"密码区"）
        if (text.Contains("电子发票（") || text.Contains("电子发票("))
            return InvoiceType.DigitalInvoice;
        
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

    public static Invoice ParseInvoiceText(string text, string filePath, CompanyLibrary? companyLib, bool debug = false, int lastPageIndex = -1, List<string>? pages = null)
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
        // ═══════════════════════════════════════════════════════════════
        // 多页发票特殊处理：
        // 只有最后一页有"价税合计（大写）"和人民币大写数字
        // 因此需要从最后一页提取最终金额
        // ═══════════════════════════════════════════════════════════════
        if (lastPageIndex >= 0 && pages != null && lastPageIndex < pages.Count)
        {
            // 多页发票：从最后一页提取金额
            var lastPageText = pages[lastPageIndex];
            var lastPageMoneyValues = ExtractMoneyValues(lastPageText);

            if (debug)
            {
                Console.WriteLine($"  [DEBUG] 多页发票: 从最后一页提取金额");
                Console.WriteLine($"  [DEBUG] 最后一页金额值: {string.Join(", ", lastPageMoneyValues)}");
            }

            // 使用最后一页的金额值
            AssignAmounts(lastPageMoneyValues, invoice, debug);
        }
        else
        {
            // 单页发票：正常提取金额
            AssignAmounts(moneyValues, invoice, debug);
        }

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
        // 需要检查上下文，排除银行账号等
        match = Regex.Match(text, @"(?<!\d)(\d{20})(?!\d)");
        if (match.Success)
        {
            var before = text.Substring(Math.Max(0, match.Index - 20), Math.Min(20, match.Index));
            if (!before.Contains("银行") && !before.Contains("账号") && !before.Contains("账户") && !before.Contains("开户行"))
                return match.Groups[1].Value;
        }

        // 尝试匹配独立的12位数字（纸电票发票号码）
        // 需要检查上下文，排除银行账号等
        match = Regex.Match(text, @"(?<!\d)(\d{12})(?!\d)");
        if (match.Success)
        {
            var before = text.Substring(Math.Max(0, match.Index - 20), Math.Min(20, match.Index));
            if (!before.Contains("银行") && !before.Contains("账号") && !before.Contains("账户") && !before.Contains("开户行"))
                return match.Groups[1].Value;
        }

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
            // 排除独立的年份（如 "2025"、"2026"），但保留包含年份的金额（如 "2,025.00"、"2026.80"）
            if (val.Length <= 10 && val != "2025" && val != "2026")
                values.Add(val);
        }

        return values;
    }

    private static List<(string Name, string TaxId, int Position)> ExtractCompaniesAndTaxIds(string text, string invoiceNumber, CompanyLibrary? companyLib, bool debug)
    {
        var result = new List<(string Name, string TaxId, int Position)>();

        // ═══════════════════════════════════════════════════════════════
        // 提取名称：查找"名称："标签后面的文本
        // 唯一限制：不能全部是数字
        // 注意："名称"可能被拆分为"名 称"（中间有空格）
        // 注意："称"和"："之间可能有空格
        // 注意："名称："后面可能有：
        //   - 单个标签字符（如"购"、"销"等）
        //   - 数字（如"47290092019"）
        //   - 标签字符+数字或数字+标签字符的组合
        // ═══════════════════════════════════════════════════════════════
        var companies = new List<(string Name, int Position)>();
        // 跳过常见的单字符标签和数字
        var nameLabelPattern = @"名\s*称\s*[：:]\s*(?:[购买卖售方信息密备注销]\s+|\d+\s+[购买卖售方信息密备注销]\s+|[购买卖售方信息密备注销]\s+\d+\s+)*([^\s\d]{2,})";
        var nameLabelMatches = Regex.Matches(text, nameLabelPattern);
        foreach (Match m in nameLabelMatches)
        {
            var name = m.Groups[1].Value.Trim();
            // 唯一限制：不能全部是数字，且长度至少2个字符
            if (name.Length >= 2 && !Regex.IsMatch(name, @"^\d+$"))
            {
                companies.Add((name, m.Index));
                if (debug)
                    Console.WriteLine($"  [DEBUG] 识别到名称: {name}@{m.Index}");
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
                // 检查上下文，排除银行账号等
                var before = text.Substring(Math.Max(0, m.Index - 20), Math.Min(20, m.Index));
                bool isBankAccount = before.Contains("银行") || before.Contains("账号") || 
                                     before.Contains("账户") || before.Contains("开户行");
                if (isBankAccount)
                    continue;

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
                // 检查是否已经被企业税号匹配过（避免重复）
                bool alreadyAdded = taxIds.Any(t => t.Id == id);
                if (alreadyAdded)
                    continue;

                // 检查上下文，排除银行账号等
                var before = text.Substring(Math.Max(0, m.Index - 20), Math.Min(20, m.Index));
                bool isBankAccount = before.Contains("银行") || before.Contains("账号") || 
                                     before.Contains("账户") || before.Contains("开户行");
                if (isBankAccount)
                    continue;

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
                if (!before.Contains("银行") && !before.Contains("账号") && !before.Contains("账户") && !before.Contains("开户行"))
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

        // ═══════════════════════════════════════════════════════════════
        // 使用公司库进行验证和比对（不替代提取的数据）
        // ═══════════════════════════════════════════════════════════════
        // 原则：
        // 1. 输出显示从PDF提取的原始数据
        // 2. 数据库只用于验证和比对
        // 3. 如果提取的税号与数据库中的公司名匹配，可以帮助配对
        // 4. 不要用数据库的值替代提取的值
        // ═══════════════════════════════════════════════════════════════
        if (companyLib != null && companyLib.Count > 0)
        {
            for (int i = 0; i < result.Count; i++)
            {
                var item = result[i];
                
                // 情况1: 有税号但没有公司名
                // 从数据库查找公司名，用于验证税号是否有效
                if (string.IsNullOrEmpty(item.Name) && !string.IsNullOrEmpty(item.TaxId))
                {
                    var company = companyLib.FindByTaxId(item.TaxId);
                    if (company != null)
                    {
                        // 只用于调试输出，不替代提取的值
                        if (debug)
                            Console.WriteLine($"  [DEBUG] 数据库验证: 税号 {item.TaxId} 对应公司 {company.Name}");
                    }
                }
                
                // 情况2: 有公司名但没有税号
                // 从数据库查找税号，用于验证公司名是否有效
                if (!string.IsNullOrEmpty(item.Name) && string.IsNullOrEmpty(item.TaxId))
                {
                    var company = companyLib.FindByName(item.Name);
                    if (company != null)
                    {
                        // 只用于调试输出，不替代提取的值
                        if (debug)
                            Console.WriteLine($"  [DEBUG] 数据库验证: 公司 {item.Name} 对应税号 {company.TaxId}");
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
        // 过滤掉没有名称的条目
        // 唯一限制：不能全部是数字
        var validCompanies = companies.Where(c =>
            !string.IsNullOrEmpty(c.Name) &&
            c.Name.Length >= 2 &&
            !Regex.IsMatch(c.Name, @"^\d+$")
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

        // ═══════════════════════════════════════════════════════════════
        // 根据发票类型，使用不同的购买方/销售方分类策略
        // ═══════════════════════════════════════════════════════════════
        // 数电票（双列布局）：左列=购买方信息，右列=销售方信息
        //   → 用税号位置法（左列税号先读到 = 购买方）
        //   → 关键特征: 无"密码区"字样
        //
        // 纸电票（双列布局）：左列=购买方/销售方信息，右列=密码区/备注
        //   → 用文本顺序法（购买方在上方先出现，销售方在下方后出现）
        //   → 关键特征: 有"密码区"字样
        // ═══════════════════════════════════════════════════════════════
        List<(string Name, string TaxId, int Position)> buyerCompanies;
        List<(string Name, string TaxId, int Position)> sellerCompanies;

        switch (invoiceType)
        {
            case InvoiceType.DigitalInvoice:
                // 数电票：两列布局，使用税号位置法
                (buyerCompanies, sellerCompanies) = ClassifyDigitalInvoiceParties(validCompanies, companies, debug);
                break;
            case InvoiceType.PaperInvoice:
                // 纸电票：单列布局，使用文本顺序法
                (buyerCompanies, sellerCompanies) = ClassifyPaperInvoiceParties(validCompanies, text, debug);
                break;
            default:
                // 未知类型：尝试数电票方法，失败则回退到纸电票方法
                (buyerCompanies, sellerCompanies) = ClassifyDigitalInvoiceParties(validCompanies, companies, debug);
                if (buyerCompanies.Count == 0 || sellerCompanies.Count == 0)
                    (buyerCompanies, sellerCompanies) = ClassifyPaperInvoiceParties(validCompanies, text, debug);
                break;
        }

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

        // ═══════════════════════════════════════════════════════════════
        // 使用公司库进行验证（不替代提取的数据）
        // ═══════════════════════════════════════════════════════════════
        // 原则：
        // 1. 输出显示从PDF提取的原始数据
        // 2. 数据库只用于验证税号和公司名的对应关系
        // 3. 如果税号缺失或与数据库不符，添加警告信息
        // ═══════════════════════════════════════════════════════════════
        if (companyLib != null && companyLib.Count > 0)
        {
            // 验证购买方
            if (!string.IsNullOrEmpty(invoice.BuyerName))
            {
                if (string.IsNullOrEmpty(invoice.BuyerTaxID))
                {
                    // 公司名存在但税号缺失
                    var company = companyLib.FindByName(invoice.BuyerName);
                    if (company != null)
                    {
                        invoice.Warnings.Add($"购买方税号缺失（数据库中该公司的税号为: {company.TaxId}）");
                        if (debug)
                            Console.WriteLine($"  [DEBUG] 警告: 购买方 {invoice.BuyerName} 税号缺失，数据库税号: {company.TaxId}");
                    }
                    else
                    {
                        invoice.Warnings.Add("购买方税号缺失");
                        if (debug)
                            Console.WriteLine($"  [DEBUG] 警告: 购买方 {invoice.BuyerName} 税号缺失");
                    }
                }
                else
                {
                    // 税号存在，验证是否与数据库匹配
                    var company = companyLib.FindByTaxId(invoice.BuyerTaxID);
                    if (company != null)
                    {
                        // 税号在数据库中，检查公司名是否匹配
                        if (company.Name != invoice.BuyerName)
                        {
                            invoice.Warnings.Add($"购买方税号与公司名不符（税号 {invoice.BuyerTaxID} 对应: {company.Name}，提取: {invoice.BuyerName}）");
                            if (debug)
                                Console.WriteLine($"  [DEBUG] 警告: 购买方税号 {invoice.BuyerTaxID} 对应 {company.Name}，但提取到 {invoice.BuyerName}");
                        }
                        else
                        {
                            if (debug)
                                Console.WriteLine($"  [DEBUG] 数据库验证购买方通过: {invoice.BuyerName} -> {invoice.BuyerTaxID}");
                        }
                    }
                    else
                    {
                        // 税号不在数据库中
                        if (debug)
                            Console.WriteLine($"  [DEBUG] 购买方税号 {invoice.BuyerTaxID} 不在数据库中");
                    }
                }
            }

            // 验证销售方
            if (!string.IsNullOrEmpty(invoice.SellerName))
            {
                if (string.IsNullOrEmpty(invoice.SellerTaxID))
                {
                    // 公司名存在但税号缺失
                    var company = companyLib.FindByName(invoice.SellerName);
                    if (company != null)
                    {
                        invoice.Warnings.Add($"销售方税号缺失（数据库中该公司的税号为: {company.TaxId}）");
                        if (debug)
                            Console.WriteLine($"  [DEBUG] 警告: 销售方 {invoice.SellerName} 税号缺失，数据库税号: {company.TaxId}");
                    }
                    else
                    {
                        invoice.Warnings.Add("销售方税号缺失");
                        if (debug)
                            Console.WriteLine($"  [DEBUG] 警告: 销售方 {invoice.SellerName} 税号缺失");
                    }
                }
                else
                {
                    // 税号存在，验证是否与数据库匹配
                    var company = companyLib.FindByTaxId(invoice.SellerTaxID);
                    if (company != null)
                    {
                        // 税号在数据库中，检查公司名是否匹配
                        if (company.Name != invoice.SellerName)
                        {
                            invoice.Warnings.Add($"销售方税号与公司名不符（税号 {invoice.SellerTaxID} 对应: {company.Name}，提取: {invoice.SellerName}）");
                            if (debug)
                                Console.WriteLine($"  [DEBUG] 警告: 销售方税号 {invoice.SellerTaxID} 对应 {company.Name}，但提取到 {invoice.SellerName}");
                        }
                        else
                        {
                            if (debug)
                                Console.WriteLine($"  [DEBUG] 数据库验证销售方通过: {invoice.SellerName} -> {invoice.SellerTaxID}");
                        }
                    }
                    else
                    {
                        // 税号不在数据库中
                        if (debug)
                            Console.WriteLine($"  [DEBUG] 销售方税号 {invoice.SellerTaxID} 不在数据库中");
                    }
                }
            }
        }
    }

    /// <summary>
    /// 数电票购买方/销售方分类（两列布局专用）
    /// 
    /// ╔═══════════════════════════════════════════════════════════════╗
    /// ║  数电票布局特征                                              ║
    /// ╠═══════════════════════════════════════════════════════════════╣
    /// ║  标题: "电子发票（普通发票）" 或 "电子发票（增值税专用发票）"  ║
    /// ║  购买方信息 | 销售方信息                                      ║
    /// ║  ───────────┼────────────                                    ║
    /// ║  名称：     | 名称：        ← 左列=购买方，右列=销售方       ║
    /// ║  XXX公司    | YYY公司                                          ║
    /// ║  税号：     | 税号：                                            ║
    /// ║  123...     | 456...                                            ║
    /// ╚═══════════════════════════════════════════════════════════════╝
    /// 
    /// PdfPig 从左到右读取文本，导致购买方税号（左列）在文本中出现在销售方税号（右列）之前。
    /// 因此不能用公司名称的文本位置来判断，而应该用税号的文本位置来判断：
    /// - 第一个税号 = 购买方税号（左列先读到）
    /// - 第二个税号 = 销售方税号
    /// </summary>
    private static (List<(string Name, string TaxId, int Position)> Buyers, List<(string Name, string TaxId, int Position)> Sellers)
        ClassifyDigitalInvoiceParties(List<(string Name, string TaxId, int Position)> companies, List<(string Name, string TaxId, int Position)>? allCompanies, bool debug)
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
                if (companies.Count >= 2)
                {
                    buyers.Add(companies[0]);
                    sellers.Add(companies[1]);
                }
                else if (companies.Count == 1)
                {
                    buyers.Add(companies[0]);
                }
            }
        }
        else
        {
            // 数据不足，按顺序分配
            if (companies.Count >= 2)
            {
                buyers.Add(companies[0]);
                sellers.Add(companies[1]);
            }
            else if (companies.Count == 1)
            {
                buyers.Add(companies[0]);
            }
        }

        return (buyers, sellers);
    }

    /// <summary>
    /// 纸电票购买方/销售方分类（双列布局专用）
    /// 
    /// ╔═══════════════════════════════════════════════════════════════╗
    /// ║  纸电票布局特征（也是双列布局！）                            ║
    /// ╠═══════════════════════════════════════════════════════════════╣
    /// ║  标题: "增值税电子普通发票" 或 "增值税电子专用发票"           ║
    /// ║  关键特征: 包含"密码区"字样                                  ║
    /// ║                                                              ║
    /// ║  购买方信息  | 密码区                                        ║
    /// ║  ───────────┼────────────                                    ║
    /// ║  名称：     | 密码区内容                                     ║
    /// ║  XXX公司    | ...                                             ║
    /// ║  税号：     |                                                 ║
    /// ║  123...     |                                                 ║
    /// ║  地址：     |                                                 ║
    /// ║  开户行：   |                                                 ║
    /// ║  ─────────────────────────────────────────────               ║
    /// ║  （发票明细表格）                                            ║
    /// ║  ─────────────────────────────────────────────               ║
    /// ║  销售方信息  | 备注                                          ║
    /// ║  ───────────┼────────────                                    ║
    /// ║  名称：     | 备注内容                                       ║
    /// ║  YYY公司    |                                                 ║
    /// ║  税号：     |                                                 ║
    /// ║  456...     |                                                 ║
    /// ║  地址：     |                                                 ║
    /// ║  开户行：   |                                                 ║
    /// ╚═══════════════════════════════════════════════════════════════╝
    /// 
    /// 纸电票是双列布局：左列=购买方/销售方信息，右列=密码区/备注。
    /// 购买方在上方，销售方在下方（垂直方向）。
    /// 文本顺序正确，购买方先出现，销售方后出现。
    /// </summary>
    private static (List<(string Name, string TaxId, int Position)> Buyers, List<(string Name, string TaxId, int Position)> Sellers)
        ClassifyPaperInvoiceParties(List<(string Name, string TaxId, int Position)> companies, string? text, bool debug)
    {
        var buyers = new List<(string Name, string TaxId, int Position)>();
        var sellers = new List<(string Name, string TaxId, int Position)>();

        if (companies.Count == 0)
            return (buyers, sellers);

        // 纸电票：购买方在上方，销售方在下方
        // 文本顺序正确，购买方先出现（位置值小），销售方后出现（位置值大）
        // 按位置排序，第一个是购买方，第二个是销售方
        var sorted = companies.OrderBy(c => c.Position).ToList();

        if (sorted.Count >= 2)
        {
            buyers.Add(sorted[0]);
            sellers.Add(sorted[1]);
        }
        else if (sorted.Count == 1)
        {
            // 只有一个公司，尝试通过标签位置判断
            if (!string.IsNullOrWhiteSpace(text))
            {
                int buyerPos = text.IndexOf("购买方", StringComparison.Ordinal);
                int sellerPos = text.IndexOf("销售方", StringComparison.Ordinal);

                if (buyerPos >= 0 && sellerPos >= 0)
                {
                    if (sorted[0].Position > buyerPos && sorted[0].Position < sellerPos)
                        buyers.Add(sorted[0]);
                    else if (sorted[0].Position > sellerPos)
                        sellers.Add(sorted[0]);
                    else
                        buyers.Add(sorted[0]);
                }
                else
                {
                    buyers.Add(sorted[0]);
                }
            }
            else
            {
                buyers.Add(sorted[0]);
            }
        }

        if (debug)
        {
            if (buyers.Count > 0)
                Console.WriteLine($"  [DEBUG] 纸电票购买方: {buyers[0].Name}@{buyers[0].Position}");
            if (sellers.Count > 0)
                Console.WriteLine($"  [DEBUG] 纸电票销售方: {sellers[0].Name}@{sellers[0].Position}");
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

            // 从列表中移除价税合计（只移除第一个匹配项，避免误删相同值的金额或税额）
            var remaining = new List<string>(moneyValues);
            var idx = remaining.IndexOf(total);
            if (idx >= 0)
                remaining.RemoveAt(idx);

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
                var afterRateNumbers = Regex.Matches(afterRate, @"(\d+(?:\.\d{1,2})?)");
                string amount = "";
                string taxAmount = "";

                // 税率之前的数字
                var beforeNumbers = Regex.Matches(beforeRate, @"(\d+(?:\.\d{1,2})?)");

                if (beforeNumbers.Count >= 1)
                {
                    var lastNum = beforeNumbers[beforeNumbers.Count - 1].Value;
                    amount = lastNum;
                }

                // 税率之后的数字是税额
                if (string.IsNullOrEmpty(taxAmount) && afterRateNumbers.Count >= 1)
                {
                    taxAmount = afterRateNumbers[0].Value;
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
