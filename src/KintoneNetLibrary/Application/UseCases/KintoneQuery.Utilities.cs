using System.Collections;
using System.Linq.Expressions;
using System.Text.RegularExpressions;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Infrastructure.Helpers;

namespace KintoneNetLibrary.Application.UseCases;

public partial class KintoneQuery<T> where T : KintoneModelBase<T>, new() {
    #region <<Public method(s)>>
    /// <summary>
    /// クエリの結果の最大件数を設定します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、クエリの結果の最大件数を設定します。
    /// Kintone のクエリでは、最大件数は 1000 件まで設定できます。
    /// </remarks>
    /// <param name="limit">取得する最大件数</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentOutOfRangeException">limit が 1 未満または 1000 を超える場合にスローされます。</exception>
    /// <exception cref="KintoneException">Kintone の制限により、limit が 1000 を超える場合にスローされます。</exception>
    public KintoneQuery<T> Limit(int limit) {
        this._limit = limit;
        return this;
    }

    /// <summary>
    /// クエリの結果のオフセットを設定します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、クエリの結果のオフセットを設定します。
    /// Kintone のクエリでは、オフセットはサポートされていません。
    /// 代わりにカーソルAPIを使用してください。
    /// </remarks>
    /// <param name="offset">オフセット値</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="KintoneException">'offset' は使用できません。カーソルAPIを利用してください。</exception>
    [Obsolete("'offset' は使用できません。カーソルAPIを利用してください。")]
    public KintoneQuery<T> Offset(int offset) {
        throw new KintoneException("'offset' は使用できません。カーソルAPIを利用してください。");
    }

    /// <summary>
    /// クエリの条件を設定します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、クエリの条件を設定します。
    /// Kintone のクエリでは、条件は文字列で指定されます。
    /// </remarks>
    /// <param name="query">クエリの条件文字列</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">query が null の場合にスローされます。</exception>
    /// <exception cref="ArgumentException">query が空文字列の場合にスローされます。</exception>
    public KintoneQuery<T> SetQuery(string query) {
        this._conditions.Clear();
        if (!string.IsNullOrEmpty(query)) {
            this._conditions.Add(query);
        }
        return this;
    }
    #endregion

    #region <<Private method(s)>>
    /// <summary>
    /// クエリの条件を追加します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、クエリの条件を追加します。
    /// Kintone のクエリでは、条件は文字列で指定されます。
    /// </remarks>
    /// <param name="predicate">クエリの条件を指定する式</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">predicate が null の場合にスローされます。</exception>
    private void AddCondition(Expression<Func<T, bool>> predicate) {
        ArgumentNullException.ThrowIfNull(predicate);
        var condition = new KintoneQueryExpression<T>(predicate) { TimeZone = this.TimeZone }.ToQueryString();
        this._conditions.Add(condition);
    }

    /// <summary>
    /// クエリの条件を追加します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、クエリの条件を追加します。
    /// Kintone のクエリでは、条件は文字列で指定されます。
    /// </remarks>
    /// <param name="condition">クエリの条件文字列</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">condition が null の場合にスローされます。</exception>
    /// <exception cref="ArgumentException">condition が空文字列の場合にスローされます。</exception>
    private void AddRawCondition(string condition) {
        if (!string.IsNullOrWhiteSpace(condition)) {
            this._conditions.Add(condition);
        }
    }

    /// <summary>
    /// フィールドの値が指定された値のリストに含まれるかを確認します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、指定されたフィールドの値が、与えられた値のリストに含まれるかを確認します。
    /// Kintone のクエリでは、フィールドの値が null の場合は、"is null" を使用して確認します。
    /// また、値のリストが空の場合は、常に false を返します。
    /// </remarks>
    /// <param name="field">フィールド名</param>
    /// <param name="value">値</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">フィールド名または値のリストが null の場合にスローされます。</exception>
    /// <exception cref="ArgumentException">フィールド名が空文字列の場合にスローされます。</exception>
    private void AddEqualityCondition(string field, string value) {
        if (!string.IsNullOrWhiteSpace(field)) {
            this.AddRawCondition($"{field}={KintoneQueryValue.Quote(value)}");
        }
    }

    /// <summary>
    /// フィールドの値が指定された値のリストに含まれないかを確認します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、指定されたフィールドの値が、与えらた値のリストに含まれないかを確認します。
    /// Kintone のクエリでは、フィールドの値が null の場合は、"is null" を使用して確認します。
    /// また、値のリストが空の場合は、常に false を返します。
    /// </remarks>
    /// <param name="field">フィールド名</param>
    /// <param name="values">値のリスト</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">フィールド名または値のリストが null の場合にスローされます。</exception>
    /// <exception cref="ArgumentException">フィールド名が空文字列の場合にスローされます。</exception>
    private void AddOrConditions(string field, IEnumerable<string> values) {
        if (values != null && values.Any()) {
            var conditions = string.Join(" or ", values.Select(v => $"{field}={KintoneQueryValue.Quote(v)}"));
            this.AddRawCondition(conditions);
        }
    }

