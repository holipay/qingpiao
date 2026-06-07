using System.IO.Compression;
using System.Text;
using System.Xml;
using QingPiao.Utils;

namespace QingPiao.Parsers;

public static class OfdInvoiceParser
{
    public static List<ParseResult> ParseAll(string filePath, CompanyLibrary? companyLib = null, bool debug = false)
    {
        var results = new List<ParseResult>();

        try
        {
            using var archive = ZipFile.OpenRead(filePath);

            // 1. 优先查找 original_invoice.xml（纸电票）
            var originalInvoice = archive.GetEntry("Doc_0/Attachs/original_invoice.xml");
            if (originalInvoice != null)
            {
                var xml = ReadEntryText(originalInvoice);
                var invoice = ParseOriginalInvoice(xml, filePath, companyLib, debug);
                if (!string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
                {
                    results.Add(ParseResult.Succeed(invoice));
                    return results;
                }
            }

            // 2. 查找 Tag.xml 或 CustomTag.xml（数电票）
            var tagEntry = archive.GetEntry("Doc_0/Tags/Tag.xml")
                ?? archive.GetEntry("Doc_0/Tags/CustomTag.xml");
            if (tagEntry != null)
            {
                var tagXml = ReadEntryText(tagEntry);

                // 加载 Content.xml 用于解析 ObjectRef
                var contentEntry = archive.GetEntry("Doc_0/Pages/Page_0/Content.xml");
                Dictionary<string, string> textObjects = new();
                if (contentEntry != null)
                {
                    var contentXml = ReadEntryText(contentEntry);
                    textObjects = ParseTextObjects(contentXml);
                }

                var invoice = ParseTagInvoice(tagXml, textObjects, filePath, companyLib, debug);
                if (!string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
                {
                    results.Add(ParseResult.Succeed(invoice));
                    return results;
                }
            }

            // 3. 降级：使用文字提取
            results.Add(ParseResult.NeedManual(filePath, "OFD文件未找到发票数据"));
        }
        catch (Exception ex)
        {
            results.Add(ParseResult.NeedManual(filePath, $"OFD解析失败: {ex.Message}"));
        }

        return results;
    }

    private static string ReadEntryText(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// 解析 original_invoice.xml（纸电票格式）
    /// </summary>
    private static Invoice ParseOriginalInvoice(string xml, string filePath, CompanyLibrary? companyLib, bool debug)
    {
        var invoice = new Invoice { FileName = Path.GetFileName(filePath) };

        var doc = new XmlDocument();
        doc.LoadXml(xml);

        // 定义命名空间
        var nsmgr = new XmlNamespaceManager(doc.NameTable);
        nsmgr.AddNamespace("fp", "http://www.edrm.org.cn/schema/e-invoice/2019");

        // 发票代码和号码
        invoice.InvoiceNumber = GetNodeText(doc, "//fp:InvoiceCode", nsmgr) ?? "";
        var invoiceNo = GetNodeText(doc, "//fp:InvoiceNo", nsmgr);
        if (!string.IsNullOrEmpty(invoiceNo) && !string.IsNullOrEmpty(invoice.InvoiceNumber))
            invoice.InvoiceNumber = invoice.InvoiceNumber; // 使用发票代码

        // 开票日期
        invoice.IssueDate = GetNodeText(doc, "//fp:IssueDate", nsmgr) ?? "";

        // 购买方
        invoice.BuyerName = GetNodeText(doc, "//fp:Buyer/fp:BuyerName", nsmgr) ?? "";
        invoice.BuyerTaxID = GetNodeText(doc, "//fp:Buyer/fp:BuyerTaxID", nsmgr) ?? "";

        // 销售方
        invoice.SellerName = GetNodeText(doc, "//fp:Seller/fp:SellerName", nsmgr) ?? "";
        invoice.SellerTaxID = GetNodeText(doc, "//fp:Seller/fp:SellerTaxID", nsmgr) ?? "";

        // 金额
        invoice.Total = GetNodeText(doc, "//fp:TaxInclusiveTotalAmount", nsmgr) ?? "";
        invoice.Amount = GetNodeText(doc, "//fp:TaxExclusiveTotalAmount", nsmgr) ?? "";
        invoice.TaxAmount = GetNodeText(doc, "//fp:TaxTotalAmount", nsmgr) ?? "";

        // 明细
        var goodsNodes = doc.SelectNodes("//fp:GoodsInfos/fp:GoodsInfo", nsmgr);
        if (goodsNodes != null)
        {
            foreach (XmlNode goodsNode in goodsNodes)
            {
                var item = new InvoiceItem
                {
                    InvoiceNumber = invoice.InvoiceNumber ?? "",
                    ItemName = GetNodeText(goodsNode, "fp:Item", nsmgr) ?? "",
                    Specification = GetNodeText(goodsNode, "fp:Specification", nsmgr) ?? "",
                    Unit = GetNodeText(goodsNode, "fp:MeaUnits", nsmgr) ?? "",
                    Quantity = GetNodeText(goodsNode, "fp:Quantity", nsmgr) ?? "",
                    UnitPrice = GetNodeText(goodsNode, "fp:Price", nsmgr) ?? "",
                    Amount = GetNodeText(goodsNode, "fp:Amount", nsmgr) ?? "",
                    TaxRate = GetNodeText(goodsNode, "fp:TaxScheme", nsmgr) ?? "",
                    TaxAmount = GetNodeText(goodsNode, "fp:TaxAmount", nsmgr) ?? ""
                };
                invoice.Items.Add(item);
            }
        }

        if (debug)
        {
            Console.WriteLine($"  [DEBUG] OFD XML解析(纸电票):");
            Console.WriteLine($"    发票号码: {invoice.InvoiceNumber}");
            Console.WriteLine($"    购买方: {invoice.BuyerName} ({invoice.BuyerTaxID})");
            Console.WriteLine($"    销售方: {invoice.SellerName} ({invoice.SellerTaxID})");
            Console.WriteLine($"    明细: {invoice.Items.Count} 项");
        }

        return invoice;
    }

    /// <summary>
    /// 解析 Tag.xml（数电票格式）
    /// </summary>
    private static Invoice ParseTagInvoice(string tagXml, Dictionary<string, string> textObjects, string filePath, CompanyLibrary? companyLib, bool debug)
    {
        var invoice = new Invoice { FileName = Path.GetFileName(filePath) };

        var doc = new XmlDocument();
        doc.LoadXml(tagXml);

        var nsmgr = CreateNsManager(doc);

        // 发票号码
        invoice.InvoiceNumber = GetObjectData(doc, "//Header/EIid/ofd:ObjectData", textObjects, nsmgr);

        // 购买方信息
        invoice.BuyerName = GetObjectRef(doc, "//BuyerInformation/BuyerName", textObjects, nsmgr);
        invoice.BuyerTaxID = GetObjectRef(doc, "//BuyerInformation/BuyerIdNum", textObjects, nsmgr);

        // 销售方信息
        invoice.SellerName = GetObjectRef(doc, "//SellerInformation/SellerName", textObjects, nsmgr);
        invoice.SellerTaxID = GetObjectRef(doc, "//SellerInformation/SellerIdNum", textObjects, nsmgr);

        // 开票日期
        invoice.IssueDate = GetObjectRef(doc, "//TaxSupervisionInfo/IssueTime", textObjects, nsmgr);

        // 金额
        invoice.Total = GetObjectRef(doc, "//BasicInformation/TotalTax-includedAmount", textObjects, nsmgr);
        invoice.Amount = GetObjectRef(doc, "//BasicInformation/TotalAmWithoutTax", textObjects, nsmgr);
        invoice.TaxAmount = GetObjectRef(doc, "//BasicInformation/TotalTaxAm", textObjects, nsmgr);

        // 明细
        var itemNames = GetObjectRefList(doc, "//IssuItemInformation/ItemName", textObjects, nsmgr);
        var itemAmounts = GetObjectRefList(doc, "//IssuItemInformation/Amount", textObjects, nsmgr);
        var itemTaxRates = GetObjectRefList(doc, "//IssuItemInformation/TaxRate", textObjects, nsmgr);
        var itemTaxAmounts = GetObjectRefList(doc, "//IssuItemInformation/ComTaxAm", textObjects, nsmgr);

        int itemCount = Math.Max(itemNames.Count, itemAmounts.Count);
        for (int i = 0; i < itemCount; i++)
        {
            var item = new InvoiceItem
            {
                InvoiceNumber = invoice.InvoiceNumber,
                ItemName = i < itemNames.Count ? itemNames[i] : "",
                Amount = i < itemAmounts.Count ? itemAmounts[i] : "",
                TaxRate = i < itemTaxRates.Count ? itemTaxRates[i] : "",
                TaxAmount = i < itemTaxAmounts.Count ? itemTaxAmounts[i] : ""
            };
            invoice.Items.Add(item);
        }

        if (debug)
        {
            Console.WriteLine($"  [DEBUG] OFD XML解析(数电票):");
            Console.WriteLine($"    发票号码: {invoice.InvoiceNumber}");
            Console.WriteLine($"    购买方: {invoice.BuyerName} ({invoice.BuyerTaxID})");
            Console.WriteLine($"    销售方: {invoice.SellerName} ({invoice.SellerTaxID})");
            Console.WriteLine($"    明细: {invoice.Items.Count} 项");
        }

        return invoice;
    }

    /// <summary>
    /// 解析 Content.xml 中的 TextObject，返回 ID -> 文字 的映射
    /// </summary>
    private static Dictionary<string, string> ParseTextObjects(string contentXml)
    {
        var result = new Dictionary<string, string>();

        var doc = new XmlDocument();
        doc.LoadXml(contentXml);

        var textObjects = doc.SelectNodes("//ofd:TextObject", CreateNsManager(doc))
            ?? doc.SelectNodes("//TextObject");

        if (textObjects != null)
        {
            foreach (XmlNode obj in textObjects)
            {
                var id = obj.Attributes?["ID"]?.Value;
                if (string.IsNullOrEmpty(id)) continue;

                var textCodes = obj.SelectNodes(".//ofd:TextCode", CreateNsManager(doc))
                    ?? obj.SelectNodes(".//TextCode");

                if (textCodes != null)
                {
                    var sb = new StringBuilder();
                    foreach (XmlNode tc in textCodes)
                    {
                        sb.Append(tc.InnerText);
                    }
                    if (sb.Length > 0)
                        result[id] = sb.ToString();
                }
            }
        }

        return result;
    }

    private static XmlNamespaceManager CreateNsManager(XmlDocument doc)
    {
        var nsmgr = new XmlNamespaceManager(doc.NameTable);
        nsmgr.AddNamespace("ofd", "http://www.ofdspec.org/2016");
        return nsmgr;
    }

    private static string? GetNodeText(XmlNode node, string xpath, XmlNamespaceManager? nsmgr = null)
    {
        var selectedNode = nsmgr != null ? node.SelectSingleNode(xpath, nsmgr) : node.SelectSingleNode(xpath);
        return selectedNode?.InnerText?.Trim();
    }

    private static string GetObjectData(XmlDocument doc, string xpath, Dictionary<string, string> textObjects, XmlNamespaceManager? nsmgr = null)
    {
        var node = nsmgr != null ? doc.SelectSingleNode(xpath, nsmgr) : doc.SelectSingleNode(xpath);
        return node?.InnerText?.Trim() ?? "";
    }

    private static string GetObjectRef(XmlDocument doc, string xpath, Dictionary<string, string> textObjects, XmlNamespaceManager? nsmgr = null)
    {
        var nodes = nsmgr != null ? doc.SelectNodes(xpath, nsmgr) : doc.SelectNodes(xpath);
        if (nodes == null || nodes.Count == 0) return "";

        // 优先使用 ObjectData
        foreach (XmlNode node in nodes)
        {
            var dataNode = nsmgr != null ? node.SelectSingleNode("ofd:ObjectData", nsmgr) : node.SelectSingleNode("ofd:ObjectData");
            if (dataNode != null)
                return dataNode.InnerText.Trim();
        }

        // 使用 ObjectRef
        foreach (XmlNode node in nodes)
        {
            var refNode = nsmgr != null ? node.SelectSingleNode("ofd:ObjectRef", nsmgr) : node.SelectSingleNode("ofd:ObjectRef");
            if (refNode != null)
            {
                var refId = refNode.InnerText.Trim();
                if (textObjects.TryGetValue(refId, out var text))
                    return text;
            }
        }

        return "";
    }

    private static List<string> GetObjectRefList(XmlDocument doc, string xpath, Dictionary<string, string> textObjects, XmlNamespaceManager? nsmgr = null)
    {
        var result = new List<string>();
        var nodes = nsmgr != null ? doc.SelectNodes(xpath, nsmgr) : doc.SelectNodes(xpath);
        if (nodes == null) return result;

        foreach (XmlNode node in nodes)
        {
            // 优先使用 ObjectData
            var dataNode = nsmgr != null ? node.SelectSingleNode("ofd:ObjectData", nsmgr) : node.SelectSingleNode("ofd:ObjectData");
            if (dataNode != null)
            {
                result.Add(dataNode.InnerText.Trim());
                continue;
            }

            // 使用 ObjectRef
            var refNode = nsmgr != null ? node.SelectSingleNode("ofd:ObjectRef", nsmgr) : node.SelectSingleNode("ofd:ObjectRef");
            if (refNode != null)
            {
                var refId = refNode.InnerText.Trim();
                if (textObjects.TryGetValue(refId, out var text))
                    result.Add(text);
                else
                    result.Add("");
            }
        }

        return result;
    }
}
