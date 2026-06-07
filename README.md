# 清票（QingPiao）

数电票/纸电票/OFD发票 转 Excel 工具

---

## 功能特点

- 支持 **数电票**（电子发票）
- 支持 **纸电票**（增值税电子普通/专用发票）
- 支持 **OFD 格式**（国家标准电子发票格式）
- 支持 **XML**、**PDF**、**OFD** 三种文件格式
- 批量处理，一条命令汇总成 Excel
- 发票查重，防止重复录入
- 发票明细导出
- 税号校验（企业税号/身份证号）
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

### 数电票

- 标题：`电子发票（普通发票）` 或 `电子发票（增值税专用发票）`
- 20位发票号码
- 无密码区、校验码

### 纸电票

- 标题：`XX增值税电子普通发票`
- 有发票代码和发票号码
- 有密码区、校验码

### OFD格式

- 国家标准电子发票格式
- ZIP压缩的XML结构

---

## 项目结构

```
QingPiao/
├── Program.cs                    # 命令行入口
├── Parsers/                      # 解析层
│   ├── PdfInvoiceParser.cs
│   ├── XmlInvoiceParser.cs
│   └── OfdInvoiceParser.cs
├── Exporters/                    # 导出层
│   ├── ExcelExporter.cs
│   └── CsvExporter.cs
├── Services/                     # 业务层
│   ├── InvoiceService.cs
│   └── DatabaseService.cs
└── Utils/                        # 工具层
    ├── CompanyLibrary.cs         # 公司库 + 数据库
    ├── FileDetector.cs
    └── TaxIdValidator.cs
```

---

## 技术栈

| 组件 | 技术 |
|------|------|
| 语言 | C# (.NET 10) |
| Excel | ClosedXML |
| PDF | PdfPig |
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
