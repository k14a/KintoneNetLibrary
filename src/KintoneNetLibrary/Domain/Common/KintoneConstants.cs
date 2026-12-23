namespace KintoneNetLibrary.Domain.Common;

/// <summary>
/// KintoneConstantsクラスは、KintoneNetLibraryで使用される定数を定義するクラスです。
/// このクラスには、Kintone APIの制限やフィールドコードの最大文字数など、Kintoneに関連する定数が含まれています。
/// </summary>
public static class KintoneConstants {
    /// <summary>
    /// Kintone APIが一度に処理可能な最大レコード数（例：100件）
    /// </summary>
    public const int KintoneLimit = 100;
    /// <summary>
    /// KintoneカーソルAPIで一度に取得可能な最大件数（例：500件）
    /// </summary>
    public const int CursorFetchLimit = 500;
    /// <summary>
    /// Kintoneデータ削除上限
    /// </summary>
    public const int KintoneDeleteLimit = 100;
    /// <summary>
    /// Kintoneのフィールドコード最大文字数
    /// </summary>
    public const int KintoneFieldCodeMaxLength = 128;
    /// <summary>
    /// Kintoneでのアップロード可能ファイルサイズ(100MB)
    /// </summary>
    public const long MaxUploadFileSize = 100 * 1024 * 1024;
    /// <summary>
    /// Kintoneでの1APIリクエストでの最大ファイルサイズ(20)
    /// </summary>
    public const int MaxUploadFileCount = 20;
    /// <summary>
    /// Kintoneの並列登録処理における最大同時実行数（例：4）
    /// </summary>
    public const int MaxConcurrentRequestCount = 4;
    /// <summary>
    /// GET で送信する検索クエリ（in 句の値部分）の URL エンコード後の最大長の目安。
    /// URL 長の上限を超えないよう、更新前の既存レコード取得などで値を分割する際に使用します。
    /// </summary>
    /// <remarks>
    /// kintone REST API の共通仕様では、リクエスト URL が 8KB を超えると「Request URL Too Large」エラーになるとされています
    /// （https://cybozu.dev/ja/kintone/docs/rest-api/overview/kintone-rest-api-overview/ の X-HTTP-Method-Override の項）。
    /// in 演算子に指定できる値の数やクエリの文字数には上限の記載がないため、URL 長を基準にしています。
    /// フィールドコード（最大 128 文字）が query と fields[] の両方に入り、すべて日本語の場合でも、
    /// URL 全体が 8KB に収まるよう余裕を持たせた値です。
    /// </remarks>
    public const int KintoneFindQueryMaxLength = 4000;
    /// <summary>
    /// レコード取得（records.json）を GET で送信する URL の最大長の目安。
    /// これを超える場合は POST に X-HTTP-Method-Override: GET を付け、パラメーターをリクエストボディで送信します。
    /// </summary>
    /// <remarks>
    /// kintone REST API の共通仕様では、リクエスト URL が 8KB を超えると「Request URL Too Large」エラーになるとされています。
    /// リクエストラインのメソッド名・HTTP バージョンや経路上の中継機器の分を見込み、余裕を持たせた値です。
    /// </remarks>
    public const int KintoneGetRequestUrlMaxLength = 7000;
    // 必要に応じてここに他の定数を追加してください
}
