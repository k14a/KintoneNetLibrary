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
    /// レコード Id を指定するフィールド
    /// </summary>
    private const string RecordIdField = "$id";

    /// <summary>
    /// レコード Id のプロパティ名（フィールドコードの既定値も同じ）
    /// </summary>
    private const string RecordIdProperty = "RecordId";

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
        var fieldCode = attribute?.ResolveFieldCode(property!) ?? member.Name;
        // 種類を指定していない場合は、値の型から判断できるように「不明」として扱う
        var fieldType = attribute?.FieldType is KintoneFieldType.Unknown ? null : attribute?.FieldType;
        return (IsRecordId(member, fieldCode) ? RecordIdField : fieldCode, fieldType);
    }

    /// <summary>
    /// モデルの基底クラスの、レコード Id のプロパティ（RecordId とその別名の Id）かどうかを判定します。
    /// </summary>
    /// <remarks>
    /// kintone に <c>RecordId</c> というフィールドはないため、クエリでは <c>$id</c> を使います。
    /// 派生クラスでオーバーライドして別のフィールドコードを指定した場合は、その指定を優先します。
    /// </remarks>
    private static bool IsRecordId(MemberInfo member, string fieldCode) {
        return member.Name is RecordIdProperty or "Id"
            && fieldCode is RecordIdProperty or "Id"
            && member.DeclaringType is { IsGenericType: true } type
            && type.GetGenericTypeDefinition() == typeof(KintoneModelBase<>);
    }
}
