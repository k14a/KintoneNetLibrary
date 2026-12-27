using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Entities;

namespace KintoneNetLibrary.Infrastructure.Helpers;

/// <summary>
/// Kintoneのクエリ文字列を生成するためのExpressionVisitor
/// </summary>
public class KintoneExpressionVisitor : ExpressionVisitor {
    private readonly StringBuilder _queryBuilder = new();
    /// <summary>
    /// 日付時刻のタイムゾーン設定（デフォルトはローカルタイムゾーン）
    /// </summary>
    public TimeZoneInfo TimeZone { get; set; } = TimeZoneInfo.Local;

    /// <summary>
    /// 指定された式からKintoneのクエリ文字列を生成します。
    /// </summary>
    /// <param name="expression">式</param>
    /// <returns>生成されたクエリ文字列</returns>
    public string ToQueryString(Expression expression) {
        this._queryBuilder.Clear();
        this.Visit(ExpandNegation(expression, negate: false));
        return this._queryBuilder.ToString();
    }

    /// <summary>
    /// Convert 演算子を解除して中身の式を取得します。
    /// </summary>
    /// <param name="expr">式</param>
    /// <returns>変換解除後の式</returns>
    private static Expression UnwrapConvert(Expression expr) {
        while (expr is UnaryExpression unary && expr.NodeType == ExpressionType.Convert) {
            expr = unary.Operand;
        }
        return expr;
    }

    /// <summary>
    /// 論理演算に対する否定を、個々の条件に対する否定に展開します。
    /// </summary>
    /// <remarks>
    /// kintone のクエリには条件全体を否定する演算子がないため、<c>!(a &amp;&amp; b)</c> を <c>!a || !b</c> のように書き換えます。
    /// </remarks>
    /// <param name="expr">展開する式</param>
    /// <param name="negate">式全体を否定する場合は true</param>
    /// <returns>否定が個々の条件にだけ付いた式</returns>
    private static Expression ExpandNegation(Expression expr, bool negate) {
        if (expr is UnaryExpression { NodeType: ExpressionType.Not } not && not.Type == typeof(bool)) {
            return ExpandNegation(not.Operand, !negate);
        }

        if (expr is BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse } logical) {
            var left = ExpandNegation(logical.Left, negate);
            var right = ExpandNegation(logical.Right, negate);
            return (logical.NodeType == ExpressionType.AndAlso) != negate
                ? Expression.AndAlso(left, right)
                : Expression.OrElse(left, right);
        }

