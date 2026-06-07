# 清票（QingPiao）

数电票/纸电票/OFD发票 转 Excel 工具

---

## 功能特点

- 支持 **数电票**（电子发票）
- 支持 **纸电票**（增值税电子普通/专用发票）
- 支持 **OFD 格式**（国家标准电子发票格式）
- 支持 **XML**、**PDF**、**OFD** 三种文件格式
- **位置感知文本提取**：基于 PDF 文字坐标，正确处理双列布局
- **多页发票支持**：自动识别多页发票，从最后一页提取金额
- 批量处理，一条命令汇总成 Excel
- 发票查重，防止重复录入
- 发票明细导出
- 税号校验（企业税号/身份证号）
- 发票验证规则（必须有购买方和销售方，不能相同）
- SQLite 数据库存储历史记录

---

## 快速开始

### 解析发票

```bash
# 处理目录下所有发票
qingpiao C:\发票\

# 指定输出文件
qingpiao C:\发票\ -o 发票汇总.xlsx

# 输出 CSV 格式
qingpiao C:\发票\ -f csv -o result.csv

# 处理单个文件
qingpiao invoice.pdf

# 调试模式
qingpiao C:\发票\ -d
```

### 数据库管理

```bash
# 查看统计
qingpiao stats

# 列出发票
qingpiao list -n 10

# 查看明细
qingpiao items <发票号码>

# 删除发票
qingpiao delete <发票号码>

# 清空数据库
qingpiao clear -y

# 导出数据库
qingpiao export-db backup.csv
```

---

## 输出格式

### Excel（默认）

- **Sheet1 - 发票汇总**：发票主数据
- **Sheet2 - 发票明细**：发票明细项目

### CSV

- `result.csv`：发票主数据
- `result_items.csv`：发票明细项目

---

## 命令行参数

| 参数 | 缩写 | 默认值 | 说明 |
|------|------|--------|------|
| `<input>` | - | - | 文件或目录路径 |
| `--output` | `-o` | result.xlsx | 输出文件路径 |
| `--format` | `-f` | xlsx | 输出格式：xlsx 或 csv |
| `--debug` | `-d` | false | 调试模式 |
| `--company-lib` | `-c` | - | 公司库文件路径 |
| `--no-dedup` | - | false | 禁用查重功能 |

---

## 发票类型

### 数电票（Digital Invoice）

**识别特征：**
- 标题：`电子发票（普通发票）` 或 `电子发票（增值税专用发票）`
- 无"密码区"字样

**布局：**
- 双列布局：左列=购买方信息，右列=销售方信息
- 20位发票号码，无发票代码
- 无密码区、校验码
- 购销方：名称 + 税号

**解析方法：**
- 使用税号位置法：左列税号先读到 = 购买方

### 纸电票（Paper Invoice）

**识别特征：**
- 标题：`XX增值税电子普通发票` 或 `XX增值税电子专用发票`
- 有"密码区"字样

**布局：**
- 双列布局：左列=购买方/销售方信息，右列=密码区/备注
- 购买方在上方，销售方在下方
- 有发票代码和发票号码
- 有密码区、校验码
- 购销方：名称 + 税号 + 地址电话 + 开户行

**解析方法：**
- 使用文本顺序法：购买方先出现，销售方后出现

### OFD格式

- 国家标准电子发票格式
- ZIP压缩的XML结构

---

## 数据提取规则

### 名称提取

- 查找"名称："标签后面的文本
- 支持"名称"被拆分为"名 称"的情况
- 支持"名称："后面有标签字符（如"购"、"销"）或数字
- 唯一限制：不能全部是数字

### 税号提取

- 企业税号：18位（统一社会信用代码）
- 身份证号：18位（最后一位可以是X）
- 旧版税号：15位
- 上下文过滤：排除银行账号等

### 发票验证规则

1. **必须有发票号码**
2. **必须同时有购买方和销售方**（缺一不可）
3. **购买方和销售方不能相同**

### 税号验证

- 税号缺失时，从数据库查找并标注
- 税号与数据库不符时，添加警告信息
- 输出显示从 PDF 提取的原始数据，不使用数据库替代

### 多页发票处理

- 自动检测"共X页 第Y页"模式
- 最后一页：X == Y
- 从最后一页提取价税合计
- 合并所有页面的明细项目

---

## 项目结构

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

## 技术栈

| 组件 | 技术 |
|------|------|
| 语言 | C# (.NET 10) |
| Excel | ClosedXML |
| PDF | PdfPig（位置感知提取） |
| 数据库 | SQLite |
| 命令行 | System.CommandLine |

---

## 构建

```bash
# 开发环境运行
dotnet run -- <参数>

# 发布（文件夹打包，支持增量更新）
dotnet publish -c Release -r win-x64 --self-contained

# 产物位置
# src\QingPiao\bin\Release\net10.0-windows\win-x64\publish\
```

---

## 文档

- [设计文档](docs/design.md)
- [开发日志](docs/development-log.md)

---

## 许可证

MIT
