using System.CommandLine;
using QingPiao.Parsers;
using QingPiao.Services;
using QingPiao.Utils;

namespace QingPiao;

public class Program
{
    private static bool _debug;

    public static async Task<int> Main(string[] args)
    {
        var rootCommand = new RootCommand("清票 — 数电票转Excel工具")
        {
            Name = "qingpiao"
        };

        // 添加子命令
        rootCommand.AddCommand(CreateParseCommand());
        rootCommand.AddCommand(CreateStatsCommand());
        rootCommand.AddCommand(CreateListCommand());
        rootCommand.AddCommand(CreateItemsCommand());
        rootCommand.AddCommand(CreateDeleteCommand());
        rootCommand.AddCommand(CreateClearCommand());
        rootCommand.AddCommand(CreateExportDbCommand());

        // 默认行为：解析文件（可选参数）
        var inputArgument = new Argument<string?>("input", () => null, "XML/PDF/OFD 文件或包含文件的目录");
        var outputOption = new Option<string>(new[] { "--output", "-o" }, () => "result.xlsx", "输出文件路径");
        var formatOption = new Option<string>(new[] { "--format", "-f" }, () => "xlsx", "输出格式：xlsx 或 csv");
        var debugOption = new Option<bool>(new[] { "--debug", "-d" }, "调试模式");
        var companyLibOption = new Option<string?>(new[] { "--company-lib", "-c" }, "公司库文件路径");
        var noDedupOption = new Option<bool>(new[] { "--no-dedup" }, "禁用查重功能");

        rootCommand.AddArgument(inputArgument);
        rootCommand.AddOption(outputOption);
        rootCommand.AddOption(formatOption);
        rootCommand.AddOption(debugOption);
        rootCommand.AddOption(companyLibOption);
        rootCommand.AddOption(noDedupOption);

        rootCommand.SetHandler(async (input, output, format, debug, companyLib, noDedup) =>
        {
            _debug = debug;
            if (string.IsNullOrEmpty(input))
            {
                // 没有输入参数时显示帮助
                Console.WriteLine("用法: qingpiao <input> [options]");
                Console.WriteLine("      qingpiao <command> [options]");
                Console.WriteLine();
                Console.WriteLine("输入: XML/PDF/OFD 文件或包含文件的目录");
                Console.WriteLine();
                Console.WriteLine("选项:");
                Console.WriteLine("  -o, --output <output>      输出文件路径 [默认: 输入目录下 result.xlsx]");
                Console.WriteLine("  -f, --format <format>      输出格式: xlsx 或 csv [默认: xlsx]");
                Console.WriteLine("  -d, --debug                调试模式");
                Console.WriteLine("  -c, --company-lib <path>   公司库文件路径");
                Console.WriteLine("  --no-dedup                 禁用查重功能");
                Console.WriteLine();
                Console.WriteLine("命令:");
                Console.WriteLine("  parse    解析发票文件");
                Console.WriteLine("  stats    显示数据库统计信息");
                Console.WriteLine("  list     列出发票记录");
                Console.WriteLine("  items    查看发票明细");
                Console.WriteLine("  delete   删除发票记录");
                Console.WriteLine("  clear    清空数据库");
                Console.WriteLine("  export-db 导出数据库到CSV");
                return;
            }
            await RunParse(input, output, format, companyLib, noDedup);
        }, inputArgument, outputOption, formatOption, debugOption, companyLibOption, noDedupOption);

        return await rootCommand.InvokeAsync(args);
    }

    #region 子命令定义

    private static Command CreateParseCommand()
    {
        var inputArgument = new Argument<string>("input", "XML/PDF/OFD 文件或包含文件的目录");
        var outputOption = new Option<string>(new[] { "--output", "-o" }, () => "result.xlsx", "输出文件路径");
        var formatOption = new Option<string>(new[] { "--format", "-f" }, () => "xlsx", "输出格式：xlsx 或 csv");
        var debugOption = new Option<bool>(new[] { "--debug", "-d" }, "调试模式");
        var companyLibOption = new Option<string?>(new[] { "--company-lib", "-c" }, "公司库文件路径");
        var noDedupOption = new Option<bool>(new[] { "--no-dedup" }, "禁用查重功能");

        var command = new Command("parse", "解析发票文件")
        {
            inputArgument, outputOption, formatOption, debugOption, companyLibOption, noDedupOption
        };

        command.SetHandler(async (input, output, format, debug, companyLib, noDedup) =>
        {
            _debug = debug;
            await RunParse(input, output, format, companyLib, noDedup);
        }, inputArgument, outputOption, formatOption, debugOption, companyLibOption, noDedupOption);

        return command;
    }

