using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using QingPiao.Parsers;

namespace QingPiao.Utils;

public class CompanyInfo
{
    public string Name { get; set; } = "";
    public string TaxId { get; set; } = "";
    public string Province { get; set; } = "";
    public string City { get; set; } = "";
    public string District { get; set; } = "";
}

public class RegionInfo
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Level { get; set; } = ""; // province, city, district
    public string ParentCode { get; set; } = "";
}

public class CompanyLibrary
{
    private readonly string _dbPath;
    private readonly string _connectionString;

    // 中国税号长度：15位（旧税号）或 18位（统一社会信用代码）
    private const int MinTaxIdLength = 15;
    private const int MaxTaxIdLength = 18;

    // 行政区划前缀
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

    // 企业名称结尾字符
    private static readonly HashSet<string> CompanySuffixes = new()
    {
        "公司", "店", "馆", "部", "行", "中心", "厂", "铺",
        "所", "院", "社", "处", "站", "场", "园", "室",
        "厅", "局", "委", "办", "队", "组", "团"
    };

    public CompanyLibrary(string dbPath)
    {
        _dbPath = dbPath;
        _connectionString = $"Data Source={dbPath}";
        InitializeDatabase();
    }

    private void InitializeDatabase()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        var command = connection.CreateCommand();
        command.CommandText = @"
            CREATE TABLE IF NOT EXISTS Companies (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL,
                TaxId TEXT NOT NULL UNIQUE,
                Province TEXT,
                City TEXT,
                District TEXT,
                CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP
            );
            
            CREATE INDEX IF NOT EXISTS IX_Companies_TaxId ON Companies(TaxId);
            CREATE INDEX IF NOT EXISTS IX_Companies_Name ON Companies(Name);
            CREATE INDEX IF NOT EXISTS IX_Companies_Province ON Companies(Province);

            CREATE TABLE IF NOT EXISTS Regions (
                Code TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                Level TEXT NOT NULL,
                ParentCode TEXT
            );
            
            CREATE INDEX IF NOT EXISTS IX_Regions_Name ON Regions(Name);
            CREATE INDEX IF NOT EXISTS IX_Regions_Level ON Regions(Level);
            CREATE INDEX IF NOT EXISTS IX_Regions_ParentCode ON Regions(ParentCode);

            CREATE TABLE IF NOT EXISTS Invoices (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                InvoiceNumber TEXT NOT NULL,
                IssueDate TEXT,
                BuyerName TEXT,
                BuyerTaxID TEXT,
                SellerName TEXT,
                SellerTaxID TEXT,
                Amount TEXT,
                TaxAmount TEXT,
                Total TEXT,
                FileName TEXT,
                ImportedAt TEXT DEFAULT (datetime('now', 'localtime')),
                UNIQUE(InvoiceNumber, BuyerTaxID, SellerTaxID)
            );

