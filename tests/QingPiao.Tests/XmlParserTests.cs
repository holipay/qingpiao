using QingPiao.Parsers;
using Xunit;

namespace QingPiao.Tests;

public class XmlParserTests
{
    [Fact]
    public void Parse_ValidXml_ReturnsSuccess()
    {
        var xmlContent = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Invoice>
  <InvoiceInfo>
    <InvoiceNumber>23326471</InvoiceNumber>
    <IssueDate>2024-01-15</IssueDate>
    <TotalAmount>1234.56</TotalAmount>
    <TotalTax>74.07</TotalTax>
    <TotalInTax>1308.63</TotalInTax>
  </InvoiceInfo>
  <BuyerInfo>
    <Name>YY信息技术有限公司</Name>
    <TaxID>91110000XX</TaxID>
  </BuyerInfo>
  <SellerInfo>
    <Name>XX科技有限公司</Name>
    <TaxID>91310000XX</TaxID>
  </SellerInfo>
</Invoice>";

        var tempFile = Path.GetTempFileName() + ".xml";
        File.WriteAllText(tempFile, xmlContent);

        try
        {
            var result = XmlInvoiceParser.Parse(tempFile);

            Assert.True(result.Success);
            Assert.NotNull(result.Invoice);
            Assert.Equal("23326471", result.Invoice.InvoiceNumber);
            Assert.Equal("2024-01-15", result.Invoice.IssueDate);
            Assert.Equal("YY信息技术有限公司", result.Invoice.BuyerName);
            Assert.Equal("91110000XX", result.Invoice.BuyerTaxID);
            Assert.Equal("XX科技有限公司", result.Invoice.SellerName);
            Assert.Equal("91310000XX", result.Invoice.SellerTaxID);
            Assert.Equal("1234.56", result.Invoice.Amount);
            Assert.Equal("74.07", result.Invoice.TaxAmount);
            Assert.Equal("1308.63", result.Invoice.Total);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void Parse_MissingInvoiceNumber_ReturnsNeedManual()
    {
        var xmlContent = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Invoice>
  <InvoiceInfo>
    <IssueDate>2024-01-15</IssueDate>
  </InvoiceInfo>
</Invoice>";

        var tempFile = Path.GetTempFileName() + ".xml";
        File.WriteAllText(tempFile, xmlContent);

        try
        {
            var result = XmlInvoiceParser.Parse(tempFile);

            Assert.False(result.Success);
            Assert.Contains("发票号码", result.Reason);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void Parse_MalformedXml_ReturnsNeedManual()
    {
        var xmlContent = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Invoice>
  <InvoiceInfo>
    <InvoiceNumber>23326471</InvoiceNumber>
  </InvoiceInfo>";

        var tempFile = Path.GetTempFileName() + ".xml";
        File.WriteAllText(tempFile, xmlContent);

        try
        {
            var result = XmlInvoiceParser.Parse(tempFile);

            Assert.False(result.Success);
            Assert.Contains("XML 格式错误", result.Reason);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }
}
