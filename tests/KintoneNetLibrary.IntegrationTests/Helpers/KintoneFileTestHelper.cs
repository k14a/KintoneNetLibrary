using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ClosedXML.Excel;

namespace KintoneNetLibrary.IntegrationTests.Helpers;

/// <summary>
/// テスト用のファイルを作成するためのヘルパークラス。
/// </summary>
public static class KintoneFileTestHelper {
    /// <summary>
    /// 文字列のSHA-256ハッシュを計算します。ファイルの内容が正しく保存されているかを検証するために使用します。
    /// </summary>
    /// <param name="data">ハッシュを計算する文字列</param>
    /// <returns>計算されたSHA-256ハッシュの16進数文字列</returns>
    public static string ComputeSha256Hash(string data) {
        var encoding = Encoding.GetEncoding("UTF-8");
        return ComputeSha256Hash(encoding.GetBytes(data));
    }

    /// <summary>
    /// バイト配列のSHA-256ハッシュを計算します。ファイルの内容が正しく保存されているかを検証するために使用します。
    /// </summary>
    /// <param name="data">ハッシュを計算するバイト配列</param>
    /// <returns>計算されたSHA-256ハッシュの16進数文字列</returns>
    public static string ComputeSha256Hash(byte[] data) {
        var hashBytes = SHA256.HashData(data);
        return Convert.ToHexStringLower(hashBytes);
    }

    /// <summary>
    /// テスト用のPDFファイルを作成します。内容は非常にシンプルで、"Hello PDF"というテキストが含まれています。ファイルの内容が正しく保存されているかを検証するために使用します。
    /// </summary>
    /// <returns>作成されたPDFファイルのパス</returns>
    public static string CreateSamplePdfFile() {
        var filePath = "Files/sample.pdf";
        Directory.CreateDirectory("Files");

        if (File.Exists(filePath)) {
            return filePath;
        }

        using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write);
        using var writer = new StreamWriter(fs, Encoding.ASCII);
        writer.WriteLine("%PDF-1.1");
        writer.WriteLine("1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj");
        writer.WriteLine("2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj");
        writer.WriteLine("3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 300 144] /Contents 4 0 R >> endobj");
        writer.WriteLine("4 0 obj << /Length 44 >> stream");
        writer.WriteLine("BT /F1 24 Tf 100 100 Td (Hello PDF) Tj ET");
        writer.WriteLine("endstream endobj");
        writer.WriteLine("xref 0 5");
        writer.WriteLine("0000000000 65535 f ");
        writer.WriteLine("0000000010 00000 n ");
        writer.WriteLine("0000000060 00000 n ");
        writer.WriteLine("0000000117 00000 n ");
        writer.WriteLine("0000000220 00000 n ");
        writer.WriteLine("trailer << /Size 5 /Root 1 0 R >>");
        writer.WriteLine("startxref");
        writer.WriteLine("320");
        writer.WriteLine("%%EOF");
        writer.Flush();

