using KintoneNetLibrary.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace KintoneNetLibrary.CodeGen.Infrastructure.Services;

/// <summary>
/// スキーマプロバイダーサービス
/// </summary>
/// <param name="metadataApi">アプリメタデータ API</param>
/// <param name="converter">メタデータコンバーター</param>
/// <param name="logger">ロガー</param>
public class SchemaProvider(IKintoneAppMetadataApi metadataApi, IMetadataConverter converter, ILogger<SchemaProvider> logger) : ISchemaProvider {
    private readonly IKintoneAppMetadataApi _metadataApi = metadataApi;
    private readonly IMetadataConverter _converter = converter;
    private readonly ILogger<SchemaProvider> _logger = logger;

    /// <summary>
    /// Kintoneアプリのスキーマ情報を取得します。
    /// </summary>
    /// <param name="domain">Kintoneのサブドメイン</param>
    /// <param name="apiToken">APIトークン</param>
    /// <param name="appId">アプリケーションのId</param>
    /// <returns>取得したスキーマ情報</returns>
    public async Task<KintoneAppSchema> GetSchemaAsync(string domain, string apiToken, int appId) {
        this._logger.LogInformation("メタデータを取得しています: AppId={AppId}", appId);

        var metadata = await this.GetMetadataAsync(domain, apiToken, appId);
        this._logger.LogInformation("メタデータを取得しました。スキーマに変換しています…");

        var schema = this._converter.Convert(metadata);
        this._logger.LogInformation("スキーマへの変換が完了しました");

        return schema;
    }

    /// <summary>
    /// Kintoneアプリのメタデータを取得します。
    /// </summary>
    /// <param name="domain">Kintoneのサブドメイン</param>
    /// <param name="apiToken">APIトークン</param>
    /// <param name="appId">アプリケーションのId</param>
    /// <returns>取得したメタデータ情報</returns>
    public async Task<KintoneAppMetadata> GetMetadataAsync(string domain, string apiToken, int appId) {
        return await this._metadataApi.GetAppMetadataAsync(domain, apiToken, appId);
    }

    /// <summary>
    /// 指定されたバックアップスキーマと現在のスキーマを比較し、差分を取得します。
    /// </summary>
    /// <param name="backupSchema">バックアップスキーマ</param>
    /// <param name="domain">Kintoneのサブドメイン</param>
    /// <param name="appId">アプリケーションのId</param>
    /// <param name="apiToken">APIトークン</param>
    /// <returns>差分情報のリスト</returns>
    public async Task<IReadOnlyList<KintoneMetadataDiff>> CompareAsync(KintoneAppMetadata backupSchema, string domain, string apiToken, int appId) {
        ArgumentNullException.ThrowIfNull(backupSchema);

        // 最新メタデータ取得
        var latest = await this.GetMetadataAsync(domain, apiToken, appId);
        var diffs = new List<KintoneMetadataDiff>();

        // -----------------------------
        // 追加されたフィールド
        // -----------------------------
        foreach (var f in latest.Fields.Where(f => backupSchema.Fields.All(pf => pf.FieldCode != f.FieldCode))) {
            diffs.Add(new KintoneMetadataDiff { DiffType = KintoneMetadataDiffTypes.Added, After = f });
        }

        // -----------------------------
        // 削除されたフィールド
        // -----------------------------
        foreach (var f in backupSchema.Fields.Where(f => latest.Fields.All(lf => lf.FieldCode != f.FieldCode))) {
            diffs.Add(new KintoneMetadataDiff { DiffType = KintoneMetadataDiffTypes.Removed, Before = f });
        }

        // -----------------------------
        // 変更されたフィールド
        // -----------------------------
        foreach (var latestField in latest.Fields) {
            var prevField = backupSchema.Fields.FirstOrDefault(pf => pf.FieldCode == latestField.FieldCode);
            if (prevField == null) { continue; }

            var changedProps = new List<string>();

            if (prevField.FieldType != latestField.FieldType) { changedProps.Add(nameof(prevField.FieldType)); }
            if (prevField.FieldLabel != latestField.FieldLabel) { changedProps.Add(nameof(prevField.FieldLabel)); }
            if (prevField.Required != latestField.Required) { changedProps.Add(nameof(prevField.Required)); }
            if (!Enumerable.SequenceEqual(prevField.Options ?? [], latestField.Options ?? [])) { changedProps.Add(nameof(prevField.Options)); }
            if (changedProps.Count > 0) {
                diffs.Add(new KintoneMetadataDiff {
                    DiffType = KintoneMetadataDiffTypes.Changed,
                    Before = prevField,
                    After = latestField,
                    ChangedProperties = changedProps,
                    BeforeRevision = backupSchema.Revision,
                    AfterRevision = latest.Revision
                });
            }
        }

        return diffs;
    }
}
