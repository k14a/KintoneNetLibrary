using System.Linq.Expressions;
using System.Reflection;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;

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
    public static string? ResolveFieldCode(Expression expression) => ResolveField(expression)?.FieldCode;

    /// <summary>
    /// 式が指定するプロパティのフィールドコードと、フィールドの種類を取得します。
    /// </summary>
    /// <param name="expression">プロパティを指定する式</param>
    /// <returns>
    /// フィールドコードとフィールドの種類（<see cref="KintoneItemAttribute"/> がない場合は null）。
    /// モデルのプロパティを指定する式でない場合は null
    /// </returns>
    public static (string FieldCode, KintoneFieldType? FieldType)? ResolveField(Expression expression) {
        var current = expression;
        while (true) {
            if (current is UnaryExpression { NodeType: ExpressionType.Convert } unary) {
                current = unary.Operand;
            } else if (current is MemberExpression { Expression: ParameterExpression parameter } member) {
                return ResolveField(parameter.Type, member.Member);
            } else if (current is MemberExpression { Expression: not null } nested) {
                current = nested.Expression;
            } else {
                return null;
            }
        }
    }

    /// <summary>
    /// フィールドコードから、モデルで定義したフィールドの種類を取得します。
    /// </summary>
    /// <param name="modelType">モデルの型</param>
    /// <param name="fieldCode">フィールドコード</param>
    /// <returns>フィールドの種類。モデルで定義していない場合は null</returns>
    public static KintoneFieldType? FindFieldType(Type modelType, string fieldCode) {
        return modelType.GetProperties()
            .Select(p => (Property: p, Attribute: p.GetCustomAttribute<KintoneItemAttribute>()))
            .FirstOrDefault(x => x.Attribute?.ResolveFieldCode(x.Property) == fieldCode)
            .Attribute?.FieldType;
    }

    /// <summary>
    /// モデルのメンバーのフィールドコードと、フィールドの種類を取得します。
    /// </summary>
    /// <param name="modelType">モデルの型</param>
    /// <param name="member">モデルのメンバー</param>
    /// <returns>フィールドコードとフィールドの種類</returns>
    private static (string FieldCode, KintoneFieldType? FieldType) ResolveField(Type modelType, MemberInfo member) {
        // 派生クラスでオーバーライドしたプロパティは、式の中では基底クラスのメンバーになるため、モデルの型から取得し直す
        var property = modelType.GetProperties().FirstOrDefault(p => p.Name == member.Name) ?? member as PropertyInfo;
        var attribute = property?.GetCustomAttribute<KintoneItemAttribute>();
        return (attribute?.ResolveFieldCode(property!) ?? member.Name, attribute?.FieldType);
    }
}
