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

- 标题：`电子发票（普通发票）` 或 `电子发票（增值税专用发票）`
- 20位发票号码，无发票代码
- 无密码区、校验码
- 购销方：名称 + 税号

### 2.2 纸电票（Paper Invoice）

- 标题：`XX增值税电子普通发票`
- 有发票代码和发票号码
- 有密码区、校验码
- 购销方：名称 + 税号 + 地址电话 + 开户行

### 2.3 OFD格式

- 纸电票OFD：包含 `original_invoice.xml`
- 数电票OFD：包含 `Tag.xml` + `Content.xml`

---

## 三、项目结构

```
QingPiao/
├── Program.cs                    # 命令行入口
├── Parsers/                      # 解析层
│   ├── PdfInvoiceParser.cs       # PDF解析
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
    ├── CompanyLibrary.cs         # 公司库 + 数据库（统一）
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

## 五、命令行接口

### 5.1 解析发票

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

### 5.2 数据库管理

```bash
qingpiao stats              # 统计信息
qingpiao list [-n 20]       # 列出发票
qingpiao items <号码>       # 查看明细
qingpiao delete <号码>      # 删除发票
qingpiao clear [-y]         # 清空数据库
qingpiao export-db <路径>   # 导出数据库
```

---

## 六、输出格式

### 6.1 Excel

- Sheet1: 发票汇总
- Sheet2: 发票明细（如有）

### 6.2 CSV

- `result.csv`: 发票汇总
- `result_items.csv`: 发票明细

---

## 七、技术依赖

| 包 | 用途 |
|---|------|
| ClosedXML | Excel生成 |
| PdfPig | PDF文字提取 |
| Microsoft.Data.Sqlite | SQLite数据库 |
| System.CommandLine | 命令行解析 |
