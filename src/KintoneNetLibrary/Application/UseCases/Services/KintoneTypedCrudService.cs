using System.Reflection;
using System.Text.Json;
using KintoneNetLibrary.Application.Interfaces;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Interfaces;
using KintoneNetLibrary.Extensions;
using KintoneNetLibrary.Infrastructure.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static KintoneNetLibrary.Domain.Common.KintoneConstants;

namespace KintoneNetLibrary.Application.UseCases.Services;
/// <summary>
/// KintoneモデルのCRUD操作を提供するサービスクラスです。
/// </summary>
/// <param name="repository">Kintoneリポジトリインターフェース</param>
/// <param name="executionOptions">Kintone実行オプション</param>
/// <param name="jsonOptions">JSONシリアライズオプション（オプション）</param>
/// <param name="logger">ロガーインスタンス（オプション）</param>
public class KintoneTypedCrudService<T>(
    IKintoneRepository repository,
    IOptions<KintoneExecutionOptions>? executionOptions,
    JsonSerializerOptions? jsonOptions = null,
    ILogger<KintoneTypedCrudService<T>>? logger = null) : IKintoneTypedCrudService<T> where T : KintoneModelBase<T>, new() {

    private readonly IKintoneRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    private readonly ILogger<IKintoneTypedCrudService<T>>? _logger = logger;
    private readonly JsonSerializerOptions _jsonOptions = jsonOptions ?? DefaultJsonOptions.Default;
    private readonly KintoneExecutionOptions _execOptions = executionOptions?.Value ?? new KintoneExecutionOptions();

    /// <summary>
    /// 必須項目の検証の例外メッセージに載せる、レコードの最大件数
    /// </summary>
    private const int MaxRequiredFieldErrorLines = 50;

    private static readonly Action<ILogger, string, Exception?> _logInfo =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(5001), "{Message}");
    private static readonly Action<ILogger, string, Exception?> _logWarn =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(5002), "{Message}");
    private static readonly Action<ILogger, string, Exception?> _logError =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(5003), "{Message}");

    /// <summary>
    /// Kintoneモデルのレコードを作成します。
    /// </summary>
    /// <param name="records">作成対象のKintoneモデルのリスト</param>
    /// <param name="enableSingleRetryOnError">エラー発生時に単一レコードの再試行を有効にするかどうか</param>
    /// <returns>作成結果を含むKintoneWriteResultオブジェクト</returns>
    public async Task<KintoneWriteResult<T>> CreateAsync(IList<T> records, bool enableSingleRetryOnError = false) {
        await RunBeforeCreateHooksAsync(records);
        this.EnsureRequiredFields(records, createTargets: records, updateTargets: []);
        var result = await this.CreateCoreAsync(records, enableSingleRetryOnError);
        await RunAfterCreateHooksAsync(result.Succeeded);
        return result;
    }

    /// <summary>
    /// フックを呼び出さずに、Kintoneモデルのレコードを作成します。
    /// </summary>
    /// <param name="records">作成対象のKintoneモデルのリスト</param>
    /// <param name="enableSingleRetryOnError">エラー発生時に単一レコードの再試行を有効にするかどうか</param>
    /// <returns>作成結果を含むKintoneWriteResultオブジェクト</returns>
    private async Task<KintoneWriteResult<T>> CreateCoreAsync(IList<T> records, bool enableSingleRetryOnError) {
        try {
            if (this._logger != null) { _logInfo(this._logger, "CreateAsync を開始しました。", null); }

            var result = new KintoneWriteResult<T>();
            var chunks = records.Chunk(KintoneLimit).ToList();
            var semaphore = new SemaphoreSlim(this._execOptions.MaxConcurrency);

            var tasks = chunks.Select(async chunk => {
                await semaphore.WaitAsync();

                try {
                    var partialResult = await this.CreateChunkAsync(chunk.ToList(), enableSingleRetryOnError);
                    lock (result) {
                        result.Succeeded.AddRange(partialResult.Succeeded);
                        result.Failed.AddRange(partialResult.Failed);
                    }
                } finally {
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks);

            return result;

        } finally {
            if (this._logger != null) { _logInfo(this._logger, "CreateAsync を終了しました。", null); }
        }
    }

    /// <summary>
    /// 指定されたチャンクのレコードをKintoneアプリに作成します。
    /// </summary>
    /// <param name="chunk">作成対象のKintoneモデルのチャンク</param>
    /// <param name="enableSingleRetryOnError">エラー発生時に単一レコードの再試行を有効にするかどうか</param>
    /// <returns>作成結果を含むKintoneWriteResultオブジェクト</returns>
    private async Task<KintoneWriteResult<T>> CreateChunkAsync(IList<T> chunk, bool enableSingleRetryOnError) {
        var result = new KintoneWriteResult<T>();

        try {
            var responseJson = await this._repository.CreateRecordsAsync(chunk);
            var parsed = KintoneResponseParser.ParseCreatedRecords(chunk, responseJson);
            result.Succeeded.AddRange(parsed);

        } catch (KintoneException ex) {
            if (this._logger != null) { _logWarn(this._logger, $"レコードの一括作成に失敗しました: {ex.Message}", null); }

            if (!enableSingleRetryOnError) {
                foreach (var record in chunk) {
                    result.Failed.Add(new KintoneWriteFailure<T> {
                        Record = record,
                        ErrorMessage = ex.Message,
                        Error = ex.Error
                    });
                }
                return result;
            }

            foreach (var record in chunk) {
                try {
                    var singleRespJson = await this._repository.CreateRecordsAsync([record]);
                    var parsed = KintoneResponseParser.ParseCreatedRecords([record], singleRespJson);
                    result.Succeeded.AddRange(parsed);

                } catch (KintoneException singleEx) {
                    if (this._logger != null) { _logError(this._logger, $"レコードの作成に失敗しました: {singleEx.Message}, Record: {record}", null); }
                    result.Failed.Add(new KintoneWriteFailure<T> {
                        Record = record,
                        ErrorMessage = singleEx.Message,
                        Error = singleEx.Error
                    });
                }
            }

        } catch (Exception ex) {
            if (this._logger != null) { _logError(this._logger, "レコードの一括作成中に予期しないエラーが発生しました。", ex); }

            foreach (var record in chunk) {
                result.Failed.Add(new KintoneWriteFailure<T> {
                    Record = record,
                    ErrorMessage = ex.Message,
                    Error = null // 汎用例外なのでKintoneErrorは取れない
                });
            }
        }

        return result;
    }

    /// <summary>
    /// Kintoneモデルのレコードを検索します。
    /// </summary>
    /// <param name="ids">検索対象のレコードIdのリスト（オプション）。null の場合は Id で絞り込みません。空のリストで、他の条件も指定しない場合は、空の結果を返します</param>
    /// <param name="query">検索クエリ文字列（オプション）</param>
    /// <param name="kintoneQuery">型安全なクエリビルダー（オプション）</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト（オプション）</param>
    /// <returns>検索結果のKintoneモデルのリスト</returns>
    /// <exception cref="KintoneException">kintone がエラーを返した場合、またはレコードの取得や変換に失敗した場合にスローされます</exception>
    public async Task<IEnumerable<T>> FindAsync(IList<string>? ids = null, string? query = null, KintoneQuery<T>? kintoneQuery = null, IList<string>? fieldCodes = null) {
        try {
            if (this._logger != null) { _logInfo(this._logger, "FindAsync を開始しました。", null); }

            T model = new();

            if (ids != null && ids.Count > 0) {
                // Idが1件なら単一取得（単一取得の API は取得フィールドを指定できないため、fieldCodes がある場合は複数取得を使う）
                if (ids.Count == 1 && (fieldCodes == null || fieldCodes.Count == 0)) {
                    var json = await this._repository.FindByIdAsync(model, ids[0]);
                    if (string.IsNullOrEmpty(json)) { return []; }

                    var record = KintoneResponseParser.ParseRecord<T>(json);
                    return [record];

                } else {
                    var json = await this._repository.FindByIdsAsync(model, ids, fieldCodes);
                    if (string.IsNullOrEmpty(json)) { return []; }

                    var records = KintoneResponseParser.ParseRecords<T>(json);
                    return records ?? [];
                }

            } else if (ids != null && string.IsNullOrEmpty(query) && kintoneQuery == null) {
                // 空の Id リストは「対象なし」を表す。全件取得にすると、意図しないレコードまで対象になるため空を返す
                return [];

            } else if (!string.IsNullOrEmpty(query)) {
                var json = await this._repository.FindByQueryAsync(model, query, fieldCodes);
                if (string.IsNullOrEmpty(json)) { return []; }

                var records = KintoneResponseParser.ParseRecords<T>(json);
                return records ?? [];

            } else if (kintoneQuery != null) {
                var json = await this._repository.FindByQueryAsync(model, kintoneQuery.Build(), fieldCodes);
                if (string.IsNullOrEmpty(json)) { return []; }

                var records = KintoneResponseParser.ParseRecords<T>(json);
                return records ?? [];

            } else {
                // 全件取得
                var json = await this._repository.FindAllAsync(model, fieldCodes);
                if (string.IsNullOrEmpty(json)) { return []; }

                var records = KintoneResponseParser.ParseRecords<T>(json);
                return records ?? [];
            }

        } catch (JsonException ex) {
            if (this._logger != null) { _logError(this._logger, $"FindAsync<{typeof(T).Name}> で JSON の解析に失敗しました。", ex); }
            throw new KintoneException("kintone の応答の JSON を解析できませんでした。", ex);

        } catch (KintoneException ex) {
            // 呼び出し元が Error を参照できるよう、包み直さずに送出する
            if (this._logger != null) { _logError(this._logger, $"FindAsync<{typeof(T).Name}> で kintone のエラーが発生しました。", ex); }
            throw;

        } catch (Exception ex) {
            if (this._logger != null) { _logError(this._logger, $"FindAsync<{typeof(T).Name}> で予期しないエラーが発生しました。", ex); }
            throw new KintoneException("レコードの取得中に予期しないエラーが発生しました。", ex);

        } finally {
            if (this._logger != null) { _logInfo(this._logger, "FindAsync を終了しました。", null); }
        }
    }

    /// <summary>
    /// Kintoneモデルのレコードを更新します。
    /// </summary>
    /// <param name="records">更新対象のKintoneモデルのリスト</param>
    /// <param name="enableSingleRetryOnError">エラー発生時に単一レコードの再試行を有効にするかどうか</param>
    /// <returns>更新結果を含むKintoneWriteResultオブジェクト</returns>
    public async Task<KintoneWriteResult<T>> UpdateAsync(IList<T> records, bool enableSingleRetryOnError = false) {
        await RunBeforeUpdateHooksAsync(records);
        this.EnsureRequiredFields(records, createTargets: [], updateTargets: records);
        var result = await this.UpdateCoreAsync(records, enableSingleRetryOnError);
        await RunAfterUpdateHooksAsync(result.Succeeded);
        return result;
    }

    /// <summary>
    /// フックを呼び出さずに、Kintoneモデルのレコードを更新します。
    /// </summary>
    /// <param name="records">更新対象のKintoneモデルのリスト</param>
    /// <param name="enableSingleRetryOnError">エラー発生時に単一レコードの再試行を有効にするかどうか</param>
    /// <returns>更新結果を含むKintoneWriteResultオブジェクト</returns>
    private async Task<KintoneWriteResult<T>> UpdateCoreAsync(IList<T> records, bool enableSingleRetryOnError) {
        try {
            if (this._logger != null) { _logInfo(this._logger, "UpdateAsync を開始しました。", null); }

            var result = new KintoneWriteResult<T>();
            var chunks = records.Chunk(KintoneLimit).Select(c => c.ToList()).ToList();
            var semaphore = new SemaphoreSlim(this._execOptions.MaxConcurrency);

            var tasks = chunks.Select(async chunk => {
                await semaphore.WaitAsync();
                try {
                    var partial = await this.UpdateChunkAsync(chunk, enableSingleRetryOnError);
                    lock (result) {
                        result.Succeeded.AddRange(partial.Succeeded);
                        result.Failed.AddRange(partial.Failed);
                    }
                } finally {
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks);
            return result;

        } finally {
            if (this._logger != null) { _logInfo(this._logger, "UpdateAsync を終了しました。", null); }
        }
    }

    /// <summary>
    /// 指定されたチャンクのレコードをKintoneアプリに更新します。
    /// </summary>
    /// <param name="chunk">更新対象のKintoneモデルのチャンク</param>
    /// <param name="enableSingleRetryOnError">エラー発生時に単一レコードの再試行を有効にするかどうか</param>
    /// <returns>更新結果を含むKintoneWriteResultオブジェクト</returns>
    private async Task<KintoneWriteResult<T>> UpdateChunkAsync(IList<T> chunk, bool enableSingleRetryOnError) {
        var result = new KintoneWriteResult<T>();

        try {
            var responseJson = await this._repository.UpdateRecordsAsync(chunk);
            var parsed = ParseUpdatedRecords(chunk, responseJson);
            result.Succeeded.AddRange(parsed);
        } catch (KintoneException ex) {
            if (this._logger != null) { _logWarn(this._logger, $"レコードの一括更新に失敗しました: {ex.Message}", null); }

            if (!enableSingleRetryOnError) {
                foreach (var record in chunk) {
                    result.Failed.Add(new KintoneWriteFailure<T> {
                        Record = record,
                        ErrorMessage = ex.Message,
                        Error = ex.Error
                    });
                }
                return result;
            }

            // 単件リトライ
            foreach (var record in chunk) {
                try {
                    var singleRespJson = await this._repository.UpdateRecordsAsync([record]);
                    var parsed = ParseUpdatedRecords([record], singleRespJson);
                    result.Succeeded.AddRange(parsed);

                } catch (KintoneException singleEx) {
                    if (this._logger != null) { _logError(this._logger, $"レコードの更新に失敗しました: {singleEx.Message}, Record: {record}", null); }
                    result.Failed.Add(new KintoneWriteFailure<T> {
                        Record = record,
                        ErrorMessage = singleEx.Message,
                        Error = singleEx.Error
                    });
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Kintoneモデルのレコードを削除します。
    /// </summary>
    /// <param name="ids">削除対象のレコードIdのリスト</param>
    /// <param name="validateExistence">レコードの存在確認を行うかどうか</param>
    /// <returns>削除結果を含むKintoneDeleteResultオブジェクト</returns>
    public async Task<KintoneDeleteResult> DeleteAsync(IList<string> ids, bool validateExistence = true) {
        var models = ids.Select(id => new T { RecordId = id }).ToList();
        return await this.DeleteAsync(models, validateExistence);
    }

    /// <summary>
    /// Kintoneモデルのレコードを削除します。
    /// </summary>
    /// <param name="models">削除対象のKintoneモデルのリスト</param>
    /// <param name="validateExistence">レコードの存在確認を行うかどうか</param>
    /// <returns>削除結果を含むKintoneDeleteResultオブジェクト</returns>
    public async Task<KintoneDeleteResult> DeleteAsync(IList<T> models, bool validateExistence = true) {
        try {
            if (this._logger != null) { _logInfo(this._logger, "DeleteAsync を開始しました。", null); }

            if (models.Count == 0) { return new KintoneDeleteResult(); }

            foreach (var model in models) {
                await model.RunBeforeDeleteHookAsync();
            }

            var result = new KintoneDeleteResult();

            // RecordId がないモデルは削除対象を特定できないため、API を呼ばずに失敗として扱う
            var candidates = models.Where(m => !string.IsNullOrWhiteSpace(m.RecordId)).ToList();
            result.Failed.AddRange(Enumerable.Range(0, models.Count - candidates.Count).Select(_ => new KintoneDeleteFailure {
                ErrorMessage = "RecordId が設定されていません。",
                Reason = KintoneDeleteFailureReason.RecordNotFound
            }));
            if (candidates.Count == 0) { return result; }

            var target = validateExistence ? await this.PrepareValidatedTargets(candidates) : candidates;

            if (validateExistence) {
                var failures = KintoneTypedCrudService<T>.CollectNotFoundFailures(candidates, target);
                result.Failed.AddRange(failures);
            }

            var chunks = target.Chunk(KintoneDeleteLimit).Select(c => c.ToList());
            var semaphore = new SemaphoreSlim(this._execOptions.MaxConcurrency);

            var tasks = chunks.Select(async chunk => {
                await semaphore.WaitAsync();
                try {
                    var partial = await this.DeleteChunkAsync(chunk);
                    lock (result) {
                        result.Succeeded.AddRange(partial.Succeeded);
                        result.Failed.AddRange(partial.Failed);
                    }
                } finally {
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks);
            return result;

        } finally {
            if (this._logger != null) { _logInfo(this._logger, "DeleteAsync を終了しました。", null); }
        }
    }

    /// <summary>
    /// 指定されたチャンクのレコードをKintoneアプリから削除します。
    /// </summary>
    /// <param name="chunk">削除対象のKintoneモデルのチャンク</param>
    /// <returns>削除結果を含むKintoneDeleteResultオブジェクト</returns>
    private async Task<KintoneDeleteResult> DeleteChunkAsync(IList<T> chunk) {
        var result = new KintoneDeleteResult();
        var idList = chunk.Select(m => m.RecordId).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id!).ToList();

        try {
            var validModels = chunk.Where(x => !string.IsNullOrWhiteSpace(x.RecordId)).ToList();
            await this._repository.DeleteRecordsAsync(validModels);
            result.Succeeded.AddRange(idList);

            foreach (var model in chunk.Where(m => idList.Contains(m.RecordId!))) {
                await model.RunAfterDeleteHookAsync();
            }

        } catch (KintoneException ex) {
            foreach (var id in idList) {
                result.Failed.Add(new KintoneDeleteFailure {
                    Id = id,
                    ErrorMessage = ex.Message,
                    Reason = KintoneDeleteFailureReason.DeleteError
                });
            }
        }

        return result;
    }

    /// <summary>
    /// 指定されたモデルのうち、Kintoneアプリに存在するものを取得します。
    /// </summary>
    /// <param name="models">存在確認対象のKintoneモデルのリスト</param>
    /// <returns>存在するKintoneモデルのリスト</returns>
    private async Task<IList<T>> PrepareValidatedTargets(IList<T> models) {
        var ids = models.Select(x => x.RecordId).OfType<string>().ToList();
        // 存在確認のみのため $id だけを取得する（RecordId はモデルのプロパティ名で、kintone のフィールドコードではない）
        return (await this.FindAsync(ids, fieldCodes: ["$id"])).ToList();
    }

    /// <summary>
    /// 指定されたオリジナルリストに対して、見つからなかったレコードの削除失敗情報を収集します。
    /// </summary>
    /// <param name="original">オリジナルのKintoneモデルのリスト</param>
    /// <param name="found">存在が確認されたKintoneモデルのリスト</param>
    /// <returns>削除失敗情報のリスト</returns>
    private static List<KintoneDeleteFailure> CollectNotFoundFailures(IList<T> original, IList<T> found) {
        var foundIds = found.Select(x => x.RecordId).ToHashSet();
        return original
            .Where(x => !foundIds.Contains(x.RecordId))
            .Select(x => new KintoneDeleteFailure {
                Id = x.RecordId ?? string.Empty,
                ErrorMessage = "レコードが見つかりません。",
                Reason = KintoneDeleteFailureReason.RecordNotFound
            }).ToList();
    }

    /// <summary>
    /// Kintoneモデルのレコードを保存します。
    /// </summary>
    /// <param name="records">保存対象のKintoneモデルのリスト</param>
    /// <param name="enableSingleRetryOnError">エラー発生時に単一の再試行を有効にするかどうか</param>
    /// <returns>保存結果を含むKintoneWriteResultオブジェクト</returns>
    public async Task<KintoneWriteResult<T>> SaveAsync(IList<T> records, bool enableSingleRetryOnError = false) {
        try {
            if (this._logger != null) { _logInfo(this._logger, "SaveAsync を開始しました。", null); }

            var result = new KintoneWriteResult<T>();

            var (createTargets, updateTargets, splitFailures) = await this.SplitRecordsAsync(records);
            result.Failed.AddRange(splitFailures);

            // 一部だけ書き込んだ状態で止まらないよう、送信前のフックはすべて先に、書き込み後のフックはすべて最後に実行する
            await RunBeforeCreateHooksAsync(createTargets);
            await RunBeforeUpdateHooksAsync(updateTargets);
            this.EnsureRequiredFields(records, createTargets, updateTargets);
            var created = new List<T>();
            var updated = new List<T>();

            if (createTargets.Count > 0) {
                var createResult = await this.CreateCoreAsync(createTargets, enableSingleRetryOnError);
                created.AddRange(createResult.Succeeded);
                result.Failed.AddRange(createResult.Failed);
            }

            if (updateTargets.Count > 0) {
                var updateResult = await this.UpdateCoreAsync(updateTargets, enableSingleRetryOnError);
                updated.AddRange(updateResult.Succeeded);
                result.Failed.AddRange(updateResult.Failed);
            }

            result.Succeeded.AddRange(created);
            result.Succeeded.AddRange(updated);

            await RunAfterCreateHooksAsync(created);
            await RunAfterUpdateHooksAsync(updated);

            return result;

        } finally {
            if (this._logger != null) { _logInfo(this._logger, "SaveAsync を終了しました。", null); }
        }
    }

    /// <summary>
    /// Kintoneモデルのレコードを保存します。作成に失敗したレコードは更新として再試行されます。
    /// </summary>
    /// <param name="records">保存対象のKintoneモデルのリスト</param>
    /// <param name="enableSingleRetryOnError">エラー発生時に単一の再試行を有効にするかどうか</param>
    /// <param name="enableCreateToUpdateRetry">作成に失敗したレコードを更新として再試行するかどうか</param>
    /// <returns>保存結果を含むKintoneWriteResultオブジェクト</returns>
    public async Task<KintoneWriteResult<T>> SaveWithRetryAsync(IList<T> records, bool enableSingleRetryOnError = false, bool enableCreateToUpdateRetry = true) {
        try {
            if (this._logger != null) { _logInfo(this._logger, "SaveWithRetryAsync を開始しました。", null); }

            var result = new KintoneWriteResult<T>();

            var (createTargets, updateTargets, splitFailures) = await this.SplitRecordsAsync(records);
            result.Failed.AddRange(splitFailures);

            // 一部だけ書き込んだ状態で止まらないよう、送信前のフックはすべて先に、書き込み後のフックはすべて最後に実行する
            await RunBeforeCreateHooksAsync(createTargets);
            await RunBeforeUpdateHooksAsync(updateTargets);
            this.EnsureRequiredFields(records, createTargets, updateTargets);
            var created = new List<T>();
            var updated = new List<T>();

            // create 処理
            if (createTargets.Count > 0) {
                var createResult = await this.CreateCoreAsync(createTargets, enableSingleRetryOnError);

                created.AddRange(createResult.Succeeded);
                result.Failed.AddRange(createResult.Failed);

                // create に失敗したレコードを update として再試行
                if (enableCreateToUpdateRetry) {
                    var retryCandidates = createResult.Failed
                        .Where(f => f.Record.HasUpdateKeyOrId()) // update できる条件を満たす
                        .Select(f => f.Record)
                        .ToList();

                    if (retryCandidates.Count != 0) {
                        // 必須項目は登録の前に検証済み。送信を始めた後に例外で止めると登録の結果が失われるため、ここでは検証しない
                        await RunBeforeUpdateHooksAsync(retryCandidates);
                        var updateResult = await this.UpdateCoreAsync(retryCandidates, enableSingleRetryOnError);
                        updated.AddRange(updateResult.Succeeded);
                        result.Failed.RemoveAll(f => retryCandidates.Contains(f.Record)); // 一度失敗したが成功に変わったものを除外
                        result.Failed.AddRange(updateResult.Failed); // 再試行の失敗分を追加
                    }
                }
            }

            // update 処理
            if (updateTargets.Count > 0) {
                var updateResult = await this.UpdateCoreAsync(updateTargets, enableSingleRetryOnError);
                updated.AddRange(updateResult.Succeeded);
                result.Failed.AddRange(updateResult.Failed);
            }

            result.Succeeded.AddRange(created);
            result.Succeeded.AddRange(updated);

            await RunAfterCreateHooksAsync(created);
            await RunAfterUpdateHooksAsync(updated);

            return result;

        } finally {
            if (this._logger != null) { _logInfo(this._logger, "SaveWithRetryAsync を終了しました。", null); }
        }
    }

    /// <summary>
    /// 作成前のフックと検証を、レコードごとに 1 回ずつ実行します。例外はそのまま送出します。
    /// </summary>
    /// <param name="records">作成対象のKintoneモデルのリスト</param>
    private static async Task RunBeforeCreateHooksAsync(IEnumerable<T> records) {
        foreach (var record in records) {
            await record.RunBeforeCreateHookAsync();
            record.ValidateBeforeSave();
        }
    }

    /// <summary>
    /// 作成後のフックを、作成に成功したレコードごとに 1 回ずつ実行します。例外はそのまま送出します。
    /// </summary>
    /// <param name="records">作成に成功したKintoneモデルのリスト</param>
    private static async Task RunAfterCreateHooksAsync(IEnumerable<T> records) {
        foreach (var record in records) {
            await record.RunAfterCreateHookAsync();
        }
    }

    /// <summary>
    /// 更新前のフックと検証を、レコードごとに 1 回ずつ実行します。例外はそのまま送出します。
    /// </summary>
    /// <param name="records">更新対象のKintoneモデルのリスト</param>
    private static async Task RunBeforeUpdateHooksAsync(IEnumerable<T> records) {
        foreach (var record in records) {
            await record.RunBeforeUpdateHookAsync();
            record.ValidateBeforeSave();
        }
    }

    /// <summary>
    /// 更新後のフックを、更新に成功したレコードごとに 1 回ずつ実行します。例外はそのまま送出します。
    /// </summary>
    /// <param name="records">更新に成功したKintoneモデルのリスト</param>
    private static async Task RunAfterUpdateHooksAsync(IEnumerable<T> records) {
        foreach (var record in records) {
            await record.RunAfterUpdateHookAsync();
        }
    }

    /// <summary>
    /// 必須項目の検証が有効な場合に、すべてのレコードを検証します。送信前のフックで値を補う場合があるため、フックの後に呼び出します。
    /// </summary>
    /// <param name="records">呼び出し元から渡されたKintoneモデルのリスト（何件目かを示すために使う）</param>
    /// <param name="createTargets">作成対象のKintoneモデルのリスト</param>
    /// <param name="updateTargets">更新対象のKintoneモデルのリスト</param>
    /// <exception cref="InvalidOperationException">必須項目が未設定のレコードがある場合にスローされます</exception>
    private void EnsureRequiredFields(IList<T> records, IList<T> createTargets, IList<T> updateTargets) {
        if (!this._execOptions.ValidateRequiredFields) { return; }

        var creates = new HashSet<T>(createTargets, ReferenceEqualityComparer.Instance);
        var updates = new HashSet<T>(updateTargets, ReferenceEqualityComparer.Instance);
        var errors = new List<string>();

        foreach (var (record, index) in records.Select((record, index) => (record, index))) {
            var isUpdate = updates.Contains(record);
            // 更新対象を特定できず、どちらにも含まれないレコードは送信されない
            if (!isUpdate && !creates.Contains(record)) { continue; }

            var missing = KintoneModelValidator.FindMissingRequiredFields(record, isUpdate);
            if (missing.Count > 0) {
                errors.Add($"{index + 1} 件目（{(isUpdate ? "更新" : "登録")}）: {string.Join("、", missing)}");
            }
        }

        if (errors.Count == 0) { return; }

        // 件数が多い場合に、メッセージが長くなりすぎないようにする
        var lines = errors.Take(MaxRequiredFieldErrorLines).ToList();
        if (errors.Count > lines.Count) {
            lines.Add($"ほか {errors.Count - lines.Count} 件");
        }

        throw new InvalidOperationException(
            $"必須項目が設定されていないレコードが {errors.Count} 件あるため、送信を中止しました。{Environment.NewLine}{string.Join(Environment.NewLine, lines)}");
    }

    /// <summary>
    /// レスポンスJSONを解析して更新されたレコードのリストを返します。
    /// </summary>
    /// <param name="records">更新対象のKintoneモデルのリスト</param>
    /// <param name="responseJson">Kintone APIからのレスポンスJSON</param>
    /// <returns>更新されたKintoneモデルのリスト</returns>
    private static List<T> ParseUpdatedRecords(IList<T> records, string responseJson) {
        var indexResponse = KintoneRecordIndexesResponse.Parse(responseJson);

        var result = new List<T>();
        foreach (var i in Enumerable.Range(0, Math.Min(records.Count, indexResponse.Records.Count))) {
            var model = records[i];
            var indexItem = indexResponse.Records[i];
            model.RecordId = indexItem.Id ?? string.Empty;
            model.Revision = indexItem.Revision;
            result.Add(model);
        }
        return result;
    }

    /// <summary>
    /// レコードを作成対象と更新対象に分割します。
    /// </summary>
    /// <param name="records">分割対象のKintoneモデルのリスト</param>
    /// <returns>作成対象と更新対象に分割されたKintoneモデルのリスト</returns>
    private static (List<T> createTargets, List<T> updateTargets) SplitRecords(IList<T> records) {
        var createTargets = new List<T>();
        var updateTargets = new List<T>();

        foreach (var record in records) {
            if (record.HasUpdateKeyOrId()) {
                updateTargets.Add(record);
            } else {
                createTargets.Add(record);
            }
        }

        return (createTargets, updateTargets);
    }

    /// <summary>
    /// レコードを作成対象と更新対象に分割します。更新キーを持つレコードは、kintone 上の既存レコードを検索して判定します。
    /// </summary>
    /// <param name="records">分割対象のKintoneモデルのリスト</param>
    /// <returns>作成対象・更新対象と、更新対象を特定できなかったレコードの失敗情報</returns>
    private async Task<(List<T> createTargets, List<T> updateTargets, List<KintoneWriteFailure<T>> failures)> SplitRecordsAsync(IList<T> records) {
        var keyed = records.Where(r => r.HasUpdateKey()).ToList();

        if (keyed.Count == 0) {
            // 更新キーを持つレコードがない場合は RecordId の有無で create/update を分割する
            return (
                records.Where(r => !r.HasUpdateKeyOrId()).ToList(),
                records.Where(r => r.HasUpdateKeyOrId()).ToList(),
                []
            );
        }

        var keyValues = keyed
            .Select(r => r.GetUpdateKeyValue())
            .Where(v => v != null)
            .Distinct()
            .ToList();

        var keyProp = typeof(T)
            .GetProperties()
            .First(p => p.GetCustomAttribute<KintoneItemAttribute>()?.IsKey == true);
        var keyFieldCode = keyProp.GetCustomAttribute<KintoneItemAttribute>()!.ResolveFieldCode(keyProp);

        // キー値を一括で in 句に入れると GET リクエストの URL 長上限を超えるため、分割して取得する
        var existing = new List<T>();
        foreach (var chunk in ChunkKeyValues(keyValues)) {
            existing.AddRange(await this.FindExistingByKeysAsync(keyFieldCode, chunk));
        }

        // kintone 側で更新キーの値が重複している場合に備え、キーごとに既存レコードをまとめる
        var existingMap = existing
            .Where(r => r.GetUpdateKeyValue() != null)
            .GroupBy(r => r.GetUpdateKeyValue()!)
            .ToDictionary(g => g.Key, g => g.ToList());

        var createTargets = new List<T>();
        var updateTargets = new List<T>();
        var failures = new List<KintoneWriteFailure<T>>();

        foreach (var record in records) {
            var key = record.GetUpdateKeyValue();

            if (record.HasUpdateKey() &&
                key != null &&
                existingMap.TryGetValue(key, out var matches)) {
                if (matches.Count > 1) {
                    // 更新対象を特定できないため、このレコードだけを失敗として扱う
                    var ids = string.Join(", ", matches.Select(m => m.RecordId));
                    failures.Add(new KintoneWriteFailure<T> {
                        Record = record,
                        ErrorMessage = $"更新キー '{keyFieldCode}' = '{key}' に一致するレコードが {matches.Count} 件あるため、更新するレコードを特定できません（レコード Id: {ids}）。"
                    });
                    continue;
                }

                // 最新のリビジョンで上書きすると競合を検出できないため、送信する場合は読み込み時の値を残す
                var keepsRevision = record.SendRevision && record.Revision >= 0 &&
                    (string.IsNullOrEmpty(record.RecordId) || record.RecordId == matches[0].RecordId);
                record.RecordId = matches[0].RecordId;
                if (!keepsRevision) {
                    record.Revision = matches[0].Revision;
                }
                updateTargets.Add(record);
            } else if (!record.HasUpdateKey() && record.HasUpdateKeyOrId()) {
                // 更新キーを持たず RecordId を持つレコードは、RecordId で更新する
                updateTargets.Add(record);
            } else {
                createTargets.Add(record);
            }
        }

        if (failures.Count > 0 && this._logger != null) {
            _logWarn(this._logger, $"更新キー '{keyFieldCode}' に一致するレコードが複数あるため、{failures.Count} 件のレコードを保存しませんでした。", null);
        }

        return (createTargets, updateTargets, failures);
    }

    /// <summary>
    /// 更新キーの値で既存レコードを取得します。取得するフィールドは $id・$revision・更新キーのみに絞ります。
    /// </summary>
    /// <param name="keyFieldCode">更新キーのフィールドコード</param>
    /// <param name="keyValues">検索する更新キーの値（<see cref="KintoneLimit"/> 件以下）</param>
    /// <returns>既存レコードのリスト</returns>
    private async Task<List<T>> FindExistingByKeysAsync(string keyFieldCode, List<string?> keyValues) {
        var query = CreateInQuery(keyFieldCode, keyValues);
        var json = await this._repository.FindByQueryAsync(new T(), query, [keyFieldCode]);
        if (string.IsNullOrEmpty(json)) { return []; }

        return KintoneResponseParser.ParseRecords<T>(json)?.ToList() ?? [];
    }

    /// <summary>
    /// 更新キーの値を、1 回の検索で扱える件数・クエリ長に収まるよう分割します。
    /// </summary>
    /// <param name="keyValues">分割対象の更新キーの値</param>
    /// <returns>分割された更新キーの値</returns>
    internal static IEnumerable<List<string?>> ChunkKeyValues(IList<string?> keyValues) {
        var chunk = new List<string?>();
        var chunkLength = 0;

        foreach (var value in keyValues) {
            // URL エンコード後の長さで見積もる（区切りの ", " と引用符の分を加算）
            var valueLength = Uri.EscapeDataString($"{KintoneQueryValue.Quote(value)}, ").Length;

            if (chunk.Count > 0 && (chunk.Count >= KintoneLimit || chunkLength + valueLength > KintoneFindQueryMaxLength)) {
                yield return chunk;
                chunk = [];
                chunkLength = 0;
            }

            chunk.Add(value);
            chunkLength += valueLength;
        }

        if (chunk.Count > 0) {
            yield return chunk;
        }
    }

    /// <summary>
    /// 指定したフィールドの値が、いずれかの値に一致する条件（in 句）のクエリを作成します。
    /// </summary>
    /// <param name="fieldName">フィールドコード</param>
    /// <param name="values">一致させる値のリスト</param>
    /// <returns>クエリ文字列</returns>
    /// <exception cref="ArgumentException">フィールドコードが空、または値のリストが空の場合にスローされます</exception>
    internal static string CreateInQuery(string fieldName, List<string?>? values) {
        if (string.IsNullOrWhiteSpace(fieldName)) {
            throw new ArgumentException("フィールドコードを指定してください。", nameof(fieldName));
        }
        if (values == null || values.Count == 0) {
            throw new ArgumentException("値のリストが空です。", nameof(values));
        }

        // 値に含まれる " や \ をエスケープする
        var joinedValues = string.Join(", ", values.Select(KintoneQueryValue.Quote));
        return $"{fieldName} in ({joinedValues})";
    }

}
