using System.Text.Json;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using KintoneNetLibrary.Infrastructure.Helpers;
using Xunit;

namespace KintoneNetLibrary.Tests.Entities;

/// <summary>
/// KintoneItemAttribute の FieldCode を省略した場合に、読み込み・書き込み・更新キーのいずれでもプロパティ名がフィールドコードとして使われることを検証するテストクラス。
/// </summary>
public class KintoneItemAttributeFieldCodeTests {
    #region <<Test methods>>
    /// <summary>
    /// FieldCode が指定されていればその値を、省略されていればプロパティ名を返すことを検証します。
    /// </summary>
    [Fact]
    public void ResolveFieldCodeReturnsFieldCodeOrPropertyName() {
        var codeProp = typeof(FieldCodeOmittedModel).GetProperty(nameof(FieldCodeOmittedModel.Code))!;
        var labelProp = typeof(FieldCodeOmittedModel).GetProperty(nameof(FieldCodeOmittedModel.Label))!;

        Assert.Equal("Code", GetAttribute(codeProp).ResolveFieldCode(codeProp));
        Assert.Equal("表示名", GetAttribute(labelProp).ResolveFieldCode(labelProp));
    }

    /// <summary>
    /// FieldCode を省略したプロパティが、レコードの読み込み時にプロパティ名のフィールドから読み込まれることを検証します。
    /// </summary>
    [Fact]
    public void LoadFromJsonDictionaryUsesPropertyNameWhenFieldCodeOmitted() {
        using var doc = JsonDocument.Parse("""
        {
            "$id": { "type": "__ID__", "value": "10" },
            "Code": { "type": "SINGLE_LINE_TEXT", "value": "C1" },
            "Name": { "type": "SINGLE_LINE_TEXT", "value": "名前1" },
            "表示名": { "type": "SINGLE_LINE_TEXT", "value": "ラベル1" }
        }
        """);
        var dict = doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());

        var model = new FieldCodeOmittedModel();
        model.LoadFromJsonDictionary(dict);

        Assert.Equal("10", model.RecordId);
        Assert.Equal("C1", model.Code);
        Assert.Equal("名前1", model.Name);
        Assert.Equal("ラベル1", model.Label);
    }

    /// <summary>
    /// FieldCode を省略したプロパティが、送信するレコードではプロパティ名のフィールドとして出力されることを検証します。
    /// </summary>
    [Fact]
    public void ToKintoneRecordUsesPropertyNameWhenFieldCodeOmitted() {
        var model = new FieldCodeOmittedModel { Code = "C1", Name = "名前1", Label = "ラベル1" };

        var record = model.ToKintoneRecord();

        Assert.False(record.ContainsKey(string.Empty));
        Assert.True(record.ContainsKey("Code"));
        Assert.True(record.ContainsKey("Name"));
        Assert.True(record.ContainsKey("表示名"));
    }

    /// <summary>
    /// 更新キーの FieldCode を省略した場合、更新リクエストの updateKey にプロパティ名が使われ、レコード本体からは除かれることを検証します。
    /// </summary>
    [Fact]
    public void BuildUpdateJsonUsesPropertyNameForUpdateKeyWhenFieldCodeOmitted() {
        var model = new FieldCodeOmittedModel { Code = "C1", Name = "名前1", Label = "ラベル1" };

        using var doc = JsonDocument.Parse(KintoneRequestBuilder.BuildUpdateJson<FieldCodeOmittedModel>([model]));
        var record = doc.RootElement.GetProperty("records")[0];

        Assert.Equal("Code", record.GetProperty("updateKey").GetProperty("field").GetString());
        Assert.Equal("C1", record.GetProperty("updateKey").GetProperty("value").GetString());
        Assert.False(record.GetProperty("record").TryGetProperty("Code", out _));
        Assert.True(record.GetProperty("record").TryGetProperty("Name", out _));
    }
    #endregion

    #region <<Private method(s)>>
    /// <summary>
    /// プロパティに付与された KintoneItemAttribute を取得します。
    /// </summary>
    /// <param name="prop">プロパティ</param>
    /// <returns>KintoneItemAttribute</returns>
    private static KintoneItemAttribute GetAttribute(System.Reflection.PropertyInfo prop) {
        return (KintoneItemAttribute)Attribute.GetCustomAttribute(prop, typeof(KintoneItemAttribute))!;
    }
    #endregion
}

/// <summary>
/// テスト用のモデルクラスです。更新キー Code と Name は FieldCode を省略し、Label のみ FieldCode を指定しています。
/// </summary>
internal class FieldCodeOmittedModel : KintoneModelBase<FieldCodeOmittedModel> {
    public override int AppId { get; init; } = 9999;
    public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("example.cybozu.com", "dummyApiToken");

    [KintoneItem(fieldType: KintoneFieldType.SingleLineText, isKey: true)]
    public string Code { get; set; } = string.Empty;
    [KintoneItem(fieldType: KintoneFieldType.SingleLineText)]
    public string Name { get; set; } = string.Empty;
    [KintoneItem(fieldCode: "表示名", fieldType: KintoneFieldType.SingleLineText)]
    public string Label { get; set; } = string.Empty;
}
