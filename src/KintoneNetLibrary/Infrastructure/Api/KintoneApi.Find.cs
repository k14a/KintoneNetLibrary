using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Application.Interfaces;

namespace KintoneNetLibrary.Infrastructure.Api;

/// <summary>
/// Kintone API - レコード取得
/// </summary>
public partial class KintoneApi : IKintoneApi {
    /// <summary>
    /// Idで単一レコードを取得
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="id">取得するレコードのId</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="ArgumentNullException">id が null または空白の場合にスローされます</exception>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    public async Task<string?> FindByIdAsync<T>(string id) where T : KintoneModelBase<T>, new() {
        return await this.RawFindByIdAsync(id);
    }
    /// <summary>
    /// Idリストで複数レコードを取得
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="ids">取得するレコードのIdリスト</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    /// <exception cref="ArgumentNullException">ids が null または空の場合にスローされます</exception>
    /// <exception cref="KintoneException">Kintone API からのエラーが発生した場合にスローされます</exception>
    public async Task<string?> FindByIdsAsync<T>(IList<string> ids, IList<string>? fieldCodes = null) where T : KintoneModelBase<T>, new() {
        return await this.RawFindByIdsAsync(ids, fieldCodes);
    }

    /// <summary>
    /// 全レコード取得（条件なし）
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> FindAllAsync<T>(IList<string>? fieldCodes = null) where T : KintoneModelBase<T>, new() {
        var query = new KintoneQuery<T>();
        return await this.FindRecordsAsync(query.Build(), fieldCodes);
    }

    /// <summary>
    /// 指定フィールド＝値 で検索
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="field">検索するフィールドコード</param>
    /// <param name="value">検索する値</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> FindByFieldAsync<T>(string field, string value) where T : KintoneModelBase<T>, new() {
        var query = new KintoneQuery<T>().WhereEquals(field, value);
        return await this.FindRecordsAsync(query.Build());
    }

    /// <summary>
    /// KintoneQueryで検索
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="query">検索するKintoneQuery</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> FindByKintoneQueryAsync<T>(KintoneQuery<T> query, IList<string>? fieldCodes = null) where T : KintoneModelBase<T>, new() {
        return await this.FindRecordsAsync(query.Build(), fieldCodes);
    }

    /// <summary>
    /// クエリ文字列で検索
    /// </summary>
    /// <typeparam name="T">取得するレコードの型</typeparam>
    /// <param name="queryStr">検索するクエリ文字列</param>
    /// <param name="fieldCodes">取得するフィールドコードのリスト</param>
    /// <returns>取得したレコードのJSON文字列</returns>
    public async Task<string?> FindByQueryAsync<T>(string queryStr, IList<string>? fieldCodes = null) where T : KintoneModelBase<T>, new() {
        this.ValidateLikeClause(queryStr);
        var query = new KintoneQuery<T>().SetQuery(queryStr);
        return await this.FindRecordsAsync(query.Build(), fieldCodes);
    }
}