    /// <summary>
    /// OR を含む条件を括弧で囲みます。
    /// </summary>
    /// <remarks>
    /// 他の条件と and で結合した場合に、優先順位が変わらないようにするために使用します。
    /// </remarks>
    /// <param name="condition">クエリの条件文字列</param>
    /// <returns>OR を含む場合は括弧で囲んだ条件、含まない場合は元の条件</returns>
    private static string WrapOrCondition(string condition) {
        // 文字列値の中の or を誤検出しないよう、引用符で囲まれた値を除いてから判定する
        var withoutLiterals = Regex.Replace(condition, @"""(?:\\.|[^""\\])*""", "\"\"", RegexOptions.Singleline);
        return Regex.IsMatch(withoutLiterals, @"\bor\b", RegexOptions.IgnoreCase) ? $"({condition})" : condition;
    }

    /// <summary>
    /// 既存のソート条件に追加します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、指定されたフィールドを昇順でソートするための条件を追加します。
    /// 既存のソート条件は保持され、新しい条件が最後に追加されます。
    /// </remarks>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">keySelector が null の場合にスローされます。</exception>
    /// <exception cref="ArgumentException">keySelector が有効なフィールドを指定していない場合にスローされます。</exception>
    private string BuildOrderBy() => this._orderBys.Count == 0 ? string.Empty : "order by " + string.Join(", ", this._orderBys);

    /// <summary>
    /// 既存のソート条件に追加します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、指定されたフィールドを降順でソートするための条件を追加します。
    /// 既存のソート条件は保持され、新しい条件が最後に追加されます。
    /// </remarks>
    /// <exception cref="ArgumentNullException">keySelector が null の場合にスローされます。</exception>
    /// <exception cref="ArgumentException">keySelector が有効なフィールドを指定していない場合にスローされます。</exception>
    private static readonly HashSet<Type> BaseSupportedTypes = [
        typeof(int), typeof(long), typeof(float), typeof(double), typeof(decimal),
        typeof(DateTime), typeof(DateTimeOffset)
    ];

    /// <summary>
    /// 数値型や日付型、文字列、真偽値フィールドでのみ使用可能な型のセットです。
    /// </summary>
    private static readonly HashSet<Type> SupportedTypesForComparison = new HashSet<Type>(BaseSupportedTypes);

    /// <summary>
    /// 数値型や日付型、文字列、真偽値フィールドでのみ使用可能な型のセットです。
    /// </summary>
    private static readonly HashSet<Type> SupportedTypesForEquality = new HashSet<Type>(BaseSupportedTypes) {
        typeof(string),
        typeof(bool)
    };

    /// <summary>
    /// 等価比較の型に加えて、In / NotIn で使用可能な型のセットです。
    /// </summary>
    private static readonly HashSet<Type> SupportedTypesForInOnly = [
        typeof(DateOnly), typeof(TimeOnly),
        typeof(KintoneDateTime), typeof(KintoneDateOnly), typeof(KintoneTimeOnly),
        typeof(KintoneUser)
    ];

    /// <summary>
    /// 型がサポートされているかを確認します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、指定された型がサポートされているかを確認します。
    /// Kintone のクエリでは、数値型や日付型、文字列、真偽値フィールドでのみ使用可能です。
    /// </remarks>
    /// <param name="type">確認する型</param>
    /// <param name="allowStringAndBool">文字列と真偽値を許可するかどうか</param>
    /// <exception cref="NotSupportedException">サポートされていない型の場合にスローされます。</exception>
    /// <exception cref="ArgumentNullException">type が null の場合にスローされます。</exception>
    /// <exception cref="ArgumentException">allowStringAndBool が true の場合、型がサポートされていない場合にスローされます。</exception>
    private static void ValidateSupportedType(Type type, bool allowStringAndBool = false) {
        var underlyingType = Nullable.GetUnderlyingType(type) ?? type;

        if (allowStringAndBool) {
            if (!SupportedTypesForEquality.Contains(underlyingType)) {
                throw new NotSupportedException(
                    $"この操作は数値型や日付型、文字列、真偽値フィールドでのみ使用可能です（現在の型: {type.Name}）。");
            }
        } else {
            if (!SupportedTypesForComparison.Contains(underlyingType)) {
                throw new NotSupportedException(
                    $"この操作は数値型や日付型フィールドでのみ使用可能です（現在の型: {type.Name}）。");
            }
        }
    }

