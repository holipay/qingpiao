# 清票（QingPiao）开发日志

> 记录项目开发过程中的重要决策和技术实现

---

## 一、支持的发票类型

### 1.1 数电票（Digital Invoice）

**识别特征：**
- 标题：`电子发票（普通发票）` 或 `电子发票（增值税专用发票）`
- 无"密码区"字样

**布局特征：**
- 双列布局：左列=购买方信息，右列=销售方信息
- 只有20位发票号码，没有"发票代码"
- 没有密码区、没有校验码
- 购销方只写名称+税号，不写地址、电话、银行
- 没有收款人、复核人，也没有发票专用章

### 1.2 纸电票（Paper Invoice）

**识别特征：**
- 标题：`XX增值税电子普通发票` 或 `XX增值税电子专用发票`
- 有"密码区"字样

**布局特征：**
- 双列布局：左列=购买方/销售方信息，右列=密码区/备注
- 购买方在上方，销售方在下方
- 有发票代码和发票号码
- 有密码区、校验码
- 购销方包含名称、税号、地址电话、开户行及账号
- 有收款人、复核人、开票人

### 1.3 OFD格式

**特征：**
- ZIP压缩的XML格式
- 纸电票：包含 `original_invoice.xml`，直接存储结构化数据
- 数电票：包含 `Tag.xml`，通过 `ObjectRef` 引用 `Content.xml` 中的文字

---

## 二、技术架构

### 2.1 分层架构

```
QingPiao/
├── Program.cs                 # 命令行入口
├── Parsers/                   # 解析层
│   ├── PdfInvoiceParser.cs    # PDF解析（位置感知）
│   ├── XmlInvoiceParser.cs    # XML解析
│   └── OfdInvoiceParser.cs    # OFD解析（XML直接解析）
├── Exporters/                 # 导出层
│   ├── ExcelExporter.cs       # Excel导出（含明细Sheet）
│   └── CsvExporter.cs         # CSV导出（主数据+明细文件）
├── Services/                  # 业务层
│   ├── InvoiceService.cs      # 发票业务逻辑
│   └── DatabaseService.cs     # 数据库管理
└── Utils/                     # 工具层
    ├── CompanyLibrary.cs      # 公司库 + 数据库（统一）
    ├── FileDetector.cs        # 文件检测
    └── TaxIdValidator.cs      # 税号校验
```

### 2.2 关键设计决策

| 决策 | 原因 |
|------|------|
| 位置感知文本提取 | 使用 `page.GetWords()` 获取文字坐标，正确处理双列布局 |
| 区分数电票和纸电票 | 布局不同，需要不同的购买方/销售方分类逻辑 |
| 发票号码和税号使用文本格式 | 避免Excel科学计数法导致数据丢失 |
| 统一数据库 | 公司库、行政区划、发票记录合并到一个SQLite数据库 |
| 简化名称提取 | 使用"名称："标签提取，不使用复杂正则匹配 |

---

## 三、发票类型识别

### 3.1 识别逻辑

```csharp
// 纸电票：包含"密码区"（最可靠的判断依据）
if (text.Contains("密码区"))
    return InvoiceType.PaperInvoice;

// 纸电票：标题包含"增值税电子"
if (text.Contains("增值税电子"))
    return InvoiceType.PaperInvoice;

// 数电票：标题包含"电子发票（"（无"密码区"）
if (text.Contains("电子发票（") || text.Contains("电子发票("))
    return InvoiceType.DigitalInvoice;
```

### 3.2 购买方/销售方分配

**数电票（两列布局）：**
- 左列=购买方信息，右列=销售方信息
- 使用税号位置法：左列税号先读到 = 购买方
- 关键特征：无"密码区"字样

**纸电票（双列布局）：**
- 左列=购买方/销售方信息，右列=密码区/备注
- 购买方在上方，销售方在下方
- 使用文本顺序法：购买方先出现，销售方后出现
- 关键特征：有"密码区"字样

---

## 四、位置感知文本提取

