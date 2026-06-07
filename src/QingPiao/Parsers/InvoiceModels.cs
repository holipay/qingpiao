namespace QingPiao.Parsers;

public record Invoice
{
    public string InvoiceNumber { get; set; } = "";
    public string IssueDate { get; set; } = "";
    public string BuyerName { get; set; } = "";
    public string BuyerTaxID { get; set; } = "";
    public string SellerName { get; set; } = "";
    public string SellerTaxID { get; set; } = "";
    public string Amount { get; set; } = "0";
    public string TaxAmount { get; set; } = "0";
    public string Total { get; set; } = "0";
    public string FileName { get; set; } = "";
    public bool IsDuplicate { get; set; } = false;
    public List<InvoiceItem> Items { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
}

public record InvoiceItem
{
    public string InvoiceNumber { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Specification { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Quantity { get; set; } = "";
    public string UnitPrice { get; set; } = "";
    public string Amount { get; set; } = "";
    public string TaxRate { get; set; } = "";
    public string TaxAmount { get; set; } = "";
}
