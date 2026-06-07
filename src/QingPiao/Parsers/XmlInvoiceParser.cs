using System.Xml.Linq;

namespace QingPiao.Parsers;

public static class XmlInvoiceParser
{
    public static ParseResult Parse(string filePath)
    {
        try
        {
            var doc = XDocument.Load(filePath);
            var root = doc.Root;

            if (root == null)
                return ParseResult.NeedManual(filePath, "XML 文件为空或格式错误");

            var invoice = new Invoice
            {
                FileName = Path.GetFileName(filePath)
            };

            // 数电票格式 (EInvoice)
            var header = root.Element("Header");
            var data = root.Element("EInvoiceData");

            if (header != null && data != null)
            {
                invoice.InvoiceNumber = GetElementValue(header, "EIid") ?? "";
                invoice.IssueDate = ParseDate(GetElementValue(data, "BasicInformation", "RequestTime"));

                var buyerInfo = data.Element("BuyerInformation");
                if (buyerInfo != null)
                {
                    invoice.BuyerName = GetElementValue(buyerInfo, "BuyerName") ?? "";
                    invoice.BuyerTaxID = GetElementValue(buyerInfo, "BuyerIdNum") ?? "";
                }

                var sellerInfo = data.Element("SellerInformation");
                if (sellerInfo != null)
                {
                    invoice.SellerName = GetElementValue(sellerInfo, "SellerName") ?? "";
                    invoice.SellerTaxID = GetElementValue(sellerInfo, "SellerIdNum") ?? "";
                }

                var basicInfo = data.Element("BasicInformation");
                if (basicInfo != null)
                {
                    invoice.Amount = GetElementValue(basicInfo, "TotalAmWithoutTax") ?? "0";
                    invoice.TaxAmount = GetElementValue(basicInfo, "TotalTaxAm") ?? "0";
                    invoice.Total = GetElementValue(basicInfo, "TotalTax-includedAmount") ?? "0";
                }

                if (!string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
                    return ParseResult.Succeed(invoice);
            }

            // 传统格式
            invoice.InvoiceNumber = GetElementValue(root, "InvoiceInfo", "InvoiceNumber") ?? "";
            invoice.IssueDate = GetElementValue(root, "InvoiceInfo", "IssueDate") ?? "";
            invoice.BuyerName = GetElementValue(root, "BuyerInfo", "Name") ?? "";
            invoice.BuyerTaxID = GetElementValue(root, "BuyerInfo", "TaxID") ?? "";
            invoice.SellerName = GetElementValue(root, "SellerInfo", "Name") ?? "";
            invoice.SellerTaxID = GetElementValue(root, "SellerInfo", "TaxID") ?? "";
            invoice.Amount = GetElementValue(root, "InvoiceInfo", "TotalAmount") ?? "0";
            invoice.TaxAmount = GetElementValue(root, "InvoiceInfo", "TotalTax") ?? "0";
            invoice.Total = GetElementValue(root, "InvoiceInfo", "TotalInTax") ?? "0";

            if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
                return ParseResult.NeedManual(filePath, "未找到发票号码");

            return ParseResult.Succeed(invoice);
        }
        catch (Exception ex)
        {
            return ParseResult.NeedManual(filePath, $"XML 格式错误: {ex.Message}");
        }
    }

    private static string? GetElementValue(XElement root, string elementName)
    {
        var element = root.Element(elementName);
        return element?.Value?.Trim();
    }

    private static string? GetElementValue(XElement root, string parentName, string childName)
    {
        var parent = root.Element(parentName);
        if (parent == null)
            return null;

        var child = parent.Element(childName);
        return child?.Value?.Trim();
    }

    private static string ParseDate(string? dateStr)
    {
        if (string.IsNullOrWhiteSpace(dateStr))
            return "";

        // 2026-03-09 17:16:42 -> 2026年03月09日
        if (DateTime.TryParse(dateStr, out var date))
            return date.ToString("yyyy年MM月dd日");

        return dateStr;
    }
}