### 4.1 问题背景

传统的 `page.Text` 方法将所有文字按顺序拼接，导致：
- 双列布局的文字交叉（如"购"和"密"在同一行）
- 数字连写（如"45.5925.74"变成一个数字）
- 购买方和销售方信息混淆

### 4.2 解决方案

使用 PdfPig 的 `page.GetWords()` 获取文字及其边界框坐标：

```csharp
private static string ExtractPageText(Page page)
{
    var words = NearestNeighbourWordExtractor.Instance.GetWords(page.Letters).ToList();
    
    // 按 Y 坐标分组为行（容差 5 点）
    var rows = words.GroupBy(w => Math.Round(w.BoundingBox.Top / 5.0) * 5.0);
    
    // 每行按 X 坐标排序，输出文字
    foreach (var row in rows.OrderByDescending(r => r.Key))
    {
        var sortedWords = row.OrderBy(w => w.BoundingBox.Left);
        // 根据间距添加空格
    }
}
```

### 4.3 优势

- 正确处理双列布局，避免文字交叉
- 保留文字位置信息，支持按列分离
- 正确处理数字，避免连写问题
- 支持多页发票的页面边界检测

---

## 五、名称提取

### 5.1 设计原则

- **不使用复杂正则匹配**：企业名称和个人姓名太复杂，无法用正则表达式处理
- **基于标签提取**：查找"名称："标签后面的文本
- **唯一限制**：不能全部是数字

### 5.2 实现

```csharp
// 查找"名称："标签后面的文本
var nameLabelPattern = @"名\s*称\s*[：:]\s*(?:[购买卖售方信息密备注销]\s+|\d+\s+[购买卖售方信息密备注销]\s+)*([^\s\d]{2,})";
```

### 5.3 处理的特殊情况

- "名称"被拆分为"名 称"（中间有空格）
- "称"和"："之间有空格
- "名称："后面有标签字符（如"购"、"销"）
- "名称："后面有数字（如"47290092019"）

---

## 六、多页发票处理

### 6.1 检测逻辑

```csharp
// 查找"共X页 第Y页"模式
var pattern = @"共(\d+)页\s*第(\d+)页";

// 最后一页：X == Y
if (total == current)
    lastPageIndex = i;
```

### 6.2 处理流程

1. 检测多页发票（共X页，X > 1）
2. 识别最后一页（X == Y）
3. 合并所有页面的文本
4. 从最后一页提取价税合计
5. 合并所有页面的明细项目
6. 通过发票号码去重（多页发票产生相同号码）

---

## 七、发票验证规则

### 7.1 基本验证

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

### 7.2 税号验证

- 税号缺失时，从数据库查找并标注警告
- 税号与数据库不符时，添加警告信息
- 输出显示从 PDF 提取的原始数据，不使用数据库替代

---

## 八、税号处理

### 8.1 支持的格式

| 类型 | 长度 | 格式 |
|------|------|------|
| 统一社会信用代码 | 18位 | 2位部门+6位区划+9位机构+1位校验 |
| 旧版企业税号 | 15位 | 纯数字 |
| 纯数字企业税号 | 18位 | 纯数字 |
| 身份证号 | 18位 | 前17位数字+最后一位数字或X |

### 8.2 上下文过滤

```csharp
// 检查上下文，排除银行账号等
var before = text.Substring(Math.Max(0, m.Index - 20), Math.Min(20, m.Index));
bool isBankAccount = before.Contains("银行") || before.Contains("账号") || 
                     before.Contains("账户") || before.Contains("开户行");
if (isBankAccount)
    continue;
```

### 8.3 避免重复匹配

```csharp
// 检查是否已经被企业税号匹配过（避免重复）
bool alreadyAdded = taxIds.Any(t => t.Id == id);
if (alreadyAdded)
    continue;
```

---

## 九、OFD解析方案

### 9.1 纸电票OFD

**数据来源：** `Doc_0/Attachs/original_invoice.xml`

