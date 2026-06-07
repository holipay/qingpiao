using QingPiao.Utils;
using Xunit;

namespace QingPiao.Tests;

public class PdfParserTests
{
    [Fact]
    public void Detect_XmlFile_ReturnsXml()
    {
        var tempFile = Path.GetTempFileName() + ".xml";
        File.WriteAllText(tempFile, "<test/>");

        try
        {
            var result = FileDetector.Detect(tempFile);
            Assert.Equal(FileType.Xml, result);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void Detect_PdfFile_ReturnsPdf()
    {
        var tempFile = Path.GetTempFileName() + ".pdf";
        File.WriteAllBytes(tempFile, new byte[] { 0x25, 0x50, 0x44, 0x46 });

        try
        {
            var result = FileDetector.Detect(tempFile);
            Assert.Equal(FileType.Pdf, result);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void Detect_UnsupportedFile_ReturnsUnknown()
    {
        var tempFile = Path.GetTempFileName() + ".txt";
        File.WriteAllText(tempFile, "test");

        try
        {
            var result = FileDetector.Detect(tempFile);
            Assert.Equal(FileType.Unknown, result);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }

    [Fact]
    public void GetSupportedFiles_DirectoryWithMixedFiles_ReturnsOnlySupported()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(tempDir);

        try
        {
            File.WriteAllText(Path.Combine(tempDir, "test1.xml"), "<test/>");
            File.WriteAllText(Path.Combine(tempDir, "test2.txt"), "test");
            File.WriteAllBytes(Path.Combine(tempDir, "test3.pdf"), new byte[] { 0x25, 0x50, 0x44, 0x46 });

            var files = FileDetector.GetSupportedFiles(tempDir);

            Assert.Equal(2, files.Count);
            Assert.Contains(files, f => f.EndsWith(".xml"));
            Assert.Contains(files, f => f.EndsWith(".pdf"));
        }
        finally
        {
            Directory.Delete(tempDir, true);
        }
    }
}
