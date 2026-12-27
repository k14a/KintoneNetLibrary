using System.Linq.Expressions;
using KintoneNetLibrary.Domain.Entities;

namespace KintoneNetLibrary.Application.UseCases;

public partial class KintoneQuery<T> where T : KintoneModelBase<T>, new() {
    #region <<Public methods>>
    /// <summary>
    /// 指定フィールドの値がリストのいずれかに一致する条件を追加します。
    /// </summary>
    /// <remarks>
    /// 日付・時刻・日時のフィールドでは、kintone が in に対応していないため、<c>=</c> で比較する条件を出力します。
    /// null は空の値（<c>""</c>）として扱います。日時は UTC に変換し、<see cref="DateTimeKind.Unspecified"/> の値は <see cref="TimeZone"/> の時刻として扱います。
    /// ユーザー・組織・グループは、コードで比較します。
    /// </remarks>
    /// <param name="fieldSelector">フィールドセレクター</param>
    /// <param name="values">比較値のリスト</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">引数が null の場合にスローされます</exception>
    /// <exception cref="ArgumentException">比較値のリストが空の場合にスローされます</exception>
    /// <exception cref="NotSupportedException">条件に使用できない型の場合にスローされます</exception>
    public KintoneQuery<T> In<TValue>(Expression<Func<T, TValue>> fieldSelector, IEnumerable<TValue> values) {
        return this.AddInCondition(fieldSelector, values, typeof(TValue), negate: false);
    }

    /// <summary>
    /// 指定フィールドの値がリストのいずれかに一致する条件を追加します。
    /// </summary>
    /// <remarks>
    /// 日付・時刻・日時のフィールドでは、kintone が in に対応していないため、<c>=</c> で比較する条件を出力します。
    /// null は空の値（<c>""</c>）として扱います。日時は UTC に変換し、<see cref="DateTimeKind.Unspecified"/> の値は <see cref="TimeZone"/> の時刻として扱います。
    /// ユーザー・組織・グループは、コードで比較します。
    /// </remarks>
    /// <param name="fieldSelector">フィールドセレクター</param>
    /// <param name="values">比較値（可変長）</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">引数が null の場合にスローされます</exception>
    /// <exception cref="ArgumentException">比較値のリストが空の場合にスローされます</exception>
    /// <exception cref="NotSupportedException">条件に使用できない型の場合にスローされます</exception>
    public KintoneQuery<T> In<TValue>(Expression<Func<T, TValue>> fieldSelector, params TValue[] values) => this.In(fieldSelector, (IEnumerable<TValue>)values);

    /// <summary>
    /// 指定フィールドの値がリストのいずれにも一致しない条件を追加します。
    /// </summary>
    /// <remarks>
    /// 日付・時刻・日時のフィールドでは、kintone が not in に対応していないため、<c>!=</c> で比較する条件を出力します。
    /// null は空の値（<c>""</c>）として扱います。日時は UTC に変換し、<see cref="DateTimeKind.Unspecified"/> の値は <see cref="TimeZone"/> の時刻として扱います。
    /// ユーザー・組織・グループは、コードで比較します。
    /// </remarks>
    /// <param name="fieldSelector">フィールドセレクター</param>
    /// <param name="values">比較値のリスト</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">引数が null の場合にスローされます</exception>
    /// <exception cref="ArgumentException">比較値のリストが空の場合にスローされます</exception>
    /// <exception cref="NotSupportedException">条件に使用できない型の場合にスローされます</exception>
    public KintoneQuery<T> NotIn<TValue>(Expression<Func<T, TValue>> fieldSelector, IEnumerable<TValue> values) {
        return this.AddInCondition(fieldSelector, values, typeof(TValue), negate: true);
    }