            CREATE TABLE IF NOT EXISTS InvoiceItems (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                InvoiceNumber TEXT NOT NULL,
                ItemName TEXT,
                Specification TEXT,
                Unit TEXT,
                Quantity TEXT,
                UnitPrice TEXT,
                Amount TEXT,
                TaxRate TEXT,
                TaxAmount TEXT,
                ImportedAt TEXT DEFAULT (datetime('now', 'localtime'))
            );
            CREATE INDEX IF NOT EXISTS idx_invoice_items_number ON InvoiceItems(InvoiceNumber);
        ";
        command.ExecuteNonQuery();
    }

    #region 公司库方法

    public int Count
    {
        get
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM Companies";
            return Convert.ToInt32(command.ExecuteScalar());
        }
    }

    public CompanyInfo? FindByTaxId(string taxId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = "SELECT Name, TaxId, Province, City, District FROM Companies WHERE TaxId = @taxId";
        command.Parameters.AddWithValue("@taxId", taxId);

        using var reader = command.ExecuteReader();
        if (reader.Read())
        {
            return new CompanyInfo
            {
                Name = reader.GetString(0),
                TaxId = reader.GetString(1),
                Province = reader.IsDBNull(2) ? "" : reader.GetString(2),
                City = reader.IsDBNull(3) ? "" : reader.GetString(3),
                District = reader.IsDBNull(4) ? "" : reader.GetString(4)
            };
        }
        return null;
    }

    public CompanyInfo? FindByName(string name)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = "SELECT Name, TaxId, Province, City, District FROM Companies WHERE Name = @name";
        command.Parameters.AddWithValue("@name", name);

        using var reader = command.ExecuteReader();
        if (reader.Read())
        {
            return new CompanyInfo
            {
                Name = reader.GetString(0),
                TaxId = reader.GetString(1),
                Province = reader.IsDBNull(2) ? "" : reader.GetString(2),
                City = reader.IsDBNull(3) ? "" : reader.GetString(3),
                District = reader.IsDBNull(4) ? "" : reader.GetString(4)
            };
        }
        return null;
    }

    public List<CompanyInfo> FindByPartialName(string partialName)
    {
        var results = new List<CompanyInfo>();
        if (string.IsNullOrWhiteSpace(partialName))
            return results;

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = "SELECT Name, TaxId, Province, City, District FROM Companies WHERE Name LIKE @name";
        command.Parameters.AddWithValue("@name", $"%{partialName}%");

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new CompanyInfo
            {
                Name = reader.GetString(0),
                TaxId = reader.GetString(1),
                Province = reader.IsDBNull(2) ? "" : reader.GetString(2),
                City = reader.IsDBNull(3) ? "" : reader.GetString(3),
                District = reader.IsDBNull(4) ? "" : reader.GetString(4)
            });
        }
        return results;
    }

    public bool AddCompany(string name, string taxId, bool debug = false)
    {
        if (string.IsNullOrWhiteSpace(name) || !IsValidTaxId(taxId))
            return false;

        // 自动修正连在一起的公司名
        name = FixCompanyName(name);

        // 提取行政区划
        var (province, city, district) = ExtractRegion(name);

        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT OR IGNORE INTO Companies (Name, TaxId, Province, City, District)
                VALUES (@name, @taxId, @province, @city, @district)
            ";
            command.Parameters.AddWithValue("@name", name);
            command.Parameters.AddWithValue("@taxId", taxId);
            command.Parameters.AddWithValue("@province", province);
            command.Parameters.AddWithValue("@city", city);
            command.Parameters.AddWithValue("@district", district);

            return command.ExecuteNonQuery() > 0;
        }
        catch (Exception ex)
        {
            if (debug)
                Console.WriteLine($"  [DEBUG] AddCompany 失败: {ex.Message}");
            return false;
        }
    }

    public void AutoLearn(string buyerName, string buyerTaxId, string sellerName, string sellerTaxId, bool debug = false)
    {
        bool buyerValid = !string.IsNullOrEmpty(buyerName) && IsValidTaxId(buyerTaxId);
        bool sellerValid = !string.IsNullOrEmpty(sellerName) && IsValidTaxId(sellerTaxId);

        if (!buyerValid || !sellerValid)
            return;

        AddCompany(buyerName, buyerTaxId, debug);
        AddCompany(sellerName, sellerTaxId, debug);
    }

    #endregion

    #region 发票方法

    public int InvoiceCount
    {
        get
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM Invoices";
            return Convert.ToInt32(command.ExecuteScalar());
        }
    }

    public int InvoiceItemCount
    {
        get
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM InvoiceItems";
            return Convert.ToInt32(command.ExecuteScalar());
        }
    }

    public bool InvoiceExists(string invoiceNumber, string buyerTaxId, string sellerTaxId)
    {
        if (string.IsNullOrWhiteSpace(invoiceNumber))
            return false;

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT COUNT(*) FROM Invoices 
            WHERE InvoiceNumber = @invoiceNumber 
            AND BuyerTaxID = @buyerTaxId 
            AND SellerTaxID = @sellerTaxId
        ";
        command.Parameters.AddWithValue("@invoiceNumber", invoiceNumber);
        command.Parameters.AddWithValue("@buyerTaxId", buyerTaxId ?? "");
        command.Parameters.AddWithValue("@sellerTaxId", sellerTaxId ?? "");

        return Convert.ToInt32(command.ExecuteScalar()) > 0;
    }

    public bool AddInvoice(Invoice invoice)
    {
        if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
            return false;

        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT OR IGNORE INTO Invoices 
                (InvoiceNumber, IssueDate, BuyerName, BuyerTaxID, SellerName, SellerTaxID, Amount, TaxAmount, Total, FileName)
                VALUES (@invoiceNumber, @issueDate, @buyerName, @buyerTaxId, @sellerName, @sellerTaxId, @amount, @taxAmount, @total, @fileName)
            ";
            command.Parameters.AddWithValue("@invoiceNumber", invoice.InvoiceNumber);
            command.Parameters.AddWithValue("@issueDate", invoice.IssueDate ?? "");
            command.Parameters.AddWithValue("@buyerName", invoice.BuyerName ?? "");
            command.Parameters.AddWithValue("@buyerTaxId", invoice.BuyerTaxID ?? "");
            command.Parameters.AddWithValue("@sellerName", invoice.SellerName ?? "");
            command.Parameters.AddWithValue("@sellerTaxId", invoice.SellerTaxID ?? "");
            command.Parameters.AddWithValue("@amount", invoice.Amount ?? "");
            command.Parameters.AddWithValue("@taxAmount", invoice.TaxAmount ?? "");
            command.Parameters.AddWithValue("@total", invoice.Total ?? "");
            command.Parameters.AddWithValue("@fileName", invoice.FileName ?? "");

            return command.ExecuteNonQuery() > 0;
        }
        catch
        {
            return false;
        }
    }

    public bool AddInvoiceItem(InvoiceItem item)
    {
        if (string.IsNullOrWhiteSpace(item.InvoiceNumber))
            return false;

        try
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            var command = connection.CreateCommand();
            command.CommandText = @"
                INSERT OR IGNORE INTO InvoiceItems 
                (InvoiceNumber, ItemName, Specification, Unit, Quantity, UnitPrice, Amount, TaxRate, TaxAmount)
                VALUES (@invoiceNumber, @itemName, @specification, @unit, @quantity, @unitPrice, @amount, @taxRate, @taxAmount)
            ";
            command.Parameters.AddWithValue("@invoiceNumber", item.InvoiceNumber);
            command.Parameters.AddWithValue("@itemName", item.ItemName ?? "");
            command.Parameters.AddWithValue("@specification", item.Specification ?? "");
            command.Parameters.AddWithValue("@unit", item.Unit ?? "");
            command.Parameters.AddWithValue("@quantity", item.Quantity ?? "");
            command.Parameters.AddWithValue("@unitPrice", item.UnitPrice ?? "");
            command.Parameters.AddWithValue("@amount", item.Amount ?? "");
            command.Parameters.AddWithValue("@taxRate", item.TaxRate ?? "");
            command.Parameters.AddWithValue("@taxAmount", item.TaxAmount ?? "");

            return command.ExecuteNonQuery() > 0;
        }
        catch
        {
            return false;
        }
    }

    public List<Invoice> GetAllInvoices(int limit = 100)
    {
        var invoices = new List<Invoice>();

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT InvoiceNumber, IssueDate, BuyerName, BuyerTaxID, SellerName, SellerTaxID, Amount, TaxAmount, Total, FileName
            FROM Invoices 
            ORDER BY ImportedAt DESC
            LIMIT @limit
        ";
        command.Parameters.AddWithValue("@limit", limit);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            invoices.Add(new Invoice
            {
                InvoiceNumber = reader.GetString(0),
                IssueDate = reader.GetString(1),
                BuyerName = reader.GetString(2),
                BuyerTaxID = reader.GetString(3),
                SellerName = reader.GetString(4),
                SellerTaxID = reader.GetString(5),
                Amount = reader.GetString(6),
                TaxAmount = reader.GetString(7),
                Total = reader.GetString(8),
                FileName = reader.GetString(9)
            });
        }

        return invoices;
    }

    public Invoice? GetInvoiceByNumber(string invoiceNumber)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT InvoiceNumber, IssueDate, BuyerName, BuyerTaxID, SellerName, SellerTaxID, Amount, TaxAmount, Total, FileName
            FROM Invoices 
            WHERE InvoiceNumber = @invoiceNumber
        ";
        command.Parameters.AddWithValue("@invoiceNumber", invoiceNumber);

        using var reader = command.ExecuteReader();
        if (reader.Read())
        {
            return new Invoice
            {
                InvoiceNumber = reader.GetString(0),
                IssueDate = reader.GetString(1),
                BuyerName = reader.GetString(2),
                BuyerTaxID = reader.GetString(3),
                SellerName = reader.GetString(4),
                SellerTaxID = reader.GetString(5),
                Amount = reader.GetString(6),
                TaxAmount = reader.GetString(7),
                Total = reader.GetString(8),
                FileName = reader.GetString(9)
            };
        }

        return null;
    }

    public List<InvoiceItem> GetInvoiceItems(string invoiceNumber)
    {
        var items = new List<InvoiceItem>();

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT InvoiceNumber, ItemName, Specification, Unit, Quantity, UnitPrice, Amount, TaxRate, TaxAmount
            FROM InvoiceItems 
            WHERE InvoiceNumber = @invoiceNumber
            ORDER BY Id
        ";
        command.Parameters.AddWithValue("@invoiceNumber", invoiceNumber);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            items.Add(new InvoiceItem
            {
                InvoiceNumber = reader.GetString(0),
                ItemName = reader.GetString(1),
                Specification = reader.GetString(2),
                Unit = reader.GetString(3),
                Quantity = reader.GetString(4),
                UnitPrice = reader.GetString(5),
                Amount = reader.GetString(6),
                TaxRate = reader.GetString(7),
                TaxAmount = reader.GetString(8)
            });
        }

        return items;
    }

    public bool DeleteInvoice(string invoiceNumber)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        // 先删除明细
        var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM InvoiceItems WHERE InvoiceNumber = @invoiceNumber";
        command.Parameters.AddWithValue("@invoiceNumber", invoiceNumber);
        command.ExecuteNonQuery();

        // 再删除发票
        command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Invoices WHERE InvoiceNumber = @invoiceNumber";
        command.Parameters.AddWithValue("@invoiceNumber", invoiceNumber);
        return command.ExecuteNonQuery() > 0;
    }

    public int ClearInvoices()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM InvoiceItems";
        command.ExecuteNonQuery();

        command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Invoices";
        return command.ExecuteNonQuery();
    }

    #endregion

    #region 行政区划方法

    public void LoadDefaultRegionData()
    {
        if (GetRegionCount() > 0)
            return;

        var regions = GetDefaultRegions();
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        foreach (var region in regions)
        {
            var command = connection.CreateCommand();
            command.CommandText = "INSERT OR IGNORE INTO Regions (Code, Name, Level, ParentCode) VALUES (@code, @name, @level, @parentCode)";
            command.Parameters.AddWithValue("@code", region.Code);
            command.Parameters.AddWithValue("@name", region.Name);
            command.Parameters.AddWithValue("@level", region.Level);
            command.Parameters.AddWithValue("@parentCode", region.ParentCode ?? (object)DBNull.Value);
            command.ExecuteNonQuery();
        }
    }

    private int GetRegionCount()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Regions";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    public List<RegionInfo> FindRegionsByPrefix(string text)
    {
        var results = new List<RegionInfo>();
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = "SELECT Code, Name, Level, ParentCode FROM Regions WHERE @text LIKE Name || '%'";
        command.Parameters.AddWithValue("@text", text);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new RegionInfo
            {
                Code = reader.GetString(0),
                Name = reader.GetString(1),
                Level = reader.GetString(2),
                ParentCode = reader.IsDBNull(3) ? "" : reader.GetString(3)
            });
        }
        return results.OrderByDescending(r => r.Name.Length).ToList();
    }

    public (string Province, string City, string District) ExtractRegionFromName(string name)
    {
        string province = "";
        string city = "";
        string district = "";

        var regions = FindRegionsByPrefix(name);
        foreach (var region in regions)
        {
            switch (region.Level)
            {
                case "province" when string.IsNullOrEmpty(province):
                    province = region.Name;
                    break;
                case "city" when string.IsNullOrEmpty(city):
                    city = region.Name;
                    break;
                case "district" when string.IsNullOrEmpty(district):
                    district = region.Name;
                    break;
            }
        }

        return (province, city, district);
    }

    #endregion

    #region 私有方法

    private static bool IsValidTaxId(string taxId)
    {
        if (string.IsNullOrWhiteSpace(taxId))
            return false;

        if (taxId.Length < MinTaxIdLength || taxId.Length > MaxTaxIdLength)
            return false;

        return Regex.IsMatch(taxId, @"^[A-Za-z0-9]+$");
    }

    private string FixCompanyName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return name;

        // 检查是否以行政区划开头
        bool startsWithRegion = false;
        var regions = FindRegionsByPrefix(name);
        if (regions.Count > 0)
        {
            startsWithRegion = true;
        }
        else
        {
            foreach (var prefix in ProvincePrefixes)
            {
                if (name.StartsWith(prefix))
                {
                    startsWithRegion = true;
                    break;
                }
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
                return name.Substring(0, firstCompany + 2);
            }
        }

        // 检查长度是否过长
        if (name.Length > 30)
        {
            // 尝试使用行政区划拆分
            var splitResult = SplitByRegion(name);
            if (splitResult != name)
                return splitResult;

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

    private string SplitByRegion(string name)
    {
        // 找到第二个行政区划的位置
        var regions = FindRegionsByPrefix(name);
        if (regions.Count < 2)
            return name;

        // 按位置排序，找到第二个行政区划的起始位置
        int firstEnd = regions[0].Name.Length;
        int secondStart = name.IndexOf(regions[1].Name, firstEnd);
        
        if (secondStart > 0 && secondStart < name.Length)
        {
            // 提取第一个公司名（从开始到第二个行政区划之前）
            var firstName = name.Substring(0, secondStart);
            if (firstName.Length >= 4)
                return firstName;
        }

        return name;
    }

    private (string Province, string City, string District) ExtractRegion(string name)
    {
        // 使用行政区划库
        var result = ExtractRegionFromName(name);
        if (!string.IsNullOrEmpty(result.Province))
            return result;

        // 回退到简单匹配
        string province = "";
        string city = "";
        string district = "";

        // 提取省级行政区划
        foreach (var prefix in ProvincePrefixes)
        {
            if (name.StartsWith(prefix))
            {
                province = prefix;
                break;
            }
        }

        // 提取市级行政区划（通常在省级之后）
        if (!string.IsNullOrEmpty(province))
        {
            var afterProvince = name.Substring(province.Length);
            var cityMatch = Regex.Match(afterProvince, @"^([\u4e00-\u9fa5]{2,4})[市州盟区]");
            if (cityMatch.Success)
            {
                city = cityMatch.Groups[1].Value;
            }
        }

        return (province, city, district);
    }

    #endregion

    #region 迁移方法

    public static void MigrateFromJson(string jsonPath, string dbPath)
    {
        if (!File.Exists(jsonPath))
            return;

        var json = File.ReadAllText(jsonPath);
        var companies = System.Text.Json.JsonSerializer.Deserialize<List<CompanyInfo>>(json) ?? new List<CompanyInfo>();

        var lib = new CompanyLibrary(dbPath);
        foreach (var company in companies)
        {
            lib.AddCompany(company.Name, company.TaxId);
        }
    }

    public static void MigrateFromCsv(string csvPath, string dbPath)
    {
        if (!File.Exists(csvPath))
            return;

        var lines = File.ReadAllLines(csvPath);
        var lib = new CompanyLibrary(dbPath);

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var parts = line.Split(',', ';', '\t');
            if (parts.Length >= 2)
            {
                lib.AddCompany(parts[0].Trim(), parts[1].Trim());
            }
        }
    }

    #endregion

    #region 默认行政区划数据

    private static List<RegionInfo> GetDefaultRegions()
    {
        var regions = new List<RegionInfo>();

        // 省级
        AddProvince(regions, "11", "北京");
        AddProvince(regions, "12", "天津");
        AddProvince(regions, "13", "河北");
        AddProvince(regions, "14", "山西");
        AddProvince(regions, "15", "内蒙古");
        AddProvince(regions, "21", "辽宁");
        AddProvince(regions, "22", "吉林");
        AddProvince(regions, "23", "黑龙江");
        AddProvince(regions, "31", "上海");
        AddProvince(regions, "32", "江苏");
        AddProvince(regions, "33", "浙江");
        AddProvince(regions, "34", "安徽");
        AddProvince(regions, "35", "福建");
        AddProvince(regions, "36", "江西");
        AddProvince(regions, "37", "山东");
        AddProvince(regions, "41", "河南");
        AddProvince(regions, "42", "湖北");
        AddProvince(regions, "43", "湖南");
        AddProvince(regions, "44", "广东");
        AddProvince(regions, "45", "广西");
        AddProvince(regions, "46", "海南");
        AddProvince(regions, "50", "重庆");
        AddProvince(regions, "51", "四川");
        AddProvince(regions, "52", "贵州");
        AddProvince(regions, "53", "云南");
        AddProvince(regions, "54", "西藏");
        AddProvince(regions, "61", "陕西");
        AddProvince(regions, "62", "甘肃");
        AddProvince(regions, "63", "青海");
        AddProvince(regions, "64", "宁夏");
        AddProvince(regions, "65", "新疆");

        // 主要城市
        AddCity(regions, "1101", "北京", "11");
        AddCity(regions, "1201", "天津", "12");
        AddCity(regions, "1301", "石家庄", "13");
        AddCity(regions, "1302", "唐山", "13");
        AddCity(regions, "1303", "秦皇岛", "13");
        AddCity(regions, "1304", "邯郸", "13");
        AddCity(regions, "1305", "邢台", "13");
        AddCity(regions, "1306", "保定", "13");
        AddCity(regions, "1307", "张家口", "13");
        AddCity(regions, "1308", "承德", "13");
        AddCity(regions, "1309", "沧州", "13");
        AddCity(regions, "1310", "廊坊", "13");
        AddCity(regions, "1311", "衡水", "13");
        AddCity(regions, "1401", "太原", "14");
        AddCity(regions, "1402", "大同", "14");
        AddCity(regions, "1403", "阳泉", "14");
        AddCity(regions, "1404", "长治", "14");
        AddCity(regions, "1405", "晋城", "14");
        AddCity(regions, "1406", "朔州", "14");
        AddCity(regions, "1407", "晋中", "14");
        AddCity(regions, "1408", "运城", "14");
        AddCity(regions, "1409", "忻州", "14");
        AddCity(regions, "1410", "临汾", "14");
        AddCity(regions, "1411", "吕梁", "14");
        AddCity(regions, "1501", "呼和浩特", "15");
        AddCity(regions, "1502", "包头", "15");
        AddCity(regions, "1503", "乌海", "15");
        AddCity(regions, "1504", "赤峰", "15");
        AddCity(regions, "1505", "通辽", "15");
        AddCity(regions, "1506", "鄂尔多斯", "15");
        AddCity(regions, "1507", "呼伦贝尔", "15");
        AddCity(regions, "1508", "巴彦淖尔", "15");
        AddCity(regions, "1509", "乌兰察布", "15");
        AddCity(regions, "2101", "沈阳", "21");
        AddCity(regions, "2102", "大连", "21");
        AddCity(regions, "2103", "鞍山", "21");
        AddCity(regions, "2104", "抚顺", "21");
        AddCity(regions, "2105", "本溪", "21");
        AddCity(regions, "2106", "丹东", "21");
        AddCity(regions, "2107", "锦州", "21");
        AddCity(regions, "2108", "营口", "21");
        AddCity(regions, "2109", "阜新", "21");
        AddCity(regions, "2110", "辽阳", "21");
        AddCity(regions, "2111", "盘锦", "21");
        AddCity(regions, "2112", "铁岭", "21");
        AddCity(regions, "2113", "朝阳", "21");
        AddCity(regions, "2114", "葫芦岛", "21");
        AddCity(regions, "2201", "长春", "22");
        AddCity(regions, "2202", "吉林", "22");
        AddCity(regions, "2203", "四平", "22");
        AddCity(regions, "2204", "辽源", "22");
        AddCity(regions, "2205", "通化", "22");
        AddCity(regions, "2206", "白山", "22");
        AddCity(regions, "2207", "松原", "22");
        AddCity(regions, "2208", "白城", "22");
        AddCity(regions, "2301", "哈尔滨", "23");
        AddCity(regions, "2302", "齐齐哈尔", "23");
        AddCity(regions, "2303", "鸡西", "23");
        AddCity(regions, "2304", "鹤岗", "23");
        AddCity(regions, "2305", "双鸭山", "23");
        AddCity(regions, "2306", "大庆", "23");
        AddCity(regions, "2307", "伊春", "23");
        AddCity(regions, "2308", "佳木斯", "23");
        AddCity(regions, "2309", "七台河", "23");
        AddCity(regions, "2310", "牡丹江", "23");
        AddCity(regions, "2311", "黑河", "23");
        AddCity(regions, "2312", "绥化", "23");
        AddCity(regions, "3101", "上海", "31");
        AddCity(regions, "3201", "南京", "32");
        AddCity(regions, "3202", "无锡", "32");
        AddCity(regions, "3203", "徐州", "32");
        AddCity(regions, "3204", "常州", "32");
        AddCity(regions, "3205", "苏州", "32");
        AddCity(regions, "3206", "南通", "32");
        AddCity(regions, "3207", "连云港", "32");
        AddCity(regions, "3208", "淮安", "32");
        AddCity(regions, "3209", "盐城", "32");
        AddCity(regions, "3210", "扬州", "32");
        AddCity(regions, "3211", "镇江", "32");
        AddCity(regions, "3212", "泰州", "32");
        AddCity(regions, "3213", "宿迁", "32");
        AddCity(regions, "3301", "杭州", "33");
        AddCity(regions, "3302", "宁波", "33");
        AddCity(regions, "3303", "温州", "33");
        AddCity(regions, "3304", "嘉兴", "33");
        AddCity(regions, "3305", "湖州", "33");
        AddCity(regions, "3306", "绍兴", "33");
        AddCity(regions, "3307", "金华", "33");
        AddCity(regions, "3308", "衢州", "33");
        AddCity(regions, "3309", "舟山", "33");
        AddCity(regions, "3310", "台州", "33");
        AddCity(regions, "3311", "丽水", "33");
        AddCity(regions, "3401", "合肥", "34");
        AddCity(regions, "3402", "芜湖", "34");
        AddCity(regions, "3403", "蚌埠", "34");
        AddCity(regions, "3404", "淮南", "34");
        AddCity(regions, "3405", "马鞍山", "34");
        AddCity(regions, "3406", "淮北", "34");
        AddCity(regions, "3407", "铜陵", "34");
        AddCity(regions, "3408", "安庆", "34");
        AddCity(regions, "3410", "黄山", "34");
        AddCity(regions, "3411", "滁州", "34");
        AddCity(regions, "3412", "阜阳", "34");
        AddCity(regions, "3413", "宿州", "34");
        AddCity(regions, "3415", "六安", "34");
        AddCity(regions, "3416", "亳州", "34");
        AddCity(regions, "3417", "池州", "34");
        AddCity(regions, "3418", "宣城", "34");
        AddCity(regions, "3501", "福州", "35");
        AddCity(regions, "3502", "厦门", "35");
        AddCity(regions, "3503", "莆田", "35");
        AddCity(regions, "3504", "三明", "35");
        AddCity(regions, "3505", "泉州", "35");
        AddCity(regions, "3506", "漳州", "35");
        AddCity(regions, "3507", "南平", "35");
        AddCity(regions, "3508", "龙岩", "35");
        AddCity(regions, "3509", "宁德", "35");
        AddCity(regions, "3601", "南昌", "36");
        AddCity(regions, "3602", "景德镇", "36");
        AddCity(regions, "3603", "萍乡", "36");
        AddCity(regions, "3604", "九江", "36");
        AddCity(regions, "3605", "新余", "36");
        AddCity(regions, "3606", "鹰潭", "36");
        AddCity(regions, "3607", "赣州", "36");
        AddCity(regions, "3608", "吉安", "36");
        AddCity(regions, "3609", "宜春", "36");
        AddCity(regions, "3610", "抚州", "36");
        AddCity(regions, "3611", "上饶", "36");
        AddCity(regions, "3701", "济南", "37");
        AddCity(regions, "3702", "青岛", "37");
        AddCity(regions, "3703", "淄博", "37");
        AddCity(regions, "3704", "枣庄", "37");
        AddCity(regions, "3705", "东营", "37");
        AddCity(regions, "3706", "烟台", "37");
        AddCity(regions, "3707", "潍坊", "37");
        AddCity(regions, "3708", "济宁", "37");
        AddCity(regions, "3709", "泰安", "37");
        AddCity(regions, "3710", "威海", "37");
        AddCity(regions, "3711", "日照", "37");
        AddCity(regions, "3713", "临沂", "37");
        AddCity(regions, "3714", "德州", "37");
        AddCity(regions, "3715", "聊城", "37");
        AddCity(regions, "3716", "滨州", "37");
        AddCity(regions, "3717", "菏泽", "37");
        AddCity(regions, "4101", "郑州", "41");
        AddCity(regions, "4102", "开封", "41");
        AddCity(regions, "4103", "洛阳", "41");
        AddCity(regions, "4104", "平顶山", "41");
        AddCity(regions, "4105", "安阳", "41");
        AddCity(regions, "4106", "鹤壁", "41");
        AddCity(regions, "4107", "新乡", "41");
        AddCity(regions, "4108", "焦作", "41");
        AddCity(regions, "4109", "濮阳", "41");
        AddCity(regions, "4110", "许昌", "41");
        AddCity(regions, "4111", "漯河", "41");
        AddCity(regions, "4112", "三门峡", "41");
        AddCity(regions, "4113", "南阳", "41");
        AddCity(regions, "4114", "商丘", "41");
        AddCity(regions, "4115", "信阳", "41");
        AddCity(regions, "4116", "周口", "41");
        AddCity(regions, "4117", "驻马店", "41");
        AddCity(regions, "4201", "武汉", "42");
        AddCity(regions, "4202", "黄石", "42");
        AddCity(regions, "4203", "十堰", "42");
        AddCity(regions, "4205", "宜昌", "42");
        AddCity(regions, "4206", "襄阳", "42");
        AddCity(regions, "4207", "鄂州", "42");
        AddCity(regions, "4208", "荆门", "42");
        AddCity(regions, "4209", "孝感", "42");
        AddCity(regions, "4210", "荆州", "42");
        AddCity(regions, "4211", "黄冈", "42");
        AddCity(regions, "4212", "咸宁", "42");
        AddCity(regions, "4213", "随州", "42");
        AddCity(regions, "4301", "长沙", "43");
        AddCity(regions, "4302", "株洲", "43");
        AddCity(regions, "4303", "湘潭", "43");
        AddCity(regions, "4304", "衡阳", "43");
        AddCity(regions, "4305", "邵阳", "43");
        AddCity(regions, "4306", "岳阳", "43");
        AddCity(regions, "4307", "常德", "43");
        AddCity(regions, "4308", "张家界", "43");
        AddCity(regions, "4309", "益阳", "43");
        AddCity(regions, "4310", "郴州", "43");
        AddCity(regions, "4311", "永州", "43");
        AddCity(regions, "4312", "怀化", "43");
        AddCity(regions, "4313", "娄底", "43");
        AddCity(regions, "4401", "广州", "44");
        AddCity(regions, "4402", "韶关", "44");
        AddCity(regions, "4403", "深圳", "44");
        AddCity(regions, "4404", "珠海", "44");
        AddCity(regions, "4405", "汕头", "44");
        AddCity(regions, "4406", "佛山", "44");
        AddCity(regions, "4407", "江门", "44");
        AddCity(regions, "4408", "湛江", "44");
        AddCity(regions, "4409", "茂名", "44");
        AddCity(regions, "4412", "肇庆", "44");
        AddCity(regions, "4413", "惠州", "44");
        AddCity(regions, "4414", "梅州", "44");
        AddCity(regions, "4415", "汕尾", "44");
        AddCity(regions, "4416", "河源", "44");
        AddCity(regions, "4417", "阳江", "44");
        AddCity(regions, "4418", "清远", "44");
        AddCity(regions, "4419", "东莞", "44");
        AddCity(regions, "4420", "中山", "44");
        AddCity(regions, "4451", "潮州", "44");
        AddCity(regions, "4452", "揭阳", "44");
        AddCity(regions, "4453", "云浮", "44");
        AddCity(regions, "4501", "南宁", "45");
        AddCity(regions, "4502", "柳州", "45");
        AddCity(regions, "4503", "桂林", "45");
        AddCity(regions, "4504", "梧州", "45");
        AddCity(regions, "4505", "北海", "45");
        AddCity(regions, "4506", "防城港", "45");
        AddCity(regions, "4507", "钦州", "45");
        AddCity(regions, "4508", "贵港", "45");
        AddCity(regions, "4509", "玉林", "45");
        AddCity(regions, "4510", "百色", "45");
        AddCity(regions, "4511", "贺州", "45");
        AddCity(regions, "4512", "河池", "45");
        AddCity(regions, "4513", "来宾", "45");
        AddCity(regions, "4514", "崇左", "45");
        AddCity(regions, "4601", "海口", "46");
        AddCity(regions, "4602", "三亚", "46");
        AddCity(regions, "4603", "三沙", "46");
        AddCity(regions, "4604", "儋州", "46");
        AddCity(regions, "5001", "重庆", "50");
        AddCity(regions, "5101", "成都", "51");
        AddCity(regions, "5103", "自贡", "51");
        AddCity(regions, "5104", "攀枝花", "51");
        AddCity(regions, "5105", "泸州", "51");
        AddCity(regions, "5106", "德阳", "51");
        AddCity(regions, "5107", "绵阳", "51");
        AddCity(regions, "5108", "广元", "51");
        AddCity(regions, "5109", "遂宁", "51");
        AddCity(regions, "5110", "内江", "51");
        AddCity(regions, "5111", "乐山", "51");
        AddCity(regions, "5113", "南充", "51");
        AddCity(regions, "5114", "眉山", "51");
        AddCity(regions, "5115", "宜宾", "51");
        AddCity(regions, "5116", "广安", "51");
        AddCity(regions, "5117", "达州", "51");
        AddCity(regions, "5118", "雅安", "51");
        AddCity(regions, "5119", "巴中", "51");
        AddCity(regions, "5120", "资阳", "51");
        AddCity(regions, "5201", "贵阳", "52");
        AddCity(regions, "5202", "六盘水", "52");
        AddCity(regions, "5203", "遵义", "52");
        AddCity(regions, "5204", "安顺", "52");
        AddCity(regions, "5205", "毕节", "52");
        AddCity(regions, "5206", "铜仁", "52");
        AddCity(regions, "5301", "昆明", "53");
        AddCity(regions, "5303", "曲靖", "53");
        AddCity(regions, "5304", "玉溪", "53");
        AddCity(regions, "5305", "保山", "53");
        AddCity(regions, "5306", "昭通", "53");
        AddCity(regions, "5307", "丽江", "53");
        AddCity(regions, "5308", "普洱", "53");
        AddCity(regions, "5309", "临沧", "53");
        AddCity(regions, "5401", "拉萨", "54");
        AddCity(regions, "5402", "日喀则", "54");
        AddCity(regions, "5403", "昌都", "54");
        AddCity(regions, "5404", "林芝", "54");
        AddCity(regions, "5405", "山南", "54");
        AddCity(regions, "5406", "那曲", "54");
        AddCity(regions, "6101", "西安", "61");
        AddCity(regions, "6102", "铜川", "61");
        AddCity(regions, "6103", "宝鸡", "61");
        AddCity(regions, "6104", "咸阳", "61");
        AddCity(regions, "6105", "渭南", "61");
        AddCity(regions, "6106", "延安", "61");
        AddCity(regions, "6107", "汉中", "61");
        AddCity(regions, "6108", "榆林", "61");
        AddCity(regions, "6109", "安康", "61");
        AddCity(regions, "6110", "商洛", "61");
        AddCity(regions, "6201", "兰州", "62");
        AddCity(regions, "6202", "嘉峪关", "62");
        AddCity(regions, "6203", "金昌", "62");
        AddCity(regions, "6204", "白银", "62");
        AddCity(regions, "6205", "天水", "62");
        AddCity(regions, "6206", "武威", "62");
        AddCity(regions, "6207", "张掖", "62");
        AddCity(regions, "6208", "平凉", "62");
        AddCity(regions, "6209", "酒泉", "62");
        AddCity(regions, "6210", "庆阳", "62");
        AddCity(regions, "6211", "定西", "62");
        AddCity(regions, "6212", "陇南", "62");
        AddCity(regions, "6301", "西宁", "63");
        AddCity(regions, "6302", "海东", "63");
        AddCity(regions, "6401", "银川", "64");
        AddCity(regions, "6402", "石嘴山", "64");
        AddCity(regions, "6403", "吴忠", "64");
        AddCity(regions, "6404", "固原", "64");
        AddCity(regions, "6405", "中卫", "64");
        AddCity(regions, "6501", "乌鲁木齐", "65");
        AddCity(regions, "6502", "克拉玛依", "65");
        AddCity(regions, "6504", "吐鲁番", "65");
        AddCity(regions, "6505", "哈密", "65");

        return regions;
    }

    private static void AddProvince(List<RegionInfo> regions, string code, string name)
    {
        regions.Add(new RegionInfo { Code = code, Name = name, Level = "province", ParentCode = "" });
    }

    private static void AddCity(List<RegionInfo> regions, string code, string name, string parentCode)
    {
        regions.Add(new RegionInfo { Code = code, Name = name, Level = "city", ParentCode = parentCode });
    }

    #endregion
}