    private static Command CreateStatsCommand()
    {
        var command = new Command("stats", "显示数据库统计信息");

        command.SetHandler(() =>
        {
            var dbService = CreateDatabaseService();
            dbService.ShowStats();
        });

        return command;
    }

    private static Command CreateListCommand()
    {
        var limitOption = new Option<int>(new[] { "--limit", "-n" }, () => 20, "显示数量");

        var command = new Command("list", "列出发票记录")
        {
            limitOption
        };

        command.SetHandler((limit) =>
        {
            var dbService = CreateDatabaseService();
            dbService.ListInvoices(limit);
        }, limitOption);

        return command;
    }

    private static Command CreateItemsCommand()
    {
        var invoiceArgument = new Argument<string>("invoice-number", "发票号码");

        var command = new Command("items", "查看发票明细")
        {
            invoiceArgument
        };

        command.SetHandler((invoiceNumber) =>
        {
            var dbService = CreateDatabaseService();
            dbService.ShowItems(invoiceNumber);
        }, invoiceArgument);

        return command;
    }

    private static Command CreateDeleteCommand()
    {
        var invoiceArgument = new Argument<string>("invoice-number", "发票号码");

        var command = new Command("delete", "删除发票记录")
        {
            invoiceArgument
        };

        command.SetHandler((invoiceNumber) =>
        {
            var dbService = CreateDatabaseService();
            dbService.DeleteInvoice(invoiceNumber);
        }, invoiceArgument);

        return command;
    }

    private static Command CreateClearCommand()
    {
        var confirmOption = new Option<bool>(new[] { "--yes", "-y" }, "跳过确认");

        var command = new Command("clear", "清空数据库")
        {
            confirmOption
        };

        command.SetHandler((confirm) =>
        {
            var dbService = CreateDatabaseService();
            dbService.ClearDatabase(confirm);
        }, confirmOption);

        return command;
    }

    private static Command CreateExportDbCommand()
    {
        var outputArgument = new Argument<string>("output", "输出文件路径");

        var command = new Command("export-db", "导出数据库到CSV")
        {
            outputArgument
        };

        command.SetHandler((output) =>
        {
            var dbService = CreateDatabaseService();
            dbService.ExportDatabase(output);
        }, outputArgument);

        return command;
    }

    #endregion

    #region 业务逻辑

    /// <summary>
    /// 获取数据目录（程序目录）
    /// </summary>
    private static string GetDataDirectory()
    {
        // 使用程序目录，便于备份和迁移
        var dataDir = AppContext.BaseDirectory;
        return dataDir;
    }

    private static DatabaseService CreateDatabaseService()
    {
        var companyLib = InitCompanyLibrary(null);
        return new DatabaseService(companyLib!);
    }

    private static async Task RunParse(string input, string output, string format, string? companyLib, bool noDedup)
    {
        // 校验 format 参数
        if (!format.Equals("xlsx", StringComparison.OrdinalIgnoreCase) &&
            !format.Equals("csv", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"  ❌ 不支持的输出格式: {format}，仅支持 xlsx 或 csv");
            return;
        }

        // 初始化公司库（包含发票数据库）
        var companyLibrary = InitCompanyLibrary(companyLib);
        if (companyLibrary == null)
        {
            Console.WriteLine("  ❌ 无法初始化数据库");
            return;
        }

        // 创建服务
        var service = new InvoiceService(companyLibrary, _debug);

        Console.WriteLine($"  已加载发票记录: {service.InvoiceCount} 条");

        await ProcessFiles(input, output, format, service);
    }

