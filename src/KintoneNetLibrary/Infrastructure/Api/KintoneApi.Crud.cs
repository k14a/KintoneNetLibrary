using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Infrastructure.Internal;
using KintoneNetLibrary.Application.Interfaces;

namespace KintoneNetLibrary.Infrastructure.Api;

/// <summary>
/// Kintone API の CRUD 操作を提供する部分クラス
/// </summary>
#pragma warning disable CA1001
public partial class KintoneApi : IKintoneApi {
    /// <summary>
    /// 複数レコードを一括登録します
    /// </summary>
    /// <param name="json">登録対象のJSONデータ</param>
    /// <returns>登録結果のJSONデータ</returns>
    /// <exception cref="ArgumentException">JSONデータが空の場合にスローされます</exception>
    /// <exception cref="KintoneException">Kintone APIからのエラーが発生した場合にスローされます</exception>
    public async Task<string> CreateAsync(string json) {
        if (string.IsNullOrWhiteSpace(json)) {
            throw new ArgumentException("JSONデータが空です", nameof(json));
        }

        return await this.SendForJsonAsync(
            this.CreateJsonRequest(HttpMethod.Post, KintoneApiEndpoints.AddRecords, json),
            (logger, response) => _logDebugException(logger, $"Received response from Kintone: {response}", null));
    }

    /// <summary>
    /// 複数レコードを一括更新します
    /// </summary>
    /// <typeparam name="T">Kintoneのレコードデータの型</typeparam>
    /// <param name="json">更新対象のJSONデータ</param>
    /// <returns>更新結果のJSONデータ</returns>
    /// <exception cref="ArgumentException">JSONデータが空の場合にスローされます</exception>
    /// <exception cref="KintoneException">Kintone APIからのエラーが発生した場合にスローされます</exception>
    public async Task<string> UpdateAsync<T>(string json) where T : KintoneModelBase<T>, new() {
        return await this.RawUpdateAsync(json);
    }

    /// <summary>
    /// 複数レコードを一括削除します
    /// </summary>
    /// <param name="json">削除対象のJSONデータ</param>
    /// <returns>削除結果のJSONデータ</returns>
    /// <exception cref="ArgumentException">JSONデータが空の場合にスローされます</exception>
    /// <exception cref="KintoneException">Kintone APIからのエラーが発生した場合にスローされます</exception>
    public async Task<string> DeleteAsync(string json) {
        return await this.SendForJsonAsync(
            this.CreateJsonRequest(HttpMethod.Delete, KintoneApiEndpoints.DeleteRecords, json),
            (logger, response) => _logDebugException(logger, $"Delete response: {response}", null));
    }
}
