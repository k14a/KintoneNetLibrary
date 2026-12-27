using System.Text.Json;

namespace KintoneNetLibrary.Utils;

// コメントは日本語で記述
/// <summary>
/// JsonSerializerOptionsのユーティリティクラス
/// </summary>
public static class JsonOptionsUtil {
    /// <summary>
    /// JsonSerializerOptionsをクローンする
    /// </summary>
    /// <param name="source">クローン元のJsonSerializerOptions</param>
    /// <param name="writeIndented">インデントを有効にするかどうか</param>
    /// <returns>クローンされたJsonSerializerOptions</returns>
    public static JsonSerializerOptions Clone(JsonSerializerOptions source, bool writeIndented = false) {
        return new JsonSerializerOptions(source) { WriteIndented = writeIndented };
    }
}
