namespace QingPiao.Parsers;

public class ParseResult
{
    public bool Success { get; set; }
    public Invoice? Invoice { get; set; }
    public string? FileName { get; set; }
    public string? Reason { get; set; }

    public static ParseResult Succeed(Invoice invoice)
    {
        return new ParseResult
        {
            Success = true,
            Invoice = invoice,
            FileName = invoice.FileName
        };
    }

    public static ParseResult NeedManual(string filePath, string reason)
    {
        return new ParseResult
        {
            Success = false,
            FileName = filePath,
            Reason = reason
        };
    }
}
