using System.Text.RegularExpressions;

namespace QingPiao.Utils;

/// <summary>
/// 税号/身份证号码校验工具
/// </summary>
public static partial class TaxIdValidator
{
    /// <summary>
    /// 校验结果
    /// </summary>
    public record ValidationResult
    {
        public bool IsValid { get; init; }
        public string IdType { get; init; } = ""; // "企业税号", "身份证号", "未知"
        public string? ErrorMessage { get; init; }
    }

    /// <summary>
    /// 校验税号或身份证号码
    /// </summary>
    public static ValidationResult Validate(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return new ValidationResult { IsValid = false, IdType = "未知", ErrorMessage = "号码为空" };

        id = id.Trim();

        // 尝试校验企业税号
        if (IsCompanyId(id))
            return ValidateCompanyId(id);

        // 尝试校验身份证号
        if (IsPersonalId(id))
            return ValidatePersonalId(id);

        return new ValidationResult { IsValid = false, IdType = "未知", ErrorMessage = "格式不匹配" };
    }

    /// <summary>
    /// 判断是否可能是企业税号（15位或18位）
    /// </summary>
    public static bool IsCompanyId(string id)
    {
        // 18位：统一社会信用代码（包含字母）或纯数字税号
        if (id.Length == 18)
            return true;
        
        // 15位：旧版企业税号（纯数字）
        if (id.Length == 15 && id.All(char.IsDigit))
            return true;

        return false;
    }

    /// <summary>
    /// 判断是否可能是身份证号（18位，以数字为主）
    /// </summary>
    public static bool IsPersonalId(string id)
    {
        if (id.Length != 18)
            return false;

        // 前17位必须是数字，最后一位可以是数字或X
        return PersonalIdPattern().IsMatch(id);
    }

    /// <summary>
    /// 校验企业税号
    /// </summary>
    private static ValidationResult ValidateCompanyId(string id)
    {
        // 15位旧版税号（纯数字）
        if (id.Length == 15 && id.All(char.IsDigit))
        {
            return new ValidationResult { IsValid = true, IdType = "企业税号" };
        }

        // 18位统一社会信用代码（包含字母）
        if (id.Length == 18 && id.Any(c => char.IsLetter(c)))
        {
            // 格式：2位登记管理部门 + 6位行政区划码 + 9位组织机构码 + 1位校验码
            
            // 第1位：登记管理部门代码
            char deptCode = id[0];
            if (!"123456789AN".Contains(deptCode))
                return new ValidationResult { IsValid = false, IdType = "企业税号", ErrorMessage = $"登记管理部门代码无效: {deptCode}" };

            // 第2位：机构类型代码
            char orgCode = id[1];
            if (!"123456789ABCDEFGHJKLMNPQRTUWXY".Contains(orgCode))
                return new ValidationResult { IsValid = false, IdType = "企业税号", ErrorMessage = $"机构类型代码无效: {orgCode}" };

            // 第3-8位：行政区划码（6位数字）
            string regionCode = id.Substring(2, 6);
            if (!RegionCodePattern().IsMatch(regionCode))
                return new ValidationResult { IsValid = false, IdType = "企业税号", ErrorMessage = $"行政区划码无效: {regionCode}" };

            // 第9-17位：组织机构代码（9位，包含数字和字母）
            string orgId = id.Substring(8, 9);
            if (!OrgIdPattern().IsMatch(orgId))
                return new ValidationResult { IsValid = false, IdType = "企业税号", ErrorMessage = $"组织机构代码无效: {orgId}" };

            // 第18位：校验码
            if (!ValidateCompanyIdCheckDigit(id))
                return new ValidationResult { IsValid = false, IdType = "企业税号", ErrorMessage = "校验码错误" };

            return new ValidationResult { IsValid = true, IdType = "企业税号" };
        }

        // 18位纯数字税号（旧版格式）
        if (id.Length == 18 && id.All(char.IsDigit))
        {
            return new ValidationResult { IsValid = true, IdType = "企业税号" };
        }

        return new ValidationResult { IsValid = false, IdType = "企业税号", ErrorMessage = "格式不匹配" };
    }

    /// <summary>
    /// 校验企业税号校验码
    /// 算法：MOD 31
    /// </summary>
    private static bool ValidateCompanyIdCheckDigit(string id)
    {
        // 字符映射表
        string chars = "0123456789ABCDEFGHJKLMNPQRTUWXY";
        int[] weights = [1, 3, 9, 27, 19, 26, 16, 17, 20, 29, 25, 13, 8, 24, 10, 30, 28];

        int sum = 0;
        for (int i = 0; i < 17; i++)
        {
            int index = chars.IndexOf(id[i]);
            if (index < 0)
                return false;
            sum += index * weights[i];
        }

        int checkIndex = (31 - sum % 31) % 31;
        char expectedCheckChar = chars[checkIndex];

        return id[17] == expectedCheckChar;
    }

    /// <summary>
    /// 校验身份证号码
    /// </summary>
    private static ValidationResult ValidatePersonalId(string id)
    {
        // 校验出生日期
        string birthDate = id.Substring(6, 8);
        if (!DateTime.TryParseExact(birthDate, "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out _))
            return new ValidationResult { IsValid = false, IdType = "身份证号", ErrorMessage = $"出生日期无效: {birthDate}" };

        // 校验地区码（前6位）
        string regionCode = id.Substring(0, 6);
        if (!RegionCodePattern().IsMatch(regionCode))
            return new ValidationResult { IsValid = false, IdType = "身份证号", ErrorMessage = $"地区码无效: {regionCode}" };

        // 校验校验码
        if (!ValidatePersonalIdCheckDigit(id))
            return new ValidationResult { IsValid = false, IdType = "身份证号", ErrorMessage = "校验码错误" };

        return new ValidationResult { IsValid = true, IdType = "身份证号" };
    }

    /// <summary>
    /// 校验身份证校验码
    /// 算法：加权求和 mod 11
    /// </summary>
    private static bool ValidatePersonalIdCheckDigit(string id)
    {
        int[] weights = [7, 9, 10, 5, 8, 4, 2, 1, 6, 3, 7, 9, 10, 5, 8, 4, 2];
        char[] checkChars = ['1', '0', 'X', '9', '8', '7', '6', '5', '4', '3', '2'];

        int sum = 0;
        for (int i = 0; i < 17; i++)
        {
            if (!char.IsDigit(id[i]))
                return false;
            sum += (id[i] - '0') * weights[i];
        }

        char expectedCheckChar = checkChars[sum % 11];
        return char.ToUpper(id[17]) == expectedCheckChar;
    }

    [GeneratedRegex(@"[A-Za-z]")]
    private static partial Regex CompanyIdPattern();

    [GeneratedRegex(@"^\d{17}[\dXx]$")]
    private static partial Regex PersonalIdPattern();

    [GeneratedRegex(@"^\d{6}$")]
    private static partial Regex RegionCodePattern();

    [GeneratedRegex(@"^[\dA-Za-z]{9}$")]
    private static partial Regex OrgIdPattern();
}
