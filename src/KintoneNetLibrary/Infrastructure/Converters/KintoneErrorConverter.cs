using System.Text.Json;
using KintoneNetLibrary.Domain.Entities;

namespace KintoneNetLibrary.Infrastructure.Converters;

// コメントは日本語で記述
/// <summary>
/// KintoneのエラーレスポンスをKintoneErrorオブジェクトに変換するコンバーター
/// </summary>
public static class KintoneErrorConverter {
    /// <summary>
    /// JSON文字列をKintoneErrorオブジェクトに変換する
    /// </summary>
    /// <param name="json">Kintone APIからのエラーレスポンスのJSON文字列</param>
    /// <returns>KintoneErrorオブジェクト</returns>
    /// <exception cref="KintoneException">Kintone APIからのエラーレスポンスの解析に失敗した場合にスローされます</exception>
    public static KintoneError Parse(string json) {
        try {
            var error = JsonSerializer.Deserialize<KintoneError>(json) ?? throw new KintoneException("エラーの応答が空です。");
            if (string.IsNullOrWhiteSpace(error.Message)) {
                // 補足情報を付加して例外化
                throw new KintoneException($"エラーの応答に message が含まれていません。Response: {json}");
            }

            return error;
        } catch (JsonException ex) {
            throw new KintoneException($"エラーの応答の JSON を解析できませんでした。Response: {json}", ex);
        } catch (Exception ex) when (ex is not KintoneException) {
            throw new KintoneException($"エラーの応答の解析中に予期しないエラーが発生しました。Response: {json}", ex);
        }
    }
}