        return filePath;
    }

    /// <summary>
    /// テスト用のCSVファイルを作成します。内容は非常にシンプルで、3行のデータが含まれています。ファイルの内容が正しく保存されているかを検証するために使用します。
    /// </summary>
    /// <returns>作成されたCSVファイルのパス</returns>
    public static string CreateSampleCsvFile() {
        var filePath = "Files/sample.csv";
        Directory.CreateDirectory("Files");

        if (File.Exists(filePath)) {
            return filePath;
        }

        var lines = new List<string>
        {
        "Id,Name,Price",
        "1,Book A,1200",
        "2,Book B,1500",
        "3,Notebook,800"
    };

        File.WriteAllLines(filePath, lines, Encoding.UTF8);
        return filePath;
    }

    /// <summary>
    /// テスト用のPNGファイルを作成します。内容は非常にシンプルで、白い背景の中央に黒い四角形が描かれています。ファイルの内容が正しく保存されているかを検証するために使用します。
    /// </summary>
    /// <remarks>
    /// 外部ライブラリに依存しないよう、PNG の仕様（RFC 2083）に沿って 8bit RGB の画像を直接書き出します。
    /// </remarks>
    /// <returns>作成されたPNGファイルのパス</returns>
    public static string CreateSamplePngFile() {
        var filePath = "Files/sample.png";
        Directory.CreateDirectory("Files");

        if (File.Exists(filePath)) {
            return filePath;
        }

        const int width = 200;
        const int height = 100;

        // 各行の先頭にフィルタタイプ（0: None）を置き、続けて RGB の画素を並べる
        var rowLength = 1 + (width * 3);
        var raw = new byte[rowLength * height];
        for (var y = 0; y < height; y++) {
            for (var x = 0; x < width; x++) {
                var isRectangle = x >= 50 && x < 150 && y >= 25 && y < 75;
                var value = isRectangle ? (byte)0x00 : (byte)0xFF;
                var offset = (y * rowLength) + 1 + (x * 3);
                raw[offset] = value;
                raw[offset + 1] = value;
                raw[offset + 2] = value;
            }
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true)) {
            zlib.Write(raw);
        }

        // IHDR: 幅・高さ・ビット深度 8・カラータイプ 2（RGB）・圧縮/フィルタ/インターレース方式 0
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), height);
        header[8] = 8;
        header[9] = 2;

        using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write);
        fs.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WritePngChunk(fs, "IHDR", header);
        WritePngChunk(fs, "IDAT", compressed.ToArray());
        WritePngChunk(fs, "IEND", []);

        return filePath;
    }

    /// <summary>
    /// PNG のチャンク（長さ・タイプ・データ・CRC）を書き出します。
    /// </summary>
    /// <param name="stream">書き出し先のストリーム</param>
    /// <param name="type">チャンクタイプ（4 文字の ASCII）</param>
    /// <param name="data">チャンクデータ</param>
    private static void WritePngChunk(Stream stream, string type, byte[] data) {
        var buffer = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buffer, data.Length);
        stream.Write(buffer);

        // CRC はチャンクタイプとデータを対象に計算する
        var typeAndData = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, typeAndData);
        data.CopyTo(typeAndData, 4);
        stream.Write(typeAndData);

        BinaryPrimitives.WriteUInt32BigEndian(buffer, ComputeCrc32(typeAndData));
        stream.Write(buffer);
    }

    /// <summary>
    /// PNG のチャンクで使用する CRC-32（多項式 0xEDB88320）を計算します。
    /// </summary>
    /// <param name="data">計算対象のバイト列</param>
    /// <returns>計算された CRC-32</returns>
    private static uint ComputeCrc32(byte[] data) {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data) {
            crc ^= b;
            for (var i = 0; i < 8; i++) {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFFu;
    }

    /// <summary>
    /// テスト用のExcelファイルを作成します。内容は非常にシンプルで、3行のデータが含まれています。ファイルの内容が正しく保存されているかを検証するために使用します。
    /// </summary>
    /// <returns>作成されたExcelファイルのパス</returns>
    public static string CreateSampleExcelFile() {
        var filePath = "Files/sample.xlsx";
        Directory.CreateDirectory("Files");

        if (File.Exists(filePath)) {
            return filePath;
        }

        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Sheet1");

        worksheet.Cell(1, 1).Value = "Id";
        worksheet.Cell(1, 2).Value = "Name";
        worksheet.Cell(1, 3).Value = "Price";

        worksheet.Cell(2, 1).Value = 1;
        worksheet.Cell(2, 2).Value = "Book A";
        worksheet.Cell(2, 3).Value = 1200;

        worksheet.Cell(3, 1).Value = 2;
        worksheet.Cell(3, 2).Value = "Book B";
        worksheet.Cell(3, 3).Value = 1500;

        worksheet.Cell(4, 1).Value = 3;
        worksheet.Cell(4, 2).Value = "Notebook";
        worksheet.Cell(4, 3).Value = 800;

        workbook.SaveAs(filePath);

        return filePath;
    }

    /// <summary>
    /// テスト用のテキストファイルを作成します。内容は非常にシンプルで、"This is a sample text file for upload/download test."というテキストが含まれています。ファイルの内容が正しく保存されているかを検証するために使用します。
    /// </summary>
    /// <returns>作成されたテキストファイルのパス</returns>
    public static string CreateSampleTxtFile() {
        var filePath = "Files/sample.txt";
        Directory.CreateDirectory("Files");

        if (File.Exists(filePath)) {
            return filePath;
        }

        var content = "This is a sample text file for upload/download test.";
        var utf8WithoutBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        File.WriteAllText(filePath, content, utf8WithoutBom);

        return filePath;
    }

    /// <summary>
    /// テスト用のZIPファイルを作成します。内容は非常にシンプルで、1つのテキストファイルが含まれています。ファイルの内容が正しく保存されているかを検証するために使用します。
    /// </summary>
    /// <returns>作成されたZIPファイルのパス</returns>
    public static string CreateSampleZipFile() {
        var filePath = "Files/sample.zip";
        Directory.CreateDirectory("Files");

        if (File.Exists(filePath)) {
            return filePath;
        }

        // 一時ディレクトリを作って中にテキストファイルを作成
        var tempDir = Path.Combine("Files", "temp_zip");
        if (Directory.Exists(tempDir)) {
            Directory.Delete(tempDir, true);
        }
        Directory.CreateDirectory(tempDir);

        var textFilePath = Path.Combine(tempDir, "test.txt");
        File.WriteAllText(textFilePath, "This is a test inside the ZIP file.", Encoding.UTF8);

        // ZIPファイル作成
        ZipFile.CreateFromDirectory(tempDir, filePath);

        // 一時ディレクトリ削除
        Directory.Delete(tempDir, true);

        return filePath;
    }

}