        return negate ? Expression.Not(expr) : expr;
    }

    /// <summary>
    /// 論理演算の片側の式を処理します。AND の中にある OR は、優先順位が変わらないよう括弧で囲みます。
    /// </summary>
    /// <param name="operand">処理する式</param>
    /// <param name="parentType">親の論理演算の種類</param>
    private void VisitLogicalOperand(Expression operand, ExpressionType parentType) {
        var needsParentheses = parentType == ExpressionType.AndAlso && operand.NodeType == ExpressionType.OrElse;
        if (needsParentheses) { this._queryBuilder.Append('('); }
        this.Visit(operand);
        if (needsParentheses) { this._queryBuilder.Append(')'); }
    }

    /// <summary>
    /// バイナリ式を処理します。
    /// </summary>
    /// <param name="node">バイナリ式のノード</param>
    /// <returns>処理後の式</returns>
    /// <exception cref="NotSupportedException">サポートされていない式の場合にスローされます</exception>
    protected override Expression VisitBinary(BinaryExpression node) {
        // 論理演算（AND/OR）なら再帰的に処理
        if (node.NodeType == ExpressionType.AndAlso || node.NodeType == ExpressionType.OrElse) {
            this.VisitLogicalOperand(node.Left, node.NodeType);
            this._queryBuilder.Append(node.NodeType == ExpressionType.AndAlso ? " and " : " or ");
            this.VisitLogicalOperand(node.Right, node.NodeType);
            return node;
        }

        this.AppendComparison(node, node.NodeType);
        return node;
    }

    /// <summary>
    /// 比較式をクエリに追加します。
    /// </summary>
    /// <param name="node">比較式のノード</param>
    /// <param name="operatorType">出力する演算子の種類（否定の場合は、ノードの演算子とは異なる）</param>
    /// <exception cref="NotSupportedException">フィールドと値の比較ではない場合にスローされます</exception>
    private void AppendComparison(BinaryExpression node, ExpressionType operatorType) {
        // Convert を解除して中身を取り出す
        var left = UnwrapConvert(node.Left);
        var right = UnwrapConvert(node.Right);

        // 左右の MemberExpression を抽出
        bool isLeftMember = TryUnwrapMemberExpression(left, out var leftMember);
        bool isRightMember = TryUnwrapMemberExpression(right, out var rightMember);

        if (isLeftMember && !isRightMember) {
            this.Visit(leftMember); // フィールド
            this._queryBuilder.Append(GetOperator(operatorType));
            this.Visit(right); // 値
        } else if (!isLeftMember && isRightMember) {
            this.Visit(rightMember); // フィールド
            this._queryBuilder.Append(GetOperator(FlipOperator(operatorType)));
            this.Visit(left); // 値
        } else {
            throw new NotSupportedException(
                $"フィールドが左右どちらにも見つかりません。サポートされていない式構造です。\nLeft: {left}\nRight: {right}");
        }
    }

    /// <summary>
    /// 単項式を処理します。
    /// </summary>
    /// <param name="node">単項式のノード</param>
    /// <returns>処理後の式</returns>
    /// <exception cref="NotSupportedException">クエリに変換できない単項演算子の場合にスローされます</exception>
    protected override Expression VisitUnary(UnaryExpression node) {
        // 型変換は値に影響しないため、中身をそのまま処理する
        if (node.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.Quote) {
            return base.VisitUnary(node);
        }

        if (node.NodeType == ExpressionType.Not) {
            var operand = UnwrapConvert(node.Operand);

            if (operand is BinaryExpression binary) {
                this.AppendComparison(binary, NegateOperator(binary.NodeType));
                return node;
            }

            if (operand is MethodCallExpression methodCall && this.TryAppendInCondition(methodCall, negate: true)) {
                return node;
            }
        }

        // フィールドを含まない式（-value など）は、演算子を適用した値を出力する
        Exception? error = null;
        if (!ParameterFinder.Contains(node) && EvaluateExpression(node, out error) is { } value) {
            this._queryBuilder.Append(this.FormatValue(value));
            return node;
        }

        throw new NotSupportedException($"未対応の単項演算子です: {node}", error);
    }

    /// <summary>
    /// MemberExpression をアンラップして取得します。
    /// </summary>
    /// <param name="expr">式</param>
    /// <param name="memberExpr">アンラップされたMemberExpression</param>
    /// <returns>アンラップに成功した場合はtrue、それ以外はfalse</returns>
    private static bool TryUnwrapMemberExpression(Expression expr, out MemberExpression? memberExpr) {
        memberExpr = null;

        while (expr is MemberExpression me) {
            if (me.Expression is ParameterExpression) {
                memberExpr = me;
                return true;
            }

            expr = me.Expression!;
        }

        return false;
    }

    /// <summary>
    /// メンバー式を処理します。
    /// </summary>
    /// <param name="node">メンバー式のノード</param>
    /// <returns>処理後の式</returns>
    /// <exception cref="NotSupportedException">サポートされていない式の場合にスローされます</exception>
    protected override Expression VisitMember(MemberExpression node) {
        // x.ReleaseDate! のような UnaryExpression 経由の MemberAccess に対応
        if (node.Expression is ParameterExpression) {
            var fieldName = GetFieldNameFromMemberExpression(node);
            this._queryBuilder.Append(fieldName);
            return node;
        }

        // 定数やクロージャ参照もサポート（値取得）
        if (node.Expression is ConstantExpression constantExpr) {
            object? container = constantExpr.Value;
            object? value = node.Member switch {
                FieldInfo fi => fi.GetValue(container),
                PropertyInfo pi => pi.GetValue(container),
                _ => null
            };

            if (value != null) {
                this._queryBuilder.Append(this.FormatValue(value));
                return node;
            }
        }

        throw new NotSupportedException($"未対応の式です: {node}");
    }

    /// <summary>
    /// 定数式を処理します。
    /// </summary>
    /// <param name="node">定数式のノード</param>
    /// <returns>処理後の式</returns>
    protected override Expression VisitConstant(ConstantExpression node) {
        if (node.Value == null) {
            this._queryBuilder.Append("null");
        } else if (node.Value is string str) {
            this._queryBuilder.Append(KintoneQueryValue.Quote(str));
        } else if (node.Value is DateTime dt) {
            if (dt.Kind == DateTimeKind.Unspecified) {
                dt = TimeZoneInfo.ConvertTimeToUtc(dt, this.TimeZone);
            } else {
                dt = dt.ToUniversalTime();
            }
            this._queryBuilder.Append($"\"{dt:yyyy-MM-ddTHH:mm:ssZ}\"");
        } else if (node.Value is TimeOnly t) {
            this._queryBuilder.Append($"\"{t:HH:mm}\"");
        } else if (node.Value is bool b) {
            this._queryBuilder.Append(b.ToString().ToLowerInvariant());
        } else {
            // 数値などはそのまま出力
            this._queryBuilder.Append(Convert.ToString(node.Value, System.Globalization.CultureInfo.InvariantCulture));
        }

        return node;
    }
    /// <summary>
    /// 新しい式を処理します。
    /// </summary>
    /// <param name="node">新しい式のノード</param>
    /// <returns>処理後の式</returns>
    /// <exception cref="NotSupportedException">サポートされていない式の場合にスローされます</exception>
    protected override Expression VisitNew(NewExpression node) {
        // コンストラクタ式を評価して値を取得
        var value = EvaluateExpression(node, out var error);

        if (value != null) {
            this._queryBuilder.Append(this.FormatValue(value));
            return node;
        }

        throw new NotSupportedException($"未対応の new 式です: {node}", error);
    }
    /// <summary>
    /// メンバー名を取得します。
    /// </summary>
    /// <param name="node">メンバー式のノード</param>
    /// <returns>メンバー名</returns>
    private static string GetMemberName(MemberExpression node) {
        if (node.Expression is MemberExpression inner) {
            return $"{GetMemberName(inner)}.{node.Member.Name}";
        }

        return node.Member.Name;
    }
    /// <summary>
    /// 式を評価して値を取得します。
    /// </summary>
    /// <param name="expr">評価する式</param>
    /// <param name="error">評価に失敗した場合の例外</param>
    /// <returns>評価結果の値（評価に失敗した場合は null）</returns>
    private static object? EvaluateExpression(Expression expr, out Exception? error) {
        error = null;
        try {
            var lambda = Expression.Lambda(expr);
            var compiled = lambda.Compile();
            return compiled.DynamicInvoke();
        } catch (Exception ex) {
            error = ex is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner : ex;
            return null;
        }
    }
    /// <summary>
    /// メソッド呼び出し式を処理します。
    /// </summary>
    /// <param name="node">メソッド呼び出し式のノード</param>
    /// <returns>処理後の式</returns>
    /// <exception cref="NotSupportedException">サポートされていない式の場合にスローされます</exception>
    protected override Expression VisitMethodCall(MethodCallExpression node) {
        return this.TryAppendInCondition(node, negate: false) ? node : base.VisitMethodCall(node);
    }

    /// <summary>
    /// リストに含まれるかを判定するメソッド呼び出しを、in / not in の条件としてクエリに追加します。
    /// </summary>
    /// <param name="node">メソッド呼び出し式のノード</param>
    /// <param name="negate">not in で出力する場合は true</param>
    /// <returns>条件を追加した場合は true、対応していないメソッド呼び出しの場合は false</returns>
    /// <exception cref="NotSupportedException">文字列の部分一致（string.Contains）の場合にスローされます</exception>
    private bool TryAppendInCondition(MethodCallExpression node, bool negate) {
        // string.Contains は禁止例（そのまま例外）
        if (node.Method.Name == nameof(string.Contains) && node.Method.DeclaringType == typeof(string)) {
            throw new NotSupportedException("Kintoneの仕様上、like演算子は英数字での部分一致には対応していません。");
        }

        // Enumerable.Contains または IList.Contains の変換処理
        if (node.Method.Name == "Contains") {
            Expression? collection = null;
            Expression? memberAccess = null;

            if (node.Object != null && node.Arguments.Count == 1) {
                // list.Contains(x.Field)
                collection = node.Object;
                memberAccess = node.Arguments[0];
            } else if (node.Object == null && node.Arguments.Count == 2) {
                // Enumerable.Contains(list, x.Field)
                collection = node.Arguments[0];
                memberAccess = node.Arguments[1];
            }

            if (collection != null && memberAccess != null) {
                try {
                    var fieldName = GetFieldNameFromMemberExpression(memberAccess);

                    var evaluated = EvaluateExpression(UnwrapSpanConversion(collection), out _);

                    if (evaluated is System.Collections.IEnumerable values) {
                        this.AppendInCondition(fieldName, values, negate);
                        return true;
                    }
                } catch (NotSupportedException) {
                    // フィールド名が取得できなかった → 無視して次の可能性へ
                }
            }
        }

        // 新規追加：Anyの変換処理
        if (node.Method.Name == "Any" && node.Arguments.Count == 2) {
            // 例: x.MultiSelector.Any(s => list.Contains(s))
            // node.Object は null (staticメソッド呼び出し)
            // node.Arguments[0]: 対象のコレクション (x.MultiSelector)
            // node.Arguments[1]: ラムダ式 (s => list.Contains(s))

            var collectionExpr = node.Arguments[0];
            var rawPredicate = node.Arguments[1];
            var predicate = (rawPredicate is UnaryExpression unary && unary.NodeType == ExpressionType.Quote
                ? unary.Operand
                : rawPredicate) as LambdaExpression;

            if (predicate != null && predicate.Body is MethodCallExpression predicateMethodCall) {
                // predicate の中身が list.Contains(s) か確認
                if (predicateMethodCall.Method.Name == "Contains") {
                    // コレクション式を取り出す
                    Expression? collectionSource = predicateMethodCall.Object;
                    if (collectionSource == null && predicateMethodCall.Arguments.Count >= 1) {
                        collectionSource = UnwrapSpanConversion(predicateMethodCall.Arguments[0]);
                    }

                    if (collectionSource != null) {
                        var evaluated = EvaluateExpression(collectionSource, out _);
                        if (evaluated is System.Collections.IEnumerable rawValues && collectionExpr is MemberExpression memberExpr) {
                            var fieldName = GetFieldNameFromMemberExpression(memberExpr);
                            this.AppendInCondition(fieldName, rawValues, negate);
                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// 配列からスパンへの変換を解除して、元の配列の式を取得します。
    /// </summary>
    /// <remarks>
    /// .NET 10 では <c>array.Contains(value)</c> が <c>MemoryExtensions.Contains(ReadOnlySpan&lt;T&gt;.op_Implicit(array), value)</c> になる場合があり、
    /// スパンのままでは値を評価できないため、元の配列を取り出します。
    /// </remarks>
    /// <param name="expr">コレクションの式</param>
    /// <returns>変換解除後の式</returns>
    private static Expression UnwrapSpanConversion(Expression expr) {
        if (expr is MethodCallExpression { Method.Name: "AsSpan" or "AsReadOnlySpan" or "op_Implicit" } conversion) {
            return conversion.Object ?? conversion.Arguments[0];
        }

        return expr;
    }

    /// <summary>
    /// in / not in の条件をクエリに追加します。
    /// </summary>
    /// <param name="fieldName">フィールドコード</param>
    /// <param name="values">比較値のリスト</param>
    /// <param name="negate">not in で出力する場合は true</param>
    private void AppendInCondition(string fieldName, System.Collections.IEnumerable values, bool negate) {
        this._queryBuilder.Append(fieldName);
        this._queryBuilder.Append(negate ? " not in (" : " in (");
        this._queryBuilder.Append(string.Join(", ", values.Cast<object?>().Select(this.FormatValue)));
        this._queryBuilder.Append(')');
    }

    /// <summary>
    /// 新しい式を処理します。
    /// </summary>
    /// <param name="node">拡張式のノード</param>
    /// <returns>処理後の式</returns>
    protected override Expression VisitExtension(Expression node) {
        if (node is KintoneSpecialFieldExpression special) {
            this._queryBuilder.Append(special.FieldName);
            return node;
        }

        return base.VisitExtension(node);
    }
    /// <summary>
    /// 値をフォーマットします。
    /// </summary>
    /// <param name="value">フォーマットする値</param>
    /// <returns>フォーマット後の文字列</returns>
    private string FormatValue(object? value) {
        return value switch {
            null => "null",
            TimeOnly t => $"\"{t:HH:mm}\"", // ← 追加
            string s => KintoneQueryValue.Quote(s),
            bool b => b.ToString().ToLowerInvariant(),
            DateTime dt when dt.Kind == DateTimeKind.Unspecified
                => $"\"{TimeZoneInfo.ConvertTimeToUtc(dt, this.TimeZone):yyyy-MM-ddTHH:mm:ssZ}\"",
            DateTime dt => $"\"{dt.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ}\"",
            KintoneDateTime kdt => $"\"{kdt.Value.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ}\"",
            KintoneTimeOnly kto => $"\"{kto.Value}\"",
            int or long or float or double or decimal => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!,
            _ => KintoneQueryValue.Quote(value.ToString())
        };
    }

    /// <summary>
    /// MemberExpression からフィールド名を取得します。
    /// KintoneSpecialFieldExpression もサポートします。
    /// それ以外の式の場合は例外をスローします。
    /// フィールド名の取得に失敗した場合も例外をスローします。
    /// </summary>
    /// <param name="expr">評価する式</param>
    /// <returns>取得したフィールド名</returns>
    /// <exception cref="NotSupportedException">サポートされていない式の場合にスローされます</exception>
    private static string GetFieldNameFromMemberExpression(Expression expr) {
        return expr switch {
            KintoneSpecialFieldExpression specialExpr => specialExpr.FieldName,
            _ => KintoneFieldExpression.ResolveFieldCode(expr)
                ?? throw new NotSupportedException($"フィールドとして使用できない式です: {expr}"),
        };
    }
    /// <summary>
    /// 演算子に対応するKintoneクエリ文字列を取得します。
    /// </summary>
    /// <param name="nodeType">演算子の種類</param>
    /// <returns>対応するKintoneクエリ文字列</returns>
    /// <exception cref="NotSupportedException">サポートされていない演算子の場合にスローされます</exception>
    private static string GetOperator(ExpressionType nodeType) => nodeType switch {
        ExpressionType.Equal => " = ",
        ExpressionType.NotEqual => " != ",
        ExpressionType.GreaterThan => " > ",
        ExpressionType.GreaterThanOrEqual => " >= ",
        ExpressionType.LessThan => " < ",
        ExpressionType.LessThanOrEqual => " <= ",
        ExpressionType.AndAlso => " and ",
        ExpressionType.OrElse => " or ",
        _ => throw new NotSupportedException($"未対応の演算子: {nodeType}")
    };
    /// <summary>
    /// 演算子を反転します。
    /// </summary>
    /// <param name="op">反転する演算子</param>
    /// <returns>反転後の演算子</returns>
    private static ExpressionType FlipOperator(ExpressionType op) => op switch {
        ExpressionType.GreaterThan => ExpressionType.LessThan,
        ExpressionType.GreaterThanOrEqual => ExpressionType.LessThanOrEqual,
        ExpressionType.LessThan => ExpressionType.GreaterThan,
        ExpressionType.LessThanOrEqual => ExpressionType.GreaterThanOrEqual,
        _ => op
    };

    /// <summary>
    /// 比較演算子を否定します。
    /// </summary>
    /// <param name="op">否定する演算子</param>
    /// <returns>否定した演算子</returns>
    /// <exception cref="NotSupportedException">比較演算子ではない場合にスローされます</exception>
    private static ExpressionType NegateOperator(ExpressionType op) => op switch {
        ExpressionType.Equal => ExpressionType.NotEqual,
        ExpressionType.NotEqual => ExpressionType.Equal,
        ExpressionType.GreaterThan => ExpressionType.LessThanOrEqual,
        ExpressionType.GreaterThanOrEqual => ExpressionType.LessThan,
        ExpressionType.LessThan => ExpressionType.GreaterThanOrEqual,
        ExpressionType.LessThanOrEqual => ExpressionType.GreaterThan,
        _ => throw new NotSupportedException($"否定に対応していない演算子: {op}")
    };

    /// <summary>
    /// 式がラムダ式の引数（モデル）を参照しているかを調べるクラス
    /// </summary>
    private sealed class ParameterFinder : ExpressionVisitor {
        private bool _found;

        /// <summary>
        /// 式がラムダ式の引数を参照しているかを判定します。
        /// </summary>
        /// <param name="expression">調べる式</param>
        /// <returns>参照している場合は true</returns>
        public static bool Contains(Expression expression) {
            var finder = new ParameterFinder();
            finder.Visit(expression);
            return finder._found;
        }

        /// <summary>
        /// ラムダ式の引数を見つけたことを記録します。
        /// </summary>
        /// <param name="node">引数のノード</param>
        /// <returns>引数のノード</returns>
        protected override Expression VisitParameter(ParameterExpression node) {
            this._found = true;
            return node;
        }
    }
}

/// <summary>
/// Kintoneの特殊なフィールドを表す式
/// </summary>
/// <param name="fieldName">フィールド名</param>
public class KintoneSpecialFieldExpression(string fieldName) : Expression {
    /// <summary>
    /// フィールド名
    /// </summary>
    public string FieldName { get; } = fieldName;

    /// <summary>
    /// 式の種類を取得します。
    /// </summary>
    public override ExpressionType NodeType => ExpressionType.Extension;
    /// <summary>
    /// 式の型を取得します。
    /// </summary>
    public override Type Type => typeof(string);
}
