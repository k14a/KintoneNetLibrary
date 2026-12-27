using System.Text.Json;

namespace KintoneNetLibrary.Infrastructure.Converters;

/// <summary>
/// Kintone用のJsonSerializerOptionsを提供するクラス
/// </summary>
/// <remarks>
/// <see cref="KintoneRecordConverter{T}"/> のための設定です。
/// それ以外の処理では、ライブラリ全体の既定の設定である <see cref="Domain.Common.DefaultJsonOptions"/> を使用します。
/// </remarks>
public static class KintoneJsonOptions {
    private static readonly JsonSerializerOptions _defaultOptions;

    /// <summary>
    /// 静的コンストラクタでデフォルトのJsonSerializerOptionsを初期化
    /// </summary>
    static KintoneJsonOptions() {
        _defaultOptions = Create();
        _defaultOptions.Converters.Add(new TimeOnlyJsonConverter());
    }

    /// <summary>
    /// デフォルトのJsonSerializerOptionsを取得
    /// </summary>
    public static JsonSerializerOptions Default => _defaultOptions;

    /// <summary>
    /// カスタムのJsonSerializerOptionsを作成
    /// </summary>
    /// <param name="baseOptions">ベースとなるJsonSerializerOptions</param>
    /// <returns>作成されたJsonSerializerOptions</returns>
    public static JsonSerializerOptions Create(JsonSerializerOptions? baseOptions = null) {
        var options = baseOptions ?? new JsonSerializerOptions {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false
        };
        return options;
    }
}