    /// <summary>
    /// 指定フィールドの値がリストのいずれにも一致しない条件を追加します。
    /// </summary>
    /// <remarks>
    /// 日付・時刻・日時のフィールドでは、kintone が not in に対応していないため、<c>!=</c> で比較する条件を出力します。
    /// null は空の値（<c>""</c>）として扱います。日時は UTC に変換し、<see cref="DateTimeKind.Unspecified"/> の値は <see cref="TimeZone"/> の時刻として扱います。
    /// ユーザー・組織・グループは、コードで比較します。
    /// </remarks>
    /// <param name="fieldSelector">フィールドセレクター</param>
    /// <param name="values">比較値（可変長）</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">引数が null の場合にスローされます</exception>
    /// <exception cref="ArgumentException">比較値のリストが空の場合にスローされます</exception>
    /// <exception cref="NotSupportedException">条件に使用できない型の場合にスローされます</exception>
    public KintoneQuery<T> NotIn<TValue>(Expression<Func<T, TValue>> fieldSelector, params TValue[] values) {
        return this.NotIn(fieldSelector, values.AsEnumerable());
    }

    /// <summary>
    /// 複数選択やチェックボックスのように複数の値を持つフィールドで、リストのいずれかが選択されている条件を追加します。
    /// </summary>
    /// <param name="fieldSelector">フィールドセレクター</param>
    /// <param name="values">比較値のリスト</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">引数が null の場合にスローされます</exception>
    /// <exception cref="ArgumentException">比較値のリストが空の場合にスローされます</exception>
    /// <exception cref="NotSupportedException">条件に使用できない型の場合にスローされます</exception>
    public KintoneQuery<T> In(Expression<Func<T, IEnumerable<string>>> fieldSelector, IEnumerable<string> values) {
        return this.AddInCondition(fieldSelector, values, typeof(string), negate: false);
    }

    /// <summary>
    /// 複数選択やチェックボックスのように複数の値を持つフィールドで、リストのいずれかが選択されている条件を追加します。
    /// </summary>
    /// <param name="fieldSelector">フィールドセレクター</param>
    /// <param name="values">比較値（可変長）</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">引数が null の場合にスローされます</exception>
    /// <exception cref="ArgumentException">比較値のリストが空の場合にスローされます</exception>
    /// <exception cref="NotSupportedException">条件に使用できない型の場合にスローされます</exception>
    public KintoneQuery<T> In(Expression<Func<T, IEnumerable<string>>> fieldSelector, params string[] values) {
        return this.AddInCondition(fieldSelector, values, typeof(string), negate: false);
    }

    /// <summary>
    /// 複数選択やチェックボックスのように複数の値を持つフィールドで、リストのいずれも選択されていない条件を追加します。
    /// </summary>
    /// <param name="fieldSelector">フィールドセレクター</param>
    /// <param name="values">比較値のリスト</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">引数が null の場合にスローされます</exception>
    /// <exception cref="ArgumentException">比較値のリストが空の場合にスローされます</exception>
    /// <exception cref="NotSupportedException">条件に使用できない型の場合にスローされます</exception>
    public KintoneQuery<T> NotIn(Expression<Func<T, IEnumerable<string>>> fieldSelector, IEnumerable<string> values) {
        return this.AddInCondition(fieldSelector, values, typeof(string), negate: true);
    }

    /// <summary>
    /// 複数選択やチェックボックスのように複数の値を持つフィールドで、リストのいずれも選択されていない条件を追加します。
    /// </summary>
    /// <param name="fieldSelector">フィールドセレクター</param>
    /// <param name="values">比較値（可変長）</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">引数が null の場合にスローされます</exception>
    /// <exception cref="ArgumentException">比較値のリストが空の場合にスローされます</exception>
    /// <exception cref="NotSupportedException">条件に使用できない型の場合にスローされます</exception>
    public KintoneQuery<T> NotIn(Expression<Func<T, IEnumerable<string>>> fieldSelector, params string[] values) {
        return this.AddInCondition(fieldSelector, values, typeof(string), negate: true);
    }
    #endregion
}
