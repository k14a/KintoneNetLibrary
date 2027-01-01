using System.Text.Json;
using System.Text.Json.Nodes;
using KintoneNetLibrary.Application.Interfaces;
using KintoneNetLibrary.Backup.Application.DTOs;
using KintoneNetLibrary.Backup.Application.Interfaces;
using KintoneNetLibrary.Backup.Domain.Enums;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Converters;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Interfaces;
using KintoneNetLibrary.Infrastructure.Helpers;
using Microsoft.Extensions.Logging;
using static KintoneNetLibrary.Domain.Common.KintoneConstants;

namespace KintoneNetLibrary.Backup.Infrastructure.Services;

/// <summary>
/// バックアップデータから Kintone アプリにレコードをリストアするサービスクラスです。
/// </summary>
/// <param name="schemaProvider">スキーマプロバイダー</param>
/// <param name="accessFactory">Kintoneアクセスファクトリー</param>
/// <param name="metadataApi">アプリメタデータ API</param>
/// <param name="apiFactory">Kintone API ファクトリー</param>
/// <param name="logger">ロガー</param>
public sealed class RestoreService(
    ISchemaProvider schemaProvider,
    IKintoneAccessFactory accessFactory,
    IKintoneAppMetadataApi metadataApi,
    IKintoneApiFactory apiFactory,
    ILogger<RestoreService>? logger = null) : IRestoreService {

    private IKintoneApi? _api;
    private readonly IKintoneAccessFactory _accessFactory = accessFactory;
    private readonly ISchemaProvider _schemaProvider = schemaProvider;
    private readonly IKintoneAppMetadataApi _metadataApi = metadataApi;
    private readonly IKintoneApiFactory _apiFactory = apiFactory;
    private readonly ILogger? _logger = logger;
    private static readonly HashSet<string> _readonlyFieldTypes = [
        "CREATOR",
        "MODIFIER",
        "CREATED_TIME",
        "UPDATED_TIME",
        "RECORD_NUMBER",
        "REFERENCE_TABLE",
        "LOOKUP",
    ];

    private RestoreOptions? _options;
    private RestoreOptions Options => this._options
        ?? throw new InvalidOperationException($"{nameof(RunRestoreAsync)} を先に呼び出してください。");

    /// <summary>
    /// リストアを実行します
    /// </summary>
    /// <param name="options">リストアオプション</param>
    /// <returns>リストア結果</returns>
    /// <exception cref="NotSupportedException">サポートされていない操作が指定された場合にスローされます。</exception>
    public async Task<RestoreResult> RunRestoreAsync(RestoreOptions options) {
        this._options = options;
        this._logger?.LogInformation("リストア 開始: App={App}", this.Options.AppId);
        this.EnsureApiInitialized();

        var result = new RestoreResult();
        try {
            // 0) DryRun モード確認
            if (this.Options.DryRun) {
                this._logger?.LogWarning("DryRun モードで実行します。Kintone への書き込みは行われません。");
            }

            // 1) バックアップディレクトリ検証
            var manifest = await this.LoadManifestAsync();
            var schema = await this.LoadFieldSchemaAsync();
            this.ValidateBackupDirectory(manifest);

            // 2) スキーマ検証（Force=false の場合）
            if (!this.Options.Force) {
                await this.ValidateSchemaAsync(schema);
            }

            // リストアの途中で止まらないように、レコードの削除や書き込みの前に添付ファイルとルックアップを確認する
            var partFiles = this.GetPartFiles(manifest.PartFiles).ToList();
            await this.ValidateAttachmentFilesAsync(partFiles);
            await this.ValidateLookupsAsync(partFiles);

            // 検証だけの場合は、レコードの削除や書き込みの前に終了する
            if (this.Options.ValidateOnly) {
                this._logger?.LogInformation("ValidateOnly が指定されているため、検証だけで終了します。");
                return result;
            }

            // 3) RestoreMode に応じた前処理
            if (this.Options.Mode == RestoreMode.FullReplace) {
                await this.DeleteAllRecordsAsync(result);
            }

            // Merge / Upsert では、書き込む前の時点でリストア先に存在するレコードを基準にする
            var existingIds = this.Options.Mode is RestoreMode.Merge or RestoreMode.Upsert
                ? await this.LoadExistingIdsAsync()
                : [];

            // 4) data/part-xxxx.json を順次読み込み、レコード復元
            int partIndex = 1;

            foreach (var partFile in partFiles) {
                this._logger?.LogInformation("パート {Index}/{Total} を処理中: {File}",
                    partIndex, manifest.Parts, partFile);

                var records = await this.LoadPartRecordsAsync(partFile);

                if (this.Options.Mode == RestoreMode.Merge) {
                    // 既存レコードは変更しないため、添付ファイルの処理より前に除く
                    records = records.Where(record => !IsExisting(record, existingIds)).ToList();
                    this._logger?.LogInformation("既存レコードを除いた件数 = {Count}", records.Count);
                }

                // 添付ファイルの処理
                records = await this.ReplaceFileKeysAsync(records, result, existingIds);

                await this.RestoreRecordsAsync(records, result, existingIds);

                partIndex++;
            }

            // 5) 結果を返す
            result.Success = true;
            return result;

        } catch (Exception ex) {
            this._logger?.LogError(ex, "リストア中にエラーが発生しました");
            result.Success = false;
            result.Errors.Add(ex.Message);
            return result;

        } finally {
            this._logger?.LogInformation("リストア 完了");
        }
    }

    /// <summary>
    /// Kintone API の初期化を行います
    /// </summary>
    private void EnsureApiInitialized() {
        if (this._api != null) { return; }
        var access = new ApiTokenAccess(this.Options.SubDomain, this.Options.ApiToken);

        this._api = this._apiFactory.Create(access, this.Options.AppId);
    }

    /// <summary>
    /// manifest.json を読み込みます
    /// </summary>
    /// <returns>バックアップマニフェスト</returns>
    /// <exception cref="FileNotFoundException">manifest.json が見つからない場合にスローされます</exception>
    /// <exception cref="InvalidOperationException">manifest.json の読み込みに失敗した場合にスローされます</exception>
    private async Task<BackupManifest> LoadManifestAsync() {
        var path = Path.Combine(this.Options.BackupRootPath.FullName, "manifest.json");

        if (!File.Exists(path)) {
            throw new FileNotFoundException($"manifest.json が見つかりません: {path}");
        }

        using var stream = File.OpenRead(path);
        var manifest = await JsonSerializer.DeserializeAsync<BackupManifest>(
            stream,
            new JsonSerializerOptions {
                PropertyNameCaseInsensitive = true
            }
        ) ?? throw new InvalidOperationException("manifest.json の読み込みに失敗しました。");

        this._logger?.LogInformation(
            "manifest.json 読み込み完了: Records={RecordCount}, Parts={Parts}, SplitSize={SplitSize}",
            manifest.RecordCount,
            manifest.Parts,
            manifest.SplitSize
        );

        return manifest;
    }

    /// <summary>
    /// fields.json を読み込みます
    /// </summary>
    /// <returns>フィールドスキーマの JSON ノード</returns>
    /// <exception cref="FileNotFoundException">fields.json が見つからない場合にスローされます</exception>
    /// <exception cref="InvalidOperationException">fields.json の読み込みに失敗した場合にスローされます</exception>
    private async Task<JsonNode> LoadFieldSchemaAsync() {
        var path = Path.Combine(this.Options.BackupRootPath.FullName, "fields.json");
        if (!File.Exists(path)) {
            throw new FileNotFoundException("fields.json が見つかりません。", path);
        }
        var json = await File.ReadAllTextAsync(path);
        return JsonNode.Parse(json)!;
    }

    /// <summary>
    /// バックアップデータを読み込みます
    /// </summary>
    /// <param name="partFiles">分割ファイルのリスト</param>
    /// <returns>分割ファイルのパスの列挙</returns>
    /// <exception cref="FileNotFoundException">バックアップデータファイルが見つからない場合にスローされます</exception>
    private IEnumerable<string> GetPartFiles(IList<string> partFiles) {
        var dataDir = Path.Combine(this.Options.BackupRootPath.FullName, "data");

        foreach (var fileName in partFiles) {
            var fullPath = Path.Combine(dataDir, fileName);

            if (!File.Exists(fullPath)) {
                throw new FileNotFoundException($"バックアップデータファイルが見つかりません: {fullPath}");
            }

            yield return fullPath;
        }
    }

    /// <summary>
    /// 分割ファイルからレコードデータを読み込みます
    /// </summary>
    /// <param name="partFilePath">分割ファイルのパス</param>
    /// <returns>レコードデータのリスト</returns>
    /// <exception cref="FileNotFoundException">分割ファイルが見つからない場合にスローされます</exception>
    /// <exception cref="InvalidOperationException">分割ファイルの読み込みに失敗した場合にスローされます</exception>
    private async Task<List<JsonNode>> LoadPartRecordsAsync(string partFilePath) {
        if (!File.Exists(partFilePath)) {
            throw new FileNotFoundException($"分割ファイルが見つかりません: {partFilePath}");
        }

        using var stream = File.OpenRead(partFilePath);
        var doc = await JsonNode.ParseAsync(stream) ?? throw new InvalidOperationException($"分割ファイルの JSON パースに失敗しました: {partFilePath}");
        var recordsNode = (doc["records"]?.AsArray()) ?? throw new InvalidOperationException($"records 配列が存在しません: {partFilePath}");
        var list = new List<JsonNode>(recordsNode.Count);

        foreach (var record in recordsNode) {
            if (record is null) {
                continue;
            }

            // JsonNode をそのまま保持（fileKey 差し替えで編集可能）
            list.Add(record.DeepClone());
        }

        return list;
    }

    /// <summary>
    /// 添付ファイルの fileKey を置換します
    /// </summary>
    /// <param name="records">レコードデータのリスト</param>
    /// <param name="result">リストア結果</param>
    /// <param name="existingIds">リストア先に存在するレコード Id</param>
    /// <returns>更新されたレコードデータのリスト</returns>
    /// <exception cref="InvalidOperationException">fileKey の置換に失敗した場合にスローされます</exception>
    private async Task<List<JsonNode>> ReplaceFileKeysAsync(List<JsonNode> records, RestoreResult result, HashSet<string> existingIds) {
        if (this.Options.DryRun) {
            foreach (var record in records) {
                var recordId = record["$id"]?["value"]?.ToString();
                this._logger?.LogInformation("DryRun: レコード {RecordId} の添付ファイル fileKey を差し替える予定です", recordId);
            }

            return records;
        }

        var updatedRecords = new List<JsonNode>(records.Count);

        foreach (var recordNode in records) {
            var node = recordNode.AsObject();

            var recordId = node["$id"]?["value"]?.ToString()
                ?? throw new InvalidOperationException("レコードに $id が存在しません。");

            var isUpdate = this.Options.Mode == RestoreMode.Upsert && IsExisting(node, existingIds);

            foreach (var field in node.ToList()) {
                if (field.Value is not JsonObject fieldObj || fieldObj["value"] is not JsonArray values) { continue; }

                switch (fieldObj["type"]?.ToString()) {
                    case "FILE" when isUpdate && !this.Options.RestoreFiles:
                        // 省略したフィールドは kintone で変更されないため、リストア先の添付ファイルが残る
                        node.Remove(field.Key);
                        break;
                    case "FILE":
                        await this.ReplaceFieldFileKeysAsync(values, recordId, field.Key, result);
                        break;
                    case "SUBTABLE":
                        foreach (var row in values) {
                            await this.ReplaceTableRowFileKeysAsync(row!.AsObject(), recordId, isUpdate, result);
                        }
                        break;
                }
            }
            updatedRecords.Add(node);
        }
        return updatedRecords;
    }

    /// <summary>
    /// 1 つのフィールドの添付ファイルをアップロードし、fileKey を置換します
    /// </summary>
    /// <param name="files">添付ファイルのリスト</param>
    /// <param name="recordId">バックアップ元のレコード Id</param>
    /// <param name="fieldCode">フィールドコード</param>
    /// <param name="result">リストア結果</param>
    private async Task ReplaceFieldFileKeysAsync(JsonArray files, string recordId, string fieldCode, RestoreResult result) {
        if (!this.Options.RestoreFiles) {
            // Options.RestoreFiles が false の場合、空配列にする
            files.Clear();
            return;
        }

        var directory = AttachmentPath.GetDirectory(this.Options.BackupRootPath.FullName, recordId, fieldCode);
        var localNames = GetLocalNames(files);

        for (var i = 0; i < files.Count; i++) {
            var file = files[i]!.AsObject();
            var fileName = file["name"]!.ToString();
            var localFile = FindLocalFile(directory, localNames[i], fileName);

            if (localFile.Name != localNames[i]) {
                this.AddWarning(result, $"同名の添付ファイルが保存されていないため、1 つ目と同じ内容になる場合があります: レコード {recordId}、フィールド {fieldCode}、ファイル {fileName}");
            }

            await this.UploadAndReplaceFileKeyAsync(file, localFile, result);
        }
    }

    /// <summary>
    /// テーブルの 1 行に含まれる添付ファイルをアップロードし、fileKey を置換します
    /// </summary>
    /// <remarks>
    /// 以前のバックアップは、テーブル内の添付ファイルを保存していません。バックアップ元の fileKey は登録に使えないため、
    /// レコードを新規作成する場合は、保存されていない添付ファイルを除きます。
    /// 既存のレコードを更新する場合は、リストア先の添付ファイルを残すため、添付ファイルのフィールドを送信しません。
    /// </remarks>
    /// <param name="row">テーブルの行</param>
    /// <param name="recordId">バックアップ元のレコード Id</param>
    /// <param name="isUpdate">既存のレコードを更新する場合は true</param>
    /// <param name="result">リストア結果</param>
    private async Task ReplaceTableRowFileKeysAsync(JsonObject row, string recordId, bool isUpdate, RestoreResult result) {
        if (row["value"] is not JsonObject fields) { return; }

        foreach (var field in fields.ToList()) {
            if (field.Value is not JsonObject fieldObj
                || fieldObj["type"]?.ToString() != "FILE"
                || fieldObj["value"] is not JsonArray files) { continue; }

            if (!this.Options.RestoreFiles) {
                if (isUpdate) {
                    fields.Remove(field.Key);
                } else {
                    files.Clear();
                }
                continue;
            }

            if (files.Count == 0) { continue; }

            var directory = AttachmentPath.GetTableRowDirectory(
                this.Options.BackupRootPath.FullName, recordId, field.Key, row["id"]!.ToString());
            var localNames = GetLocalNames(files);

            if (!Directory.Exists(directory)) {
                var action = isUpdate ? "リストア先の添付ファイルを変更せずに更新します" : "添付ファイルを除いて登録します";
                var names = string.Join("、", files.Select(file => file!["name"]!.ToString()));
                this.AddWarning(result, $"テーブル内の添付ファイルが保存されていないため、{action}: レコード {recordId}、フィールド {field.Key}、ファイル {names}");
                if (isUpdate) {
                    fields.Remove(field.Key);
                } else {
                    files.Clear();
                }
                continue;
            }

            for (var i = 0; i < files.Count; i++) {
                await this.UploadAndReplaceFileKeyAsync(files[i]!.AsObject(), new FileInfo(Path.Combine(directory, localNames[i])), result);
            }
        }
    }

    /// <summary>
    /// リストアに必要な添付ファイルが、バックアップに揃っているかを確認します
    /// </summary>
    /// <param name="partFiles">データファイルのリスト</param>
    /// <exception cref="FileNotFoundException">欠けている添付ファイルがある場合にスローされます</exception>
    private async Task ValidateAttachmentFilesAsync(IEnumerable<string> partFiles) {
        if (!this.Options.RestoreFiles) { return; }

        var missingByRecord = new List<(JsonNode Record, List<string> Files)>();
        foreach (var partFile in partFiles) {
            foreach (var record in await this.LoadPartRecordsAsync(partFile)) {
                var files = this.FindMissingFiles(record.AsObject()).ToList();
                if (files.Count > 0) { missingByRecord.Add((record, files)); }
            }
        }

        if (missingByRecord.Count > 0 && this.Options.Mode == RestoreMode.Merge) {
            // 既存のレコードは変更しないため、その添付ファイルは欠けていてもよい
            var existingIds = await this.LoadExistingIdsAsync();
            missingByRecord.RemoveAll(x => IsExisting(x.Record, existingIds));
        }

        var missing = missingByRecord.SelectMany(x => x.Files).ToList();
        if (missing.Count == 0) { return; }

        foreach (var file in missing) {
            this._logger?.LogError("添付ファイルがバックアップにありません: {File}", file);
        }

        // 件数が多い場合に備えて、例外文には先頭の一部だけを含める（すべてログに出力する）
        const int maxCount = 10;
        var details = string.Join(" / ", missing.Take(maxCount)) + (missing.Count > maxCount ? " / ほか" : "");
        throw new FileNotFoundException(
            $"バックアップにない添付ファイルが {missing.Count} 件あるため、レコードを変更せずにリストアを中止しました。"
            + $"RestoreFiles を false にすると、添付ファイルを除いてリストアします: {details}");
    }

    /// <summary>
    /// ルックアップの値を登録できるかを、リストア先と参照先のアプリの設定から確認します
    /// </summary>
    /// <remarks>
    /// kintone の仕様により、コピー元のフィールドが「レコード番号」か「値の重複を禁止する」を設定したフィールドでない場合は、値を登録できません。
    /// 確認の対象は、新しく作成するレコードに値があるルックアップだけです。既存のレコードの更新では、値が変わらなければ登録できる可能性があるため、対象にしません。
    /// </remarks>
    /// <param name="partFiles">データファイルのリスト</param>
    /// <exception cref="InvalidOperationException">値を登録できないルックアップがある場合にスローされます</exception>
    private async Task ValidateLookupsAsync(IEnumerable<string> partFiles) {
        var domain = this._accessFactory.CreateApiTokenAccess(this.Options.SubDomain, this.Options.ApiToken).Domain;
        var lookups = EnumerateLookups(await this.LoadFieldPropertiesAsync(domain, this.Options.AppId))
            .ToDictionary(x => x.FieldCode, x => x.Setting);
        if (lookups.Count == 0) { return; }

        // ルックアップのフィールドコードごとに、値があるレコードをまとめる
        var recordsByField = new Dictionary<string, List<JsonNode>>();
        foreach (var partFile in partFiles) {
            foreach (var record in await this.LoadPartRecordsAsync(partFile)) {
                foreach (var fieldCode in FindFieldsWithValue(record.AsObject()).Where(lookups.ContainsKey).Distinct()) {
                    if (!recordsByField.TryGetValue(fieldCode, out var records)) {
                        recordsByField[fieldCode] = records = [];
                    }
                    records.Add(record);
                }
            }
        }

        var problems = new List<(string FieldCode, string Message)>();
        var propertiesByApp = new Dictionary<int, JsonObject>();
        foreach (var fieldCode in recordsByField.Keys) {
            if (await this.FindLookupProblemAsync(domain, lookups[fieldCode], propertiesByApp) is { } message) {
                problems.Add((fieldCode, message));
            }
        }

        if (problems.Count > 0 && this.Options.Mode is RestoreMode.Merge or RestoreMode.Upsert) {
            var existingIds = await this.LoadExistingIdsAsync();
            problems.RemoveAll(x => recordsByField[x.FieldCode].All(record => IsExisting(record, existingIds)));
        }

        if (problems.Count == 0) { return; }

        throw new InvalidOperationException(
            $"値を登録できないルックアップが {problems.Count} 件あるため、レコードを変更せずにリストアを中止しました: "
            + string.Join(" / ", problems.Select(x => $"フィールド {x.FieldCode}: {x.Message}")));
    }

    /// <summary>
    /// ルックアップの設定から、値を登録できない理由を取得します
    /// </summary>
    /// <param name="domain">kintone のドメイン</param>
    /// <param name="setting">ルックアップの設定（参照先アプリの権限がない場合は null）</param>
    /// <param name="propertiesByApp">取得済みの参照先アプリのフィールド設定</param>
    /// <returns>値を登録できない理由（登録できる場合は null）</returns>
    private async Task<string?> FindLookupProblemAsync(string domain, JsonObject? setting, Dictionary<int, JsonObject> propertiesByApp) {
        const string tokenHint = "ApiToken に、参照先アプリのトークン（レコード閲覧の権限が必要）もカンマ区切りで指定してください";

        if (setting is null) {
            return $"参照先アプリの権限がありません。{tokenHint}";
        }

        var appId = int.Parse(setting["relatedApp"]!["app"]!.ToString());
        var keyField = setting["relatedKeyField"]!.ToString();

        if (!propertiesByApp.TryGetValue(appId, out var properties)) {
            try {
                properties = await this.LoadFieldPropertiesAsync(domain, appId);
            } catch (KintoneException ex) {
                return $"参照先アプリ {appId} の設定を取得できません（{ex.Message}）。{tokenHint}";
            }
            propertiesByApp[appId] = properties;
        }

        if (properties[keyField] is not JsonObject field) {
            return $"参照先アプリ {appId} に、コピー元のフィールド {keyField} がありません";
        }

        var type = field["type"]?.ToString();
        if (type == "RECORD_NUMBER") { return null; }

        if (type == "SINGLE_LINE_TEXT" && !string.IsNullOrEmpty(field["expression"]?.ToString())) {
            return $"参照先アプリ {appId} のコピー元のフィールド {keyField} に自動計算が設定されているため、値を登録できません";
        }

        return field["unique"] is JsonValue unique && unique.TryGetValue<bool>(out var isUnique) && isUnique
            ? null
            : $"参照先アプリ {appId} のコピー元のフィールド {keyField} に、「値の重複を禁止する」を設定してください";
    }

    /// <summary>
    /// アプリのフィールド設定を取得します
    /// </summary>
    /// <param name="domain">kintone のドメイン</param>
    /// <param name="appId">アプリ Id</param>
    /// <returns>フィールドコードをキーとするフィールド設定</returns>
    /// <exception cref="InvalidOperationException">応答に properties が存在しない場合にスローされます</exception>
    private async Task<JsonObject> LoadFieldPropertiesAsync(string domain, int appId) {
        var json = await this._metadataApi.GetFieldsJsonAsync(domain, this.Options.ApiToken, appId);
        return JsonNode.Parse(json)?["properties"]?.AsObject()
            ?? throw new InvalidOperationException($"アプリ {appId} のフィールド設定に 'properties' が存在しません。");
    }

    /// <summary>
    /// フィールド設定から、テーブル内も含めてルックアップを取得します
    /// </summary>
    /// <param name="properties">フィールド設定</param>
    /// <returns>フィールドコードとルックアップの設定（参照先アプリの権限がない場合、設定は null）</returns>
    private static IEnumerable<(string FieldCode, JsonObject? Setting)> EnumerateLookups(JsonObject properties) {
        foreach (var (fieldCode, node) in properties) {
            if (node is not JsonObject field) { continue; }

            if (field.TryGetPropertyValue("lookup", out var setting)) {
                yield return (fieldCode, setting as JsonObject);
            } else if (field["type"]?.ToString() == "SUBTABLE" && field["fields"] is JsonObject tableFields) {
                foreach (var lookup in EnumerateLookups(tableFields)) { yield return lookup; }
            }
        }
    }

    /// <summary>
    /// 文字列の値が入っているフィールドを、テーブル内も含めて取得します
    /// </summary>
    /// <param name="fields">レコードまたはテーブルの行のフィールド</param>
    /// <returns>フィールドコード（テーブル内のフィールドは行ごとに返す）</returns>
    private static IEnumerable<string> FindFieldsWithValue(JsonObject fields) {
        foreach (var (fieldCode, node) in fields) {
            if (node is not JsonObject field) { continue; }

            if (field["type"]?.ToString() == "SUBTABLE") {
                foreach (var row in field["value"] as JsonArray ?? []) {
                    if (row?["value"] is not JsonObject rowFields) { continue; }

                    foreach (var rowFieldCode in FindFieldsWithValue(rowFields)) { yield return rowFieldCode; }
                }
            } else if (field["value"] is JsonValue value && value.ToString() != "") {
                yield return fieldCode;
            }
        }
    }

    /// <summary>
    /// レコードの添付ファイルのうち、バックアップに保存されていないものを取得します
    /// </summary>
    /// <remarks>
    /// 以前のバックアップで保存の対象になっていなかった、テーブル内の添付ファイルは含めません（行のディレクトリがないことで判断します）。
    /// </remarks>
    /// <param name="record">レコードデータ</param>
    /// <returns>保存されていない添付ファイルの説明</returns>
    /// <exception cref="InvalidOperationException">レコードに $id が存在しない場合にスローされます</exception>
    private IEnumerable<string> FindMissingFiles(JsonObject record) {
        var root = this.Options.BackupRootPath.FullName;
        var recordId = record["$id"]?["value"]?.ToString()
            ?? throw new InvalidOperationException("レコードに $id が存在しません。");

        foreach (var field in record) {
            if (field.Value is not JsonObject fieldObj || fieldObj["value"] is not JsonArray values) { continue; }

            var type = fieldObj["type"]?.ToString();
            if (type == "FILE") {
                foreach (var name in FindMissingNames(values, AttachmentPath.GetDirectory(root, recordId, field.Key), allowOriginalName: true)) {
                    yield return $"レコード {recordId}、フィールド {field.Key}、ファイル {name}";
                }
            } else if (type == "SUBTABLE") {
                foreach (var row in values) {
                    if (row?["value"] is not JsonObject rowFields) { continue; }

                    foreach (var rowField in rowFields) {
                        if (rowField.Value is not JsonObject rowFieldObj
                            || rowFieldObj["type"]?.ToString() != "FILE"
                            || rowFieldObj["value"] is not JsonArray { Count: > 0 } files) { continue; }

                        var directory = AttachmentPath.GetTableRowDirectory(root, recordId, rowField.Key, row["id"]!.ToString());
                        if (!Directory.Exists(directory)) { continue; }

                        foreach (var name in FindMissingNames(files, directory, allowOriginalName: false)) {
                            yield return $"レコード {recordId}、フィールド {rowField.Key}、ファイル {name}";
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// 1 つのフィールドの添付ファイルのうち、保存されていないものの名前を取得します
    /// </summary>
    /// <param name="files">添付ファイルのリスト</param>
    /// <param name="directory">添付ファイルを保存したディレクトリ</param>
    /// <param name="allowOriginalName">以前のバックアップのために、同名の別のファイルでの代用を認める場合は true</param>
    /// <returns>保存されていない添付ファイルの名前</returns>
    private static IEnumerable<string> FindMissingNames(JsonArray files, string directory, bool allowOriginalName) {
        return GetLocalNames(files)
            .Zip(files, (localName, file) => (LocalName: localName, Name: file!["name"]!.ToString()))
            .Where(x => allowOriginalName
                ? !FindLocalFile(directory, x.LocalName, x.Name).Exists
                : !File.Exists(Path.Combine(directory, x.LocalName)))
            .Select(x => x.Name);
    }

    /// <summary>
    /// バックアップに保存した添付ファイルを取得します
    /// </summary>
    /// <remarks>
    /// 以前のバックアップは、同名の添付ファイルを 1 つしか保存していないため、番号を付けた名前のファイルがない場合は、元の名前のファイルを使います。
    /// </remarks>
    /// <param name="directory">添付ファイルを保存したディレクトリ</param>
    /// <param name="localName">バックアップでの保存名</param>
    /// <param name="name">kintone でのファイル名</param>
    /// <returns>添付ファイル（存在しない場合もある）</returns>
    private static FileInfo FindLocalFile(string directory, string localName, string name) {
        var file = new FileInfo(Path.Combine(directory, localName));
        return file.Exists ? file : new FileInfo(Path.Combine(directory, LocalFileName.Create(name)));
    }

    /// <summary>
    /// 添付ファイルのリストから、バックアップでの保存名を取得します
    /// </summary>
    /// <param name="files">添付ファイルのリスト</param>
    /// <returns>保存名（リストと同じ順）</returns>
    private static IReadOnlyList<string> GetLocalNames(JsonArray files) {
        return AttachmentPath.GetFileNames(files.Select(file => file!["name"]!.ToString()));
    }

    /// <summary>
    /// 添付ファイルを元の名前でアップロードし、fileKey を置換します
    /// </summary>
    /// <param name="file">添付ファイルの情報</param>
    /// <param name="localFile">バックアップに保存したファイル</param>
    /// <param name="result">リストア結果</param>
    private async Task UploadAndReplaceFileKeyAsync(JsonObject file, FileInfo localFile, RestoreResult result) {
        using var stream = localFile.OpenRead();
        file["fileKey"] = await this._api!.UploadFileAsync(stream, file["name"]!.ToString());
        result.UploadedFiles++;
    }

    /// <summary>
    /// 警告をログとリストア結果に追加します
    /// </summary>
    /// <param name="result">リストア結果</param>
    /// <param name="message">警告の内容</param>
    private void AddWarning(RestoreResult result, string message) {
        this._logger?.LogWarning("{Message}", message);
        result.Warnings.Add(message);
    }

    /// <summary>
    /// レコード復元を実行します
    /// </summary>
    /// <param name="records">レコードデータのリスト</param>
    /// <param name="result">リストア結果</param>
    /// <param name="existingIds">リストア先に存在するレコード Id</param>
    private async Task RestoreRecordsAsync(List<JsonNode> records, RestoreResult result, HashSet<string> existingIds) {
        switch (this.Options.Mode) {
            case RestoreMode.FullReplace:
            case RestoreMode.Merge:
                await this.RestoreRecordsCreateOnlyAsync(records, result);
                break;
            case RestoreMode.Upsert:
                await this.RestoreRecordsUpsertAsync(records, result, existingIds);
                break;
            default:
                throw new NotSupportedException($"対応していない RestoreMode です: {this.Options.Mode}");
        }
    }

    /// <summary>
    /// レコードを一括インサートします
    /// </summary>
    /// <param name="records">レコードデータのリスト</param>
    /// <param name="result">リストア結果</param>
    private async Task RestoreRecordsCreateOnlyAsync(List<JsonNode> records, RestoreResult result) {
        if (this.Options.DryRun) {
            int count = 0;

            foreach (var record in records) {
                var id = record["$id"]?["value"]?.ToString();
                this._logger?.LogInformation("DryRun: 新規作成予定のレコード: $id={Id}", id);
                count++;
            }

            this._logger?.LogInformation("DryRun: 新規作成予定件数 = {Count}", count);
            result.AddedRecords += count;
            return;
        }

        var batch = new List<JsonNode>(this.Options.BatchSize);

        foreach (var record in records) {
            // $id と $revision を削除して新規作成にする
            var newRecord = record.AsObject();
            newRecord.Remove("$id");
            newRecord.Remove("$revision");
            this.RemoveRecordIdFields(newRecord);
            this.RemoveReadonlyFields(newRecord);

            batch.Add(newRecord);

            // バッチサイズに達したら一括登録
            if (batch.Count >= this.Options.BatchSize) {
                await this.InsertBatchAsync(batch, result);
                batch.Clear();
            }
        }
        if (batch.Count > 0) {
            await this.InsertBatchAsync(batch, result);
        }
    }

    /// <summary>
    /// リストア先に存在するレコードの Id を取得します
    /// </summary>
    /// <returns>レコード Id の集合</returns>
    private async Task<HashSet<string>> LoadExistingIdsAsync() {
        var ids = new HashSet<string>();

        await foreach (var record in this._api!.StreamRecordsAsync("", fields: ["$id"])) {
            if (record.TryGetProperty("$id", out var idProp)
                && idProp.TryGetProperty("value", out var valueProp)
                && valueProp.GetString() is { } id) {
                ids.Add(id);
            }
        }

        return ids;
    }

    /// <summary>
    /// バックアップのレコードが、リストア先に存在するかどうかを判定します
    /// </summary>
    /// <param name="record">レコードデータ</param>
    /// <param name="existingIds">リストア先に存在するレコード Id</param>
    /// <returns>存在する場合は true</returns>
    private static bool IsExisting(JsonNode record, HashSet<string> existingIds) {
        return record["$id"]?["value"]?.ToString() is { } id && existingIds.Contains(id);
    }

    /// <summary>
    /// レコードを一括アップサートします
    /// </summary>
    /// <param name="records">レコードデータのリスト</param>
    /// <param name="result">リストア結果</param>
    /// <param name="existingIds">リストア先に存在するレコード Id</param>
    private async Task RestoreRecordsUpsertAsync(List<JsonNode> records, RestoreResult result, HashSet<string> existingIds) {
        if (this.Options.DryRun) {
            int postCount = 0;
            int putCount = 0;

            foreach (var record in records) {
                var id = record["$id"]?["value"]?.ToString();

                if (!IsExisting(record, existingIds)) {
                    this._logger?.LogInformation("DryRun: 新規作成予定のレコード");
                    postCount++;
                } else {
                    this._logger?.LogInformation("DryRun: 更新予定のレコード: $id={Id}", id);
                    putCount++;
                }
            }

            this._logger?.LogInformation("DryRun: POST（新規）予定 = {Post}, PUT（更新）予定 = {Put}", postCount, putCount);

            result.AddedRecords += postCount;
            result.UpdatedRecords += putCount;
            return;
        }

        var postBatch = new List<JsonNode>(this.Options.BatchSize);
        var putBatch = new List<JsonNode>(this.Options.BatchSize);

        foreach (var record in records) {
            var id = record["$id"]?["value"]?.ToString();

            if (!IsExisting(record, existingIds)) {
                // POST(新規作成)
                var newRecord = record.DeepClone().AsObject();
                newRecord.Remove("$id");
                newRecord.Remove("$revision");
                this.RemoveRecordIdFields(newRecord);
                this.RemoveReadonlyFields(newRecord);

                postBatch.Add(newRecord);
                if (postBatch.Count >= this.Options.BatchSize) {
                    await this.InsertBatchAsync(postBatch, result);
                    postBatch.Clear();
                }
            } else {
                // PUT(更新)
                var updateRecord = record.DeepClone().AsObject();
                updateRecord.Remove("$id");
                updateRecord.Remove("$revision");

                // 行 Id を省略すると行が作り直され、送信しない添付ファイルが消えるため、行 Id は残す
                this.RemoveRecordIdFields(updateRecord, keepRowIds: true);
                this.RemoveReadonlyFields(updateRecord);

                var wrapper = new JsonObject {
                    ["id"] = id,
                    ["record"] = updateRecord
                };
                putBatch.Add(wrapper);

                if (putBatch.Count >= this.Options.BatchSize) {
                    await this.UpdateBatchAsync(putBatch, result);
                    putBatch.Clear();
                }
            }
        }

        // 端数処理
        if (postBatch.Count > 0) {
            await this.InsertBatchAsync(postBatch, result);
        }
        if (putBatch.Count > 0) {
            await this.UpdateBatchAsync(putBatch, result);
        }
    }

    /// <summary>
    /// レコード内の $id フィールドと、テーブルの行 Id を削除します
    /// </summary>
    /// <param name="obj">レコードデータのオブジェクト</param>
    /// <param name="keepRowIds">テーブルの行 Id を残す場合は true</param>
    private void RemoveRecordIdFields(JsonObject obj, bool keepRowIds = false) {
        // $id を削除
        obj.Remove("$id");

        // サブテーブルの行 Id を削除
        foreach (var kv in obj.ToList()) {
            if (kv.Value is JsonObject childObj) {
                // SUBTABLE の場合
                if (childObj["type"]?.ToString() == "SUBTABLE") {
                    var rows = childObj["value"]?.AsArray();
                    if (rows != null) {
                        foreach (var row in rows) {
                            var rowObj = row!.AsObject();
                            if (!keepRowIds) { rowObj.Remove("id"); }
                            this.RemoveRecordIdFields(rowObj["value"]!.AsObject());
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// 読み取り専用フィールドを削除します
    /// </summary>
    /// <param name="record">レコードデータのオブジェクト</param>
    private void RemoveReadonlyFields(JsonObject record) {
        var toRemove = new List<string>();

        foreach (var kv in record.ToList()) {
            if (kv.Value is not JsonObject fieldObj) { continue; }

            var type = fieldObj["type"]?.ToString();
            if (type != null && _readonlyFieldTypes.Contains(type)) {
                toRemove.Add(kv.Key);
            }
        }

        foreach (var key in toRemove) {
            record.Remove(key);
        }
    }

    /// <summary>
    /// レコードを一括登録します
    /// </summary>
    /// <param name="batch">レコードデータのリスト</param>
    /// <param name="result">リストア結果</param>
    private async Task InsertBatchAsync(List<JsonNode> batch, RestoreResult result) {
        if (batch.Count == 0) { return; }

        var root = new JsonObject {
            ["app"] = this.Options.AppId,
            ["records"] = new JsonArray(batch.ToArray())
        };

        var json = root.ToJsonString();
        await this._api!.RawCreateAsync(json);
        result.AddedRecords += batch.Count;
    }

    /// <summary>
    /// レコードを一括更新します
    /// </summary>
    /// <param name="batch">レコードデータのリスト</param>
    /// <param name="result">リストア結果</param>
    private async Task UpdateBatchAsync(List<JsonNode> batch, RestoreResult result) {
        if (batch.Count == 0) { return; }

        var root = new JsonObject {
            ["app"] = this.Options.AppId,
            ["records"] = new JsonArray(batch.ToArray())
        };

        await this._api!.RawUpdateAsync(root.ToJsonString());

        result.UpdatedRecords += batch.Count;
    }

    /// <summary>
    /// バックアップディレクトリの妥当性を検証します
    /// </summary>
    /// <param name="manifest">バックアップマニフェスト</param>
    /// <exception cref="DirectoryNotFoundException">バックアップディレクトリが存在しない場合にスローされます</exception>
    /// <exception cref="FileNotFoundException">必要なファイルが存在しない場合にスローされます</exception>
    private void ValidateBackupDirectory(BackupManifest manifest) {
        var root = this.Options.BackupRootPath;

        if (!root.Exists) {
            throw new DirectoryNotFoundException($"バックアップディレクトリが存在しません: {root.FullName}");
        }

        // 1) manifest.json
        var manifestPath = Path.Combine(root.FullName, "manifest.json");
        if (!File.Exists(manifestPath)) {
            throw new FileNotFoundException($"manifest.json が見つかりません: {manifestPath}");
        }

        // 2) fields.json
        var fieldsPath = Path.Combine(root.FullName, "fields.json");
        if (!File.Exists(fieldsPath)) {
            throw new FileNotFoundException($"fields.json が見つかりません: {fieldsPath}");
        }

        // 3) data ディレクトリ
        var dataDir = Path.Combine(root.FullName, "data");
        if (!Directory.Exists(dataDir)) {
            throw new DirectoryNotFoundException($"data ディレクトリが見つかりません: {dataDir}");
        }

        // 4) parts と data/part-xxxx.json の整合性チェック
        foreach (var relativePath in manifest.PartFiles) {
            var fullPath = Path.Combine(root.FullName, "data", relativePath);
            if (!File.Exists(fullPath)) {
                throw new FileNotFoundException($"分割ファイルが不足しています: {fullPath}");
            }
        }

        // 5) files ディレクトリ（RestoreFiles=true の場合のみ）
        if (this.Options.RestoreFiles) {
            var filesDir = Path.Combine(root.FullName, "files");
            if (!Directory.Exists(filesDir)) {
                throw new DirectoryNotFoundException($"files ディレクトリが見つかりません: {filesDir}");
            }

            // manifest.FileCount が 0 でない場合は最低限の存在チェック
            if (manifest.FileCount > 0) {
                var recordDirs = Directory.GetDirectories(filesDir);
                if (recordDirs.Length == 0) {
                    throw new DirectoryNotFoundException("files ディレクトリにレコード別フォルダが存在しません。");
                }
            }
        }

        // 6) AppId の一致チェックは「コピー用途」を考慮して行わない
        //    → RestoreRequest.AppId と manifest.AppId が異なっても良い
        //    → ただし fields.json のスキーマ検証は別途 ValidateSchemaAsync で行う

        this._logger?.LogInformation("バックアップディレクトリ検証 OK");
    }

    /// <summary>
    /// スキーマ検証を実行します
    /// </summary>
    /// <param name="backupSchema">バックアップのスキーマ情報</param>
    /// <returns></returns>
    /// <exception cref="InvalidOperationException">スキーマ検証に失敗した場合にスローされます</exception>
    private async Task ValidateSchemaAsync(JsonNode backupSchema) {
        if (this.Options.Force) {
            this._logger?.LogWarning("Force オプションが指定されているため、スキーマ検証をスキップします");
            return;
        }

        // リストア先アプリのスキーマを取得
        var access = this._accessFactory.CreateApiTokenAccess(this.Options.SubDomain, this.Options.ApiToken);
        var currentSchema = await this._metadataApi.GetAppMetadataAsync(
            access.Domain,
            this.Options.ApiToken,
            this.Options.AppId
        );

        // バックアップ側のフィールド一覧を取得
        var properties = backupSchema["properties"]?.AsObject()
            ?? throw new InvalidOperationException("fields.json に 'properties' が存在しません。");

        foreach (var kv in properties) {
            var fieldCode = kv.Key;
            var backupFieldObj = kv.Value!.AsObject();

            // フィールドタイプの一致チェック
            var backupType = backupFieldObj["type"]?.ToString()
                ?? throw new InvalidOperationException($"fields.json の '{fieldCode}' に type がありません。");

            // Backup プロジェクトで扱わないフィールドタイプはスキップ
            if (!KintoneFieldTypeMapper.TryConvert(backupType, out _)) { continue; }

            // リストア先にフィールドが存在するか
            var currentField = currentSchema.Fields.FirstOrDefault(f => f.FieldCode == fieldCode)
                ?? throw new InvalidOperationException($"リストア先アプリにフィールド '{fieldCode}' が存在しません。");

            var currentType = currentField.OriginalFieldType;

            if (!string.Equals(backupType, currentType, StringComparison.OrdinalIgnoreCase)) {
                throw new InvalidOperationException(
                    $"フィールド '{fieldCode}' の型が一致しません。バックアップ: {backupType}, リストア先: {currentType}"
                );
            }

            // FILE フィールドは型一致だけで十分
            if (backupType == "FILE") { continue; }

            // 追加の型固有チェックが必要ならここに追加可能
        }

        this._logger?.LogInformation("スキーマ検証 OK: バックアップのフィールドはすべてリストア先に存在します");
    }

    /// <summary>
    /// 既存レコードを全削除します
    /// </summary>
    /// <param name="result">リストア結果</param>
    private async Task DeleteAllRecordsAsync(RestoreResult result) {
        if (this.Options.DryRun) {
            this._logger?.LogWarning("DryRun: 全レコード削除が実行される予定です（実際には削除されません）");
            return;
        }

        this._logger?.LogInformation("既存レコードの削除を開始します…");

        var batch = new List<int>(KintoneDeleteLimit);

        await foreach (var record in this._api!.StreamRecordsAsync("", fields: ["$id"])) {
            if (!record.TryGetProperty("$id", out var idProp)
                || !idProp.TryGetProperty("value", out var valueProp)) { continue; }

            var id = valueProp.GetString();
            if (id is null) { continue; }

            batch.Add(int.Parse(id));

            if (batch.Count >= KintoneDeleteLimit) {
                await this.FlushDeleteBatchAsync(batch, result);
                batch.Clear();
            }
        }

        if (batch.Count > 0) {
            await this.FlushDeleteBatchAsync(batch, result);
        }

        if (result.DeletedRecords == 0) {
            this._logger?.LogInformation("削除対象のレコードはありませんでした。");
        } else {
            this._logger?.LogInformation("既存レコードの削除が完了しました({Count}件)", result.DeletedRecords);
        }
    }

    /// <summary>
    /// レコード削除バッチを実行します
    /// </summary>
    /// <param name="batch">削除するレコード Id のリスト</param>
    /// <param name="result">リストア結果</param>
    private async Task FlushDeleteBatchAsync(List<int> batch, RestoreResult result) {
        var deleteJson = new JsonObject {
            ["app"] = this.Options.AppId,
            ["ids"] = new JsonArray(batch.Select(id => JsonValue.Create(id)).ToArray())
        };

        try {
            await this._api!.RawDeleteAsync(deleteJson.ToJsonString());
            this._logger?.LogInformation("{Count} 件のレコードを削除しました", batch.Count);
            result.DeletedRecords += batch.Count;
        } catch (Exception ex) {
            this._logger?.LogError(ex, "レコード削除中にエラーが発生しました（Id: {Ids}）", string.Join(",", batch));
            throw;
        }
    }
}
