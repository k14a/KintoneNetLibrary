using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using Xunit;

namespace KintoneNetLibrary.Tests.Helpers.Queries;

/// <summary>
/// プロパティ名とフィールドコードが異なるモデルのクエリのテストクラス（#16）。
/// </summary>
public class KintoneQueryFieldCodeTests {
    private static KintoneQuery<TaskModel> Query() => new();

    /// <summary>
    /// Where の条件にフィールドコードが使われることをテストします。
    /// </summary>
    [Fact]
    public void WhereUsesFieldCode() {
        Assert.Equal("優先度 = \"高\"", Query().Where(x => x.Priority == "高").Build());
        Assert.Equal("優先度 = \"高\"", Query().Where(x => "高" == x.Priority).Build());
        Assert.Equal("見積 >= 10", Query().Where(x => x.Estimate >= 10).Build());
        Assert.Equal("見積 >= 10", Query().Where(x => x.Estimate!.Value >= 10).Build());

        var values = new List<string> { "高", "中" };
        Assert.Equal("優先度 in (\"高\", \"中\")", Query().Where(x => values.Contains(x.Priority)).Build());
        Assert.Equal("分類 in (\"高\", \"中\")", Query().Where(x => x.Categories.Any(c => values.Contains(c))).Build());
    }

    /// <summary>
    /// フィールドを式で指定するメソッドにフィールドコードが使われることをテストします。
    /// </summary>
    [Fact]
    public void SelectorMethodsUseFieldCode() {
        Assert.Equal("優先度 in (\"高\")", Query().In(x => x.Priority, "高").Build());
        Assert.Equal("優先度 not in (\"高\")", Query().NotIn(x => x.Priority, "高").Build());
        Assert.Equal("見積 = null", Query().IsNull(x => x.Estimate).Build());
        Assert.Equal("見積 != null", Query().IsNotNull(x => x.Estimate).Build());
        Assert.Equal("order by 優先度 asc, 見積 desc",
            Query().OrderBy(x => x.Priority).ThenByDescending(x => x.Estimate).Build());
        Assert.Equal("見積", FieldRef<TaskModel>.Create(x => x.Estimate!).FieldName);
    }

    /// <summary>
    /// 値を参照する式（.Value）でも、モデルのプロパティのフィールドコードが使われることをテストします。
    /// </summary>
    [Fact]
    public void ValueAccessUsesModelProperty() {
        var values = new List<int> { 1, 2 };
        Assert.Equal("見積 in (1, 2)", Query().Where(x => values.Contains(x.Estimate!.Value)).Build());
        Assert.Equal("order by 見積 asc", Query().OrderBy(x => x.Estimate!.Value).Build());
    }

    /// <summary>
    /// フィールドコードの指定がないプロパティは、プロパティ名が使われることをテストします。
    /// </summary>
    [Fact]
    public void PropertyNameIsUsedWithoutFieldCode() {
        Assert.Equal("Plain = \"a\" and TypeOnly = \"b\"",
            Query().Where(x => x.Plain == "a" && x.TypeOnly == "b").Build());
    }

    /// <summary>
    /// 派生クラスでオーバーライドしたプロパティは、派生クラスのフィールドコードが使われることをテストします。
    /// </summary>
    [Fact]
    public void OverriddenPropertyUsesDerivedFieldCode() {
        Assert.Equal("状態 = \"完了\"", Query().Where(x => x.Status == "完了").Build());
    }

    /// <summary>
    /// レコード Id のプロパティは、$id として出力することを確認します。
    /// </summary>
    [Fact]
    public void RecordIdUsesIdField() {
        var ids = new[] { "1", "2" };

        Assert.Equal("$id = \"5\"", Query().Where(x => x.RecordId == "5").Build());
        Assert.Equal("$id = \"5\"", Query().Where(x => x.Id == "5").Build());
        Assert.Equal("$id in (\"1\", \"2\")", Query().Where(x => ids.Contains(x.RecordId)).Build());
        Assert.Equal("$id in (\"1\", \"2\")", Query().In(x => x.RecordId, ids).Build());
        Assert.Equal("order by $id asc", Query().OrderBy(x => x.RecordId).Build().Trim());
    }

    /// <summary>
    /// レコード Id のプロパティをオーバーライドしてフィールドコードを指定した場合は、その指定を使うことを確認します。
    /// </summary>
    [Fact]
    public void OverriddenRecordIdUsesSpecifiedFieldCode() {
        Assert.Equal("番号 = \"5\"", new KintoneQuery<NumberedModel>().Where(x => x.RecordId == "5").Build());
    }

    private sealed class NumberedModel : KintoneModelBase<NumberedModel> {
        public override int AppId { get; init; } = 1;
        public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("example.cybozu.com", "token");

        [KintoneItem("番号")]
        public override string? RecordId { get; set; }
    }

    private sealed class TaskModel : KintoneModelBase<TaskModel> {
        public override int AppId { get; init; } = 1;
        public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("example.cybozu.com", "token");

        [KintoneItem("優先度", KintoneFieldType.RadioButton)]
        public string Priority { get; set; } = string.Empty;

        [KintoneItem("見積", KintoneFieldType.Number)]
        public int? Estimate { get; set; }

        [KintoneItem("分類", KintoneFieldType.MultiSelect)]
        public List<string> Categories { get; set; } = [];

        [KintoneItem("状態")]
        public override string Status { get; set; } = string.Empty;

        [KintoneItem(fieldType: KintoneFieldType.SingleLineText)]
        public string TypeOnly { get; set; } = string.Empty;

        public string Plain { get; set; } = string.Empty;
    }
}
