using System.Text.Json;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using KintoneNetLibrary.Infrastructure.Helpers;
using Xunit;

namespace KintoneNetLibrary.Tests.Entities;

/// <summary>
/// KintoneModelBaseのレコード生成機能（ClearIfNull）のテストクラス。
/// </summary>
public class KintoneModelBaseRecordBuilderTests {
    /// <summary>
    /// テスト用ダミーモデル。
    /// </summary>
    public class DummyModel : KintoneModelBase<DummyModel> {
        public override int AppId { get; init; }
        public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("DummyDomain", "DummyApiToken");

        [KintoneItem(fieldCode: "Number", fieldType: KintoneFieldType.Number)]
        public int? Number { get; set; }

        [KintoneItem(fieldCode: "NumberClearable", fieldType: KintoneFieldType.Number, ClearIfNull = true)]
        public int? NumberClearable { get; set; }

        [KintoneItem(fieldCode: "MultiSelectClearable", fieldType: KintoneFieldType.MultiSelect, ClearIfNull = true)]
        public IEnumerable<string>? MultiSelectClearable { get; set; }

        [KintoneItem(fieldCode: "SubTableUploadable", fieldType: KintoneFieldType.SubTable)]
        public IEnumerable<DummySubTableItem>? SubTableUploadable { get; set; }

        [KintoneItem(fieldCode: "SubTableNotUploadable", fieldType: KintoneFieldType.SubTable, IsUpload = false)]
        public IEnumerable<DummySubTableItem>? SubTableNotUploadable { get; set; }

        [KintoneItem(fieldCode: "DateField", fieldType: KintoneFieldType.Date)]
        public KintoneDateTime DateField { get; set; } = new();
    }

    /// <summary>
    /// サブテーブルの行を表すダミークラス。
    /// </summary>
    public class DummySubTableItem : KintoneSubTableBase {
        [KintoneItem(fieldCode: "Text", fieldType: KintoneFieldType.SingleLineText)]
        public string Text { get; set; } = string.Empty;
    }

    /// <summary>
    /// IsRequired と ClearIfNull を同時に指定した矛盾テスト用のダミーモデル。
    /// </summary>
    public class InvalidDummyModel : KintoneModelBase<InvalidDummyModel> {
        public override int AppId { get; init; }
        public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("DummyDomain", "DummyApiToken");

        [KintoneItem(fieldCode: "RequiredClearable", fieldType: KintoneFieldType.Number, ClearIfNull = true, IsRequired = true)]
        public int? RequiredClearable { get; set; }
    }

    /// <summary>
    /// フィールドの JSON 文字列を取得するヘルパー。
    /// </summary>
    private static string SerializeField(DummyModel model, string fieldCode) {
        var record = model.ToKintoneRecord();
        return JsonSerializer.Serialize(record[fieldCode], DefaultJsonOptions.Default);
    }

    #region <<Test methods>>
    /// <summary>
    /// ClearIfNull が false（デフォルト）の場合、null 値は value キーごと省略される（既存挙動を維持）。
    /// </summary>
    [Fact]
    public void ToKintoneRecordWhenValueIsNullAndClearIfNullFalseOmitsValueKey() {
        var model = new DummyModel { Number = null };

        var json = SerializeField(model, "Number");

        Assert.Equal("{}", json);
    }

    /// <summary>
    /// ClearIfNull が true の場合、null 値は空文字列としてクリア送信される。
    /// </summary>
    [Fact]
    public void ToKintoneRecordWhenValueIsNullAndClearIfNullTrueSendsEmptyString() {
        var model = new DummyModel { NumberClearable = null };

        var json = SerializeField(model, "NumberClearable");

        Assert.Equal("{\"value\":\"\"}", json);
    }

    /// <summary>
    /// ClearIfNull が true でも値が設定されていれば通常通り送信される。
    /// </summary>
    [Fact]
    public void ToKintoneRecordWhenValueIsNotNullAndClearIfNullTrueSendsActualValue() {
        var model = new DummyModel { NumberClearable = 123 };

        var json = SerializeField(model, "NumberClearable");

        Assert.Equal("{\"value\":123}", json);
    }

