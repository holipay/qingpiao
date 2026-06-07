# 清票（QingPiao）开发日志

> 记录项目开发过程中的重要决策和技术实现

---

## 一、支持的发票类型

### 1.1 数电票（Digital Invoice）

**特征：**
- 标题：`电子发票（普通发票）` 或 `电子发票（增值税专用发票）`
- 只有20位发票号码，没有"发票代码"
- 没有密码区、没有校验码
- 购销方只写名称+税号，不写地址、电话、银行
- 没有收款人、复核人，也没有发票专用章

### 1.2 纸电票（Paper Invoice）

**特征：**
- 标题：`XX增值税电子普通发票` 或 `XX增值税电子专用发票`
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
│   ├── PdfInvoiceParser.cs    # PDF解析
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
| OFD使用XML直接解析 | 比文字提取更准确，避免数字连写问题 |
| 区分数电票和纸电票 | 标签位置和格式不同，需要不同的解析逻辑 |
| 发票号码和税号使用文本格式 | 避免Excel科学计数法导致数据丢失 |
| 统一数据库 | 公司库、行政区划、发票记录合并到一个SQLite数据库 |

---

## 三、发票类型识别

### 3.1 识别逻辑

```csharp
// 数电票：标题包含"电子发票（"
if (text.Contains("电子发票（") || text.Contains("电子发票("))
    return InvoiceType.DigitalInvoice;

// 纸电票：标题包含"增值税电子"
if (text.Contains("增值税电子"))
    return InvoiceType.PaperInvoice;
```

### 3.2 购买方/销售方分配

**数电票：**
- 标签："购买方信息"、"销售方信息"
- 根据标签顺序判断公司顺序

**纸电票：**
- 标签："购买方"、"销售方"
- 购买方总是列在销售方之前

---

## 四、OFD解析方案

### 4.1 纸电票OFD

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

### 4.2 数电票OFD

**数据来源：** `Doc_0/Tags/Tag.xml` + `Doc_0/Pages/Page_0/Content.xml`

**解析方式：**
1. 从 `Tag.xml` 获取 `ObjectRef` 引用
2. 从 `Content.xml` 获取 `TextObject` 的文字内容
3. 通过ID关联数据

---

## 五、税号校验

### 5.1 支持的格式

| 类型 | 长度 | 格式 |
|------|------|------|
| 统一社会信用代码 | 18位 | 2位部门+6位区划+9位机构+1位校验 |
| 旧版企业税号 | 15位 | 纯数字 |
| 纯数字企业税号 | 18位 | 纯数字 |
| 身份证号 | 18位 | 前17位数字+最后一位数字或X |

### 5.2 校验算法

- **统一社会信用代码：** MOD 31 校验
- **身份证号：** 加权求和 MOD 11 校验

---

## 六、查重功能

### 6.1 查重依据

```
发票号码 + 购买方税号 + 销售方税号
```

### 6.2 防重复保存

- 发票主数据：`INSERT OR IGNORE` + UNIQUE约束
- 发票明细：保存前检查发票是否已存在

---

## 七、导出格式

### 7.1 Excel格式

- **Sheet1 - 发票汇总：** 发票主数据
- **Sheet2 - 发票明细：** 发票明细项目

### 7.2 CSV格式

- **result.csv：** 发票主数据
- **result_items.csv：** 发票明细项目

### 7.3 字段说明

| 字段 | 格式 | 说明 |
|------|------|------|
| 发票号码 | 文本 | 避免科学计数法 |
| 购买方税号 | 文本 | 避免科学计数法 |
| 销售方税号 | 文本 | 避免科学计数法 |
| 状态 | 文本 | 新增/重复 |

---

## 八、数据库管理命令

| 命令 | 功能 |
|------|------|
| `stats` | 显示统计信息 |
| `list` | 列出发票记录 |
| `items <发票号码>` | 查看发票明细 |
| `delete <发票号码>` | 删除发票记录 |
| `clear` | 清空数据库 |
| `export-db <输出路径>` | 导出数据库到CSV |

---

## 九、已知限制

| 限制 | 说明 |
|------|------|
| 图片PDF | 无法提取文字，标记为待人工处理 |
| ETC发票 | PDF表格布局导致数字连写，明细提取可能不准确 |
| 个人发票 | 销售方显示为"个人（姓名）"格式 |

---

## 十、开发历程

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
