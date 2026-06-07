# 清票（QingPiao）— 设计文档

> 数电票/纸电票/OFD发票 转 Excel 工具

---

## 一、项目概述

| 项目 | 说明 |
|---|---|
| **名称** | 清票（QingPiao） |
| **定位** | 将中国发票文件批量转换为 Excel / CSV |
| **语言** | C# (.NET 10) |
| **平台** | Windows |
| **支持格式** | XML、PDF、OFD |
| **许可证** | MIT |

---

## 二、支持的发票类型

### 2.1 数电票（Digital Invoice）

**识别特征：**
- 标题：`电子发票（普通发票）` 或 `电子发票（增值税专用发票）`
- 无"密码区"字样

**布局：**
```
┌─────────────────────────────────────────────────────────────┐
│  电子发票（普通发票）                                         │
│  发票号码：23322000000094861916  开票日期：2023年12月11日     │
├──────────────────────┬──────────────────────────────────────┤
│  购买方信息           │  销售方信息                          │
│  名称：XXX公司        │  名称：YYY公司                       │
│  统一社会信用代码/    │  统一社会信用代码/                    │
│  纳税人识别号：       │  纳税人识别号：                       │
│  123...               │  456...                              │
├──────────────────────┴──────────────────────────────────────┤
│  项目名称  规格型号  单位  数量  单价  金额  税率  税额       │
│  *XXX*     ...                                             │
├─────────────────────────────────────────────────────────────┤
│  合计                    ¥100.00  ¥10.00                    │
│  价税合计（大写）壹佰壹拾元整 （小写）¥110.00               │
└─────────────────────────────────────────────────────────────┘
```

**解析方法：**
- 左列=购买方，右列=销售方
- 使用税号位置法：左列税号先读到 = 购买方

### 2.2 纸电票（Paper Invoice）

**识别特征：**
- 标题：`XX增值税电子普通发票` 或 `XX增值税电子专用发票`
- 有"密码区"字样

**布局：**
```
┌─────────────────────────────────────────────────────────────┐
│  XX增值税电子普通发票                                         │
│  发票代码：032002300411  发票号码：92498329                   │
│  开票日期：2023年12月25日                                     │
├──────────────────────┬──────────────────────────────────────┤
│  购买方               │  密码区                              │
│  名称：XXX公司        │  035*59>5>*+006<4>-*174+83+1>       │
│  纳税人识别号：       │  31>-+*/123-5+2+**221>3<*8-1-       │
│  123...               │                                      │
│  地址、电话：...      │                                      │
│  开户行及账号：...    │                                      │
├──────────────────────┴──────────────────────────────────────┤
│  项目名称  规格型号  单位  数量  单价  金额  税率  税额       │
│  *XXX*     ...                                             │
├──────────────────────┬──────────────────────────────────────┤
│  销售方               │  备注                                │
│  名称：YYY公司        │                                      │
│  纳税人识别号：       │                                      │
│  456...               │                                      │
│  地址、电话：...      │                                      │
│  开户行及账号：...    │                                      │
└──────────────────────┴──────────────────────────────────────┘
```

**解析方法：**
- 购买方在上方，销售方在下方（垂直方向）
- 使用文本顺序法：购买方先出现，销售方后出现

### 2.3 OFD格式

- 纸电票OFD：包含 `original_invoice.xml`
- 数电票OFD：包含 `Tag.xml` + `Content.xml`

---

## 三、项目结构

```
QingPiao/
├── Program.cs                    # 命令行入口
├── Parsers/                      # 解析层
│   ├── PdfInvoiceParser.cs       # PDF解析（位置感知）
│   ├── XmlInvoiceParser.cs       # XML解析
│   ├── OfdInvoiceParser.cs       # OFD解析
│   ├── InvoiceModels.cs          # 数据模型
│   └── ParseResult.cs            # 解析结果
├── Exporters/                    # 导出层
│   ├── ExcelExporter.cs          # Excel导出
│   └── CsvExporter.cs            # CSV导出
├── Services/                     # 业务层
│   ├── InvoiceService.cs         # 发票业务
│   └── DatabaseService.cs        # 数据库管理
└── Utils/                        # 工具层
    ├── CompanyLibrary.cs         # 公司库 + 数据库
    ├── FileDetector.cs           # 文件检测
    └── TaxIdValidator.cs         # 税号校验
```

---

## 四、数据模型

### 4.1 Invoice（发票主数据）

```csharp
public record Invoice
{
    public string InvoiceNumber { get; set; } = "";   // 发票号码
    public string IssueDate { get; set; } = "";       // 开票日期
    public string BuyerName { get; set; } = "";       // 购买方
    public string BuyerTaxID { get; set; } = "";      // 购买方税号
    public string SellerName { get; set; } = "";      // 销售方
    public string SellerTaxID { get; set; } = "";     // 销售方税号
    public string Amount { get; set; } = "0";         // 金额
    public string TaxAmount { get; set; } = "0";      // 税额
    public string Total { get; set; } = "0";          // 价税合计
    public string FileName { get; set; } = "";        // 文件名
    public bool IsDuplicate { get; set; } = false;    // 是否重复
    public List<InvoiceItem> Items { get; set; } = new(); // 明细
    public List<string> Warnings { get; set; } = new();   // 警告信息
}
```

### 4.2 InvoiceItem（发票明细）

```csharp
public record InvoiceItem
{
    public string InvoiceNumber { get; set; } = "";   // 发票号码
    public string ItemName { get; set; } = "";        // 项目名称
    public string Specification { get; set; } = "";   // 规格型号
    public string Unit { get; set; } = "";            // 单位
    public string Quantity { get; set; } = "";        // 数量
    public string UnitPrice { get; set; } = "";       // 单价
    public string Amount { get; set; } = "";          // 金额
    public string TaxRate { get; set; } = "";         // 税率
    public string TaxAmount { get; set; } = "";       // 税额
}
```