    /// <summary>
    /// 複数値フィールドで ClearIfNull が true かつ null の場合、空配列としてクリア送信される。
    /// </summary>
    [Fact]
    public void ToKintoneRecordWhenMultiValueFieldIsNullAndClearIfNullTrueSendsEmptyArray() {
        var model = new DummyModel { MultiSelectClearable = null };

        var json = SerializeField(model, "MultiSelectClearable");

        Assert.Equal("{\"value\":[]}", json);
    }

    /// <summary>
    /// IsRequired と ClearIfNull を同時に指定した場合は矛盾した属性定義として例外がスローされる。
    /// </summary>
    [Fact]
    public void ToKintoneRecordWhenIsRequiredAndClearIfNullBothTrueThrows() {
        var model = new InvalidDummyModel();

        Assert.Throws<InvalidOperationException>(() => model.ToKintoneRecord());
    }

    /// <summary>
    /// サブテーブルが IsUpload = false の場合、ToKintoneRecord() の結果へキーが含まれない。
    /// </summary>
    [Fact]
    public void ToKintoneRecordWhenSubTableIsUploadFalseOmitsFieldKey() {
        var model = new DummyModel {
            SubTableNotUploadable = [new DummySubTableItem { Text = "dummy" }]
        };

        var record = model.ToKintoneRecord();

        Assert.False(record.ContainsKey("SubTableNotUploadable"));
    }

    /// <summary>
    /// サブテーブルが IsUpload = true（デフォルト）の場合、ToKintoneRecord() の結果へキーが含まれる（既存挙動を維持）。
    /// </summary>
    [Fact]
    public void ToKintoneRecordWhenSubTableIsUploadTrueIncludesFieldKey() {
        var model = new DummyModel {
            SubTableUploadable = [new DummySubTableItem { Text = "dummy" }]
        };

        var json = SerializeField(model, "SubTableUploadable");

        Assert.Equal("{\"value\":[{\"value\":{\"Text\":{\"value\":\"dummy\"}}}]}", json);
    }

    /// <summary>
    /// 行 Id を持つサブテーブルの行は、行 Id 付きで送信される（#14）。
    /// </summary>
    [Fact]
    public void ToKintoneRecordWhenSubTableRowHasIdSendsId() {
        var model = new DummyModel {
            SubTableUploadable = [new DummySubTableItem { Id = "55", Text = "dummy" }]
        };

        var json = SerializeField(model, "SubTableUploadable");

        Assert.Equal("{\"value\":[{\"id\":\"55\",\"value\":{\"Text\":{\"value\":\"dummy\"}}}]}", json);
    }

    /// <summary>
    /// 更新では行 Id を送信し、新規作成では別のレコードの行 Id を送信しない（#14）。
    /// </summary>
    [Fact]
    public void BuildJsonSendsSubTableRowIdOnlyOnUpdate() {
        var model = new DummyModel {
            RecordId = "1",
            SubTableUploadable = [new DummySubTableItem { Id = "55", Text = "dummy" }]
        };

        Assert.Contains("\"id\":\"55\"", KintoneRequestBuilder.BuildUpdateJson([model]));
        Assert.DoesNotContain("\"id\"", KintoneRequestBuilder.BuildCreateJson([model]));
    }

    /// <summary>
    /// 日付フィールドに KintoneDateTime を使った場合、時刻や時差の変換を含めず日付だけを送信する。
    /// </summary>
    [Fact]
    public void ToKintoneRecordWhenDateFieldIsKintoneDateTimeSendsDateOnly() {
        var model = new DummyModel { DateField = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Local) };

        Assert.Equal("{\"value\":\"2026-01-01\"}", SerializeField(model, "DateField"));
    }

    /// <summary>
    /// 日付フィールドに KintoneDateTime を使った場合も、値を読み込み、同じ日付を送信できる（#24）。
    /// </summary>
    [Fact]
    public void DateFieldAsKintoneDateTimeKeepsDateAfterLoad() {
        using var document = JsonDocument.Parse("{\"value\":\"2026-01-02\"}");
        var model = new DummyModel();

        model.LoadFromJsonDictionary(new Dictionary<string, JsonElement> { ["DateField"] = document.RootElement });

        Assert.Equal(new DateTime(2026, 1, 2), model.DateField.Value);
        Assert.Equal(KintoneFieldType.Date, model.DateField.FieldType);
        Assert.Equal("{\"value\":\"2026-01-02\"}", SerializeField(model, "DateField"));
    }
    #endregion
}
