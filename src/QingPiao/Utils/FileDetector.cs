namespace QingPiao.Utils;

public enum FileType
{
    Xml,
    Pdf,
    Ofd,
    Unknown
}

public static class FileDetector
{
    private static readonly HashSet<string> XmlExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".xml"
    };

    private static readonly HashSet<string> PdfExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf"
    };

    private static readonly HashSet<string> OfdExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ofd"
    };

    public static FileType Detect(string filePath)
    {
        var extension = Path.GetExtension(filePath);

        if (XmlExtensions.Contains(extension))
            return FileType.Xml;

        if (PdfExtensions.Contains(extension))
            return FileType.Pdf;

        if (OfdExtensions.Contains(extension))
            return FileType.Ofd;

        return FileType.Unknown;
    }

    public static List<string> GetSupportedFiles(string directoryPath)
    {
        var files = new List<string>();

        if (File.Exists(directoryPath))
        {
            if (Detect(directoryPath) != FileType.Unknown)
                files.Add(directoryPath);
            return files;
        }

        if (!Directory.Exists(directoryPath))
            return files;

        var allFiles = Directory.GetFiles(directoryPath, "*.*", SearchOption.AllDirectories);
        foreach (var file in allFiles)
        {
            if (Detect(file) != FileType.Unknown)
                files.Add(file);
        }

        return files;
    }
}