---

## 五、PDF 解析架构

### 5.1 位置感知文本提取

使用 PdfPig 的 `page.GetWords()` 获取文字及其边界框坐标：

```csharp
private static string ExtractPageText(Page page)
{
    var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters).ToList();
    
    // 按 Y 坐标分组为行
    var rows = words.GroupBy(w => w.BoundingBox.Top);
    
    // 每行按 X 坐标排序，输出文字
    foreach (var row in rows.OrderByDescending(r => r.Key))
    {
        var sortedWords = row.OrderBy(w => w.BoundingBox.Left);
        // 输出文字，根据间距添加空格
    }
}
```

**优势：**
- 正确处理双列布局，避免文字交叉
- 保留文字位置信息，支持按列分离
- 正确处理数字，避免连写问题

### 5.2 发票类型检测

```csharp
private static InvoiceType DetectInvoiceType(string text)
{
    // 纸电票：包含"密码区"
    if (text.Contains("密码区"))
        return InvoiceType.PaperInvoice;
    
    // 纸电票：标题包含"增值税电子"
    if (text.Contains("增值税电子"))
        return InvoiceType.PaperInvoice;
    
    // 数电票：标题包含"电子发票（"
    if (text.Contains("电子发票（") || text.Contains("电子发票("))
        return InvoiceType.DigitalInvoice;
    
    return InvoiceType.Unknown;
}
```

### 5.3 购买方/销售方分类

**数电票（两列布局）：**
- 左列=购买方信息，右列=销售方信息
- 使用税号位置法：左列税号先读到 = 购买方

**纸电票（双列布局）：**
- 左列=购买方/销售方信息，右列=密码区/备注
- 购买方在上方，销售方在下方
- 使用文本顺序法：购买方先出现，销售方后出现

### 5.4 名称提取

```csharp
// 查找"名称："标签后面的文本
var nameLabelPattern = @"名\s*称\s*[：:]\s*(?:[购买卖售方信息密备注销]\s+|\d+\s+[购买卖售方信息密备注销]\s+)*([^\s\d]{2,})";
```

**处理的特殊情况：**
- "名称"被拆分为"名 称"（中间有空格）
- "称"和"："之间有空格
- "名称："后面有标签字符（如"购"、"销"）
- "名称："后面有数字

### 5.5 多页发票处理

```csharp
// 检测"共X页 第Y页"模式
var pattern = @"共(\d+)页\s*第(\d+)页";

// 最后一页：X == Y
if (total == current)
    lastPageIndex = i;

// 从最后一页提取金额
var lastPageMoneyValues = ExtractMoneyValues(pages[lastPageIndex]);
```

### 5.6 发票验证规则

```csharp
// 1. 必须有发票号码
if (string.IsNullOrWhiteSpace(invoice.InvoiceNumber))
    return ParseResult.NeedManual(filePath, "未能识别发票号码");

// 2. 必须同时有购买方和销售方
if (!hasBuyer)
    return ParseResult.NeedManual(filePath, "未能识别购买方");
if (!hasSeller)
    return ParseResult.NeedManual(filePath, "未能识别销售方");

// 3. 购买方和销售方不能相同
if (invoice.BuyerName == invoice.SellerName)
    return ParseResult.NeedManual(filePath, "购买方和销售方相同");
```

### 5.7 税号验证

```csharp
// 税号缺失时，从数据库查找并标注
if (string.IsNullOrEmpty(invoice.BuyerTaxID))
{
    var company = companyLib.FindByName(invoice.BuyerName);
    if (company != null)
        invoice.Warnings.Add($"购买方税号缺失（数据库中该公司的税号为: {company.TaxId}）");
}

// 税号与数据库不符时，添加警告
if (company.Name != invoice.BuyerName)
    invoice.Warnings.Add($"购买方税号与公司名不符");
```

---

## 六、命令行接口

### 6.1 解析发票

```bash
# 基本用法
qingpiao <input>

# 指定输出
qingpiao <input> -o result.xlsx

# CSV格式
qingpiao <input> -f csv -o result.csv

# 调试模式
qingpiao <input> -d

# 禁用查重
qingpiao <input> --no-dedup
```

### 6.2 数据库管理

```bash
qingpiao stats              # 统计信息
qingpiao list [-n 20]       # 列出发票
qingpiao items <号码>       # 查看明细
qingpiao delete <号码>      # 删除发票
qingpiao clear [-y]         # 清空数据库
qingpiao export-db <路径>   # 导出数据库
```

---

## 七、输出格式

### 7.1 Excel

- Sheet1: 发票汇总
- Sheet2: 发票明细（如有）

### 7.2 CSV

- `result.csv`: 发票汇总
- `result_items.csv`: 发票明细

### 7.3 待人工处理

- 未能识别发票号码的发票
- 未能识别购买方或销售方的发票
- 购买方和销售方相同的发票

---

## 八、技术依赖

| 包 | 用途 |
|---|------|
| ClosedXML | Excel生成 |
| PdfPig | PDF文字提取（位置感知） |
| Microsoft.Data.Sqlite | SQLite数据库 |
| System.CommandLine | 命令行解析 |

---

## 九、已知限制

| 限制 | 说明 |
|------|------|
| 图片PDF | 无法提取文字，标记为待人工处理 |
| 多页发票 | 每页都识别为同一发票（通过发票号码去重） |
| 税号与公司名不匹配 | 数据库映射可能不准确，添加警告信息 |