**XML结构：**
```xml
<eInvoice>
  <fp:InvoiceCode>发票代码</fp:InvoiceCode>
  <fp:Buyer>
    <fp:BuyerName>购买方名称</fp:BuyerName>
    <fp:BuyerTaxID>购买方税号</fp:BuyerTaxID>
  </fp:Buyer>
  <fp:Seller>
    <fp:SellerName>销售方名称</fp:SellerName>
    <fp:SellerTaxID>销售方税号</fp:SellerTaxID>
  </fp:Seller>
  <fp:GoodsInfos>
    <fp:GoodsInfo>
      <fp:Item>项目名称</fp:Item>
      <fp:Amount>金额</fp:Amount>
      <fp:TaxScheme>税率</fp:TaxScheme>
      <fp:TaxAmount>税额</fp:TaxAmount>
    </fp:GoodsInfo>
  </fp:GoodsInfos>
</eInvoice>
```

### 9.2 数电票OFD

**数据来源：** `Doc_0/Tags/Tag.xml` + `Doc_0/Pages/Page_0/Content.xml`

**解析方式：**
1. 从 `Tag.xml` 获取 `ObjectRef` 引用
2. 从 `Content.xml` 获取 `TextObject` 的文字内容
3. 通过ID关联数据

---

## 十、查重功能

### 10.1 查重依据

```
发票号码 + 购买方税号 + 销售方税号
```

### 10.2 防重复保存

- 发票主数据：`INSERT OR IGNORE` + UNIQUE约束
- 发票明细：保存前检查发票是否已存在

---

## 十一、导出格式

### 11.1 Excel格式

- **Sheet1 - 发票汇总：** 发票主数据
- **Sheet2 - 发票明细：** 发票明细项目

### 11.2 CSV格式

- **result.csv：** 发票主数据
- **result_items.csv：** 发票明细项目

### 11.3 待人工处理

- 未能识别发票号码的发票
- 未能识别购买方或销售方的发票
- 购买方和销售方相同的发票

### 11.4 字段说明

| 字段 | 格式 | 说明 |
|------|------|------|
| 发票号码 | 文本 | 避免科学计数法 |
| 购买方税号 | 文本 | 避免科学计数法 |
| 销售方税号 | 文本 | 避免科学计数法 |
| 状态 | 文本 | 新增/重复 |
| 警告 | 文本 | 税号缺失或不符等 |

---

## 十二、数据库管理命令

| 命令 | 功能 |
|------|------|
| `stats` | 显示统计信息 |
| `list` | 列出发票记录 |
| `items <发票号码>` | 查看发票明细 |
| `delete <发票号码>` | 删除发票记录 |
| `clear` | 清空数据库 |
| `export-db <输出路径>` | 导出数据库到CSV |

---

## 十三、已知限制

| 限制 | 说明 |
|------|------|
| 图片PDF | 无法提取文字，标记为待人工处理 |
| 多页发票 | 每页都识别为同一发票（通过发票号码去重） |
| 税号与公司名不匹配 | 数据库映射可能不准确，添加警告信息 |
| 个人发票 | 销售方显示为"个人（姓名）"格式 |

---

## 十四、开发历程

| 阶段 | 功能 |
|------|------|
| 初始版本 | 数电票XML/PDF转Excel |
| 纸电票支持 | 区分数电票和纸电票 |
| OFD支持 | 添加OFD格式解析 |
| 查重功能 | 发票查重，防止重复录入 |
| 明细导出 | 导出发票明细项目 |
| 税号校验 | 校验企业税号和身份证号 |
| 数据库管理 | 命令行管理数据库 |
| 架构重构 | 分层架构，支持扩展 |
| OFD重构 | XML直接解析替代文字提取 |
| 位置感知 | 使用PDF文字坐标，正确处理双列布局 |
| 多页发票 | 自动识别多页发票，从最后一页提取金额 |
| 名称提取简化 | 使用"名称："标签提取，不使用复杂正则 |
| 发票验证 | 添加必须有购买方和销售方的验证规则 |