    private static CompanyLibrary? InitCompanyLibrary(string? customPath)
    {
        try
        {
            CompanyLibrary companyLib;

            if (!string.IsNullOrEmpty(customPath))
            {
                companyLib = LoadCompanyLibrary(customPath);
            }
            else
            {
                // 数据文件存放在 data 子目录，避免与运行时文件混杂
                var dataDir = Path.Combine(AppContext.BaseDirectory, "data");
                if (!Directory.Exists(dataDir))
                    Directory.CreateDirectory(dataDir);

                var defaultDbPath = Path.Combine(dataDir, "companies.db");
                var defaultJsonPath = Path.Combine(dataDir, "companies.json");
                var defaultCsvPath = Path.Combine(dataDir, "companies.csv");

                // 兼容旧路径：如果 data 目录下没有，但旧路径有，迁移过来
                var oldDbPath = Path.Combine(AppContext.BaseDirectory, "companies.db");
                var oldJsonPath = Path.Combine(AppContext.BaseDirectory, "companies.json");
                var oldCsvPath = Path.Combine(AppContext.BaseDirectory, "companies.csv");

                if (File.Exists(defaultDbPath))
                    companyLib = new CompanyLibrary(defaultDbPath);
                else if (File.Exists(defaultJsonPath))
                {
                    CompanyLibrary.MigrateFromJson(defaultJsonPath, defaultDbPath);
                    companyLib = new CompanyLibrary(defaultDbPath);
                }
                else if (File.Exists(defaultCsvPath))
                {
                    CompanyLibrary.MigrateFromCsv(defaultCsvPath, defaultDbPath);
                    companyLib = new CompanyLibrary(defaultDbPath);
                }
                else if (File.Exists(oldDbPath))
                {
                    // 迁移旧数据库到 data 目录
                    File.Move(oldDbPath, defaultDbPath);
                    companyLib = new CompanyLibrary(defaultDbPath);
                }
                else if (File.Exists(oldJsonPath))
                {
                    CompanyLibrary.MigrateFromJson(oldJsonPath, defaultDbPath);
                    companyLib = new CompanyLibrary(defaultDbPath);
                }
                else if (File.Exists(oldCsvPath))
                {
                    CompanyLibrary.MigrateFromCsv(oldCsvPath, defaultDbPath);
                    companyLib = new CompanyLibrary(defaultDbPath);
                }
                else
                    companyLib = new CompanyLibrary(defaultDbPath);
            }

            // 加载默认行政区划数据
            companyLib.LoadDefaultRegionData();

            Console.WriteLine($"  已加载公司库: {companyLib.Count} 家公司");
            return companyLib;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  ⚠️ 公司库加载失败: {ex.Message}，将不使用公司库");
            return null;
        }
    }

    private static CompanyLibrary LoadCompanyLibrary(string path)
    {
        var ext = Path.GetExtension(path).ToLower();

        if (ext == ".db" || ext == ".sqlite")
            return new CompanyLibrary(path);
        else if (ext == ".json")
        {
            var dbPath = Path.ChangeExtension(path, ".db");
            CompanyLibrary.MigrateFromJson(path, dbPath);
            return new CompanyLibrary(dbPath);
        }
        else if (ext == ".csv")
        {
            var dbPath = Path.ChangeExtension(path, ".db");
            CompanyLibrary.MigrateFromCsv(path, dbPath);
            return new CompanyLibrary(dbPath);
        }

        return new CompanyLibrary(path);
    }

    private static async Task ProcessFiles(string inputPath, string outputPath, string format, InvoiceService service)
    {
        Console.WriteLine();
        Console.WriteLine("  清票 — 数电票转Excel工具");
        Console.WriteLine();

        // 校验输入路径
        if (!File.Exists(inputPath) && !Directory.Exists(inputPath))
        {
            Console.WriteLine($"  ❌ 路径不存在: {inputPath}");
            return;
        }

        var files = FileDetector.GetSupportedFiles(inputPath);

        if (files.Count == 0)
        {
            Console.WriteLine("  未找到支持的文件（XML/PDF/OFD）");
            return;
        }

        // 如果输出路径是相对路径，解析到输入文件所在目录
        if (!Path.IsPathRooted(outputPath))
        {
            var inputDir = File.Exists(inputPath)
                ? Path.GetDirectoryName(Path.GetFullPath(inputPath)) ?? ""
                : Path.GetFullPath(inputPath);
            outputPath = Path.Combine(inputDir, outputPath);
        }

        Console.WriteLine($"  发现 {files.Count} 个文件");
        Console.WriteLine();

        var (successInvoices, duplicateInvoices, manualItems) = service.ProcessFiles(files);

        Console.WriteLine();
        Console.WriteLine($"  自动解析：{successInvoices.Count} 个");
        if (duplicateInvoices.Count > 0)
            Console.WriteLine($"  重复发票：{duplicateInvoices.Count} 个");
        Console.WriteLine($"  待人工处理：{manualItems.Count} 个");

        var allInvoices = new List<Invoice>(successInvoices);
        allInvoices.AddRange(duplicateInvoices);

        service.ExportResults(allInvoices, manualItems, outputPath, format);

        await Task.CompletedTask;
    }

    #endregion
}
