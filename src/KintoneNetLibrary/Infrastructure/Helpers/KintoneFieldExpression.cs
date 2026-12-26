using System.Linq.Expressions;
using System.Reflection;
using KintoneNetLibrary.Domain.Entities;

namespace KintoneNetLibrary.Infrastructure.Helpers;

/// <summary>
/// モデルのプロパティを指定する式から、フィールドコードを解決するヘルパーです。
/// </summary>
internal static class KintoneFieldExpression {
    /// <summary>
    /// 式が指定するプロパティのフィールドコードを取得します。
    /// </summary>
    /// <remarks>
    /// <c>x.ReleaseDate.Value</c> のようにプロパティの値を参照する式では、モデルのプロパティ（<c>ReleaseDate</c>）を対象にします。
    /// <see cref="KintoneItemAttribute"/> がない場合と、<see cref="KintoneItemAttribute.FieldCode"/> が未指定の場合は、プロパティ名を返します。
    /// </remarks>
    /// <param name="expression">プロパティを指定する式</param>
    /// <returns>フィールドコード。モデルのプロパティを指定する式でない場合は null</returns>
    public static string? ResolveFieldCode(Expression expression) {
        var current = expression;
        while (true) {
            if (current is UnaryExpression { NodeType: ExpressionType.Convert } unary) {
                current = unary.Operand;
            } else if (current is MemberExpression { Expression: ParameterExpression parameter } member) {
                return ResolveFieldCode(parameter.Type, member.Member);
            } else if (current is MemberExpression { Expression: not null } nested) {
                current = nested.Expression;
            } else {
                return null;
            }
        }
    }

    /// <summary>
    /// モデルのメンバーのフィールドコードを取得します。
    /// </summary>
    /// <param name="modelType">モデルの型</param>
    /// <param name="member">モデルのメンバー</param>
    /// <returns>フィールドコード</returns>
    private static string ResolveFieldCode(Type modelType, MemberInfo member) {
        // 派生クラスでオーバーライドしたプロパティは、式の中では基底クラスのメンバーになるため、モデルの型から取得し直す
        var property = modelType.GetProperties().FirstOrDefault(p => p.Name == member.Name) ?? member as PropertyInfo;
        return property?.GetCustomAttribute<KintoneItemAttribute>()?.ResolveFieldCode(property) ?? member.Name;
    }
}