    /// <summary>
    /// フィールドの値が指定された値のリストに含まれないかを確認します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、指定されたフィールドの値が、与えらた値のリストに含まれないかを確認します。
    /// Kintone のクエリでは、フィールドの値が null の場合は、"is null" を使用して確認します。
    /// また、値のリストが空の場合は、常に false を返します。
    /// </remarks>
    /// <param name="field">フィールド名</param>
    /// <param name="from">範囲の開始値</param>
    /// <param name="to">範囲の終了値</param>
    /// <param name="inclusiveLower">開始値を範囲に含む場合は true（&gt;= / &gt;）</param>
    /// <param name="inclusiveUpper">終了値を範囲に含む場合は true（&lt;= / &lt;）</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">フィールド名が null の場合にスローされます。</exception>
    /// <exception cref="ArgumentException">フィールド名が空文字列の場合にスローされます。</exception>
    /// <exception cref="ArgumentException">from と to の型が一致しない場合にスローされます。</exception>
    /// <exception cref="ArgumentException">from が to より大きい場合にスローされます。</exception>
    /// <exception cref="NotSupportedException">サポートされていない型の場合にスローされます。</exception>
    private KintoneQuery<T> AddBetweenCondition(string field, object from, object to, bool inclusiveLower, bool inclusiveUpper) {
        if (string.IsNullOrWhiteSpace(field)) {
            throw new ArgumentException("フィールド名を指定してください。", nameof(field));
        }

        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        var valueType = from.GetType();
        if (valueType != to.GetType()) {
            throw new ArgumentException($"from（{valueType.Name}）と to（{to.GetType().Name}）の型は一致している必要があります。", nameof(to));
        }

        // 型のサポート確認
        ValidateSupportedType(valueType, allowStringAndBool: false);

        // 値の比較
        if (Comparer<object>.Default.Compare(from, to) > 0) {
            throw new ArgumentException("from は to 以下の値を指定してください。", nameof(from));
        }

        // 演算子選択
        var lowerOp = inclusiveLower ? ">=" : ">";
        var upperOp = inclusiveUpper ? "<=" : "<";

        // フォーマットして条件追加
        var fieldType = KintoneFieldExpression.FindFieldType(typeof(T), field);
        var fromStr = KintoneConditionFormatter.FormatValue(from, this.TimeZone, fieldType);
        var toStr = KintoneConditionFormatter.FormatValue(to, this.TimeZone, fieldType);

        this._conditions.Add($"{field} {lowerOp} {fromStr} and {field} {upperOp} {toStr}");
        return this;
    }

    /// <summary>
    /// フィールドの値が、リストのいずれかに一致する（しない）条件を追加します。
    /// </summary>
    /// <param name="fieldSelector">フィールドを指定する式</param>
    /// <param name="values">比較値のリスト</param>
    /// <param name="valueType">比較値の型</param>
    /// <param name="negate">いずれにも一致しない条件にする場合は true</param>
    /// <returns>KintoneQuery インスタンス</returns>
    /// <exception cref="ArgumentNullException">フィールドセレクターまたは比較値のリストが null の場合にスローされます。</exception>
    /// <exception cref="ArgumentException">比較値のリストが空の場合にスローされます。</exception>
    /// <exception cref="NotSupportedException">条件に使用できない型の場合と、式がフィールドを指定していない場合にスローされます。</exception>
    private KintoneQuery<T> AddInCondition(LambdaExpression fieldSelector, IEnumerable values, Type valueType, bool negate) {
        ArgumentNullException.ThrowIfNull(fieldSelector);
        ArgumentNullException.ThrowIfNull(values);
        ValidateSupportedInType(valueType);

        var (fieldCode, fieldType) = KintoneFieldExpression.ResolveField(fieldSelector.Body)
            ?? throw new NotSupportedException("フィールドセレクタは MemberExpression である必要があります。");

        this._conditions.Add(KintoneConditionFormatter.BuildInCondition(fieldCode, fieldType, values, negate, this.TimeZone));
        return this;
    }

    /// <summary>
    /// In / NotIn の比較値に使用できる型かどうかを確認します。
    /// </summary>
    /// <param name="type">確認する型（リストの場合は要素の型を確認する）</param>
    /// <exception cref="NotSupportedException">使用できない型の場合にスローされます。</exception>
    private static void ValidateSupportedInType(Type type) {
        var elementType = type == typeof(string)
            ? type
            : type.GetInterfaces().Append(type)
                .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                ?.GetGenericArguments()[0] ?? type;
        var underlyingType = Nullable.GetUnderlyingType(elementType) ?? elementType;

        if (!SupportedTypesForEquality.Contains(underlyingType)
            && !SupportedTypesForInOnly.Any(t => t.IsAssignableFrom(underlyingType))) {
            throw new NotSupportedException($"この型の値は In / NotIn の条件に使用できません（現在の型: {type.Name}）。");
        }
    }

    /// <summary>
    /// フィールド名を取得します。
    /// </summary>
    /// <remarks>
    /// このメソッドは、指定されたフィールドセレクターからフィールド名を取得します。
    /// </remarks>
    /// <param name="keySelector">フィールドセレクター</param>
    /// <returns>フィールド名</returns>
    /// <exception cref="ArgumentNullException">keySelector が null の場合にスローされます。</exception>
    /// <exception cref="ArgumentException">keySelector が有効なフィールドを指定していない場合にスローされます。</exception>
    private static string GetFieldName<TValue>(Expression<Func<T, TValue>> keySelector) {
        ArgumentNullException.ThrowIfNull(keySelector);

        return KintoneFieldExpression.ResolveFieldCode(keySelector.Body)
            ?? throw new ArgumentException("無効なフィールド指定です。", nameof(keySelector));
    }
    #endregion
}
