using System.Text.Json;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using Xunit;

namespace KintoneNetLibrary.Tests.Entities;

/// <summary>
/// システムフィールドの読み込みのテスト
/// </summary>
public class KintoneModelBaseSystemFieldTests {
    /// <summary>
    /// システムフィールドを独自に定義していないモデル
    /// </summary>
    private class PlainModel : KintoneModelBase<PlainModel> {
        public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("example.cybozu.com", "dummy");
        public override int AppId { get; init; } = 1;
    }

    /// <summary>
    /// システムフィールドを属性付きでオーバーライドしたモデル
    /// </summary>
    private class OverrideModel : KintoneModelBase<OverrideModel> {
        public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("example.cybozu.com", "dummy");
        public override int AppId { get; init; } = 1;

        [KintoneItem(fieldCode: "my_status", fieldType: KintoneFieldType.DropDown)]
        public override string Status { get; set; } = string.Empty;

        [KintoneItem(isDownload: false)]
        public override KintoneUser CreatedBy { get; set; } = new();
    }

    private static T Load<T>(string json) where T : KintoneModelBase<T>, new() {
        var model = new T();
        model.LoadFromJsonDictionary(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!);
        return model;
    }

    private static string BuildJson(string createdTime, string updatedTime, string creator, string modifier, string status, string assignee) => $$"""
        {
          "$id": { "type": "__ID__", "value": "10" },
          "$revision": { "type": "__REVISION__", "value": "7" },
          "{{createdTime}}": { "type": "CREATED_TIME", "value": "2026-01-02T03:04:00Z" },
          "{{updatedTime}}": { "type": "UPDATED_TIME", "value": "2026-02-03T04:05:00Z" },
          "{{creator}}": { "type": "CREATOR", "value": { "code": "user1", "name": "ユーザー1" } },
          "{{modifier}}": { "type": "MODIFIER", "value": { "code": "user2", "name": "ユーザー2" } },
          "{{status}}": { "type": "STATUS", "value": "処理中" },
          "{{assignee}}": { "type": "STATUS_ASSIGNEE", "value": [ { "code": "user3", "name": "ユーザー3" }, { "code": "user4", "name": "ユーザー4" } ] }
        }
        """;

    /// <summary>
    /// フィールドコードが日本語・英語の既定値や独自の値でも、システムフィールドが読み込まれることを確認します。
    /// </summary>
    [Theory]
    [InlineData("作成日時", "更新日時", "作成者", "更新者", "ステータス", "作業者")]
    [InlineData("Created_datetime", "Updated_datetime", "Created_by", "Updated_by", "Status", "Assignee")]
    [InlineData("c1", "c2", "c3", "c4", "c5", "c6")]
    public void SystemFieldsAreLoaded(string createdTime, string updatedTime, string creator, string modifier, string status, string assignee) {
        var model = Load<PlainModel>(BuildJson(createdTime, updatedTime, creator, modifier, status, assignee));

        Assert.Equal("10", model.RecordId);
        Assert.Equal(7, model.Revision);
        Assert.Equal(new KintoneDateTime("2026-01-02T03:04:00Z", KintoneFieldType.DateTime).ToJson(KintoneFieldType.DateTime), model.CreatedTime.ToJson(KintoneFieldType.DateTime));
        Assert.Equal(new KintoneDateTime("2026-02-03T04:05:00Z", KintoneFieldType.DateTime).ToJson(KintoneFieldType.DateTime), model.UpdatedTime.ToJson(KintoneFieldType.DateTime));
        Assert.Equal(("user1", "ユーザー1"), (model.CreatedBy.Code, model.CreatedBy.Name));
        Assert.Equal(("user2", "ユーザー2"), (model.UpdatedBy.Code, model.UpdatedBy.Name));
        Assert.Equal("処理中", model.Status);
        Assert.Equal(("user3", "ユーザー3"), (model.Assignee.Code, model.Assignee.Name));
    }

    /// <summary>
    /// 作業者が空の場合やシステムフィールドが応答にない場合は、初期値のままになることを確認します。
    /// </summary>
    [Theory]
    [InlineData("""{ "作業者": { "type": "STATUS_ASSIGNEE", "value": [] } }""")]
    [InlineData("{}")]
    public void MissingSystemFieldsKeepDefaults(string json) {
        var model = Load<PlainModel>(json);

        Assert.Equal(-1, model.Revision);
        Assert.Equal(string.Empty, model.Status);
        Assert.Equal(string.Empty, model.Assignee.Code);
    }

    /// <summary>
    /// 既定のフィールドコードを別の種類のフィールドに使っている場合は、システムフィールドとして扱わないことを確認します。
    /// </summary>
    [Fact]
    public void SameCodeWithOtherTypeIsIgnored() {
        var model = Load<PlainModel>("""
            {
              "作業者": { "type": "SINGLE_LINE_TEXT", "value": "文字列" },
              "ステータス": { "type": "DROP_DOWN", "value": "選択肢" }
            }
            """);

        Assert.Equal(string.Empty, model.Assignee.Code);
        Assert.Equal(string.Empty, model.Status);
    }

    /// <summary>
    /// 派生クラスの属性の指定が、システムフィールドの読み込みより優先されることを確認します。
    /// </summary>
    [Fact]
    public void AttributesOnOverridesTakePrecedence() {
        var model = Load<OverrideModel>("""
            {
              "my_status": { "type": "DROP_DOWN", "value": "選択肢" },
              "ステータス": { "type": "STATUS", "value": "処理中" },
              "作成者": { "type": "CREATOR", "value": { "code": "user1", "name": "ユーザー1" } }
            }
            """);

        Assert.Equal("選択肢", model.Status);
        Assert.Equal(string.Empty, model.CreatedBy.Code);
    }

    /// <summary>
    /// ConvertDictionary に追加したフィールドコードで読み込まれることを確認します。
    /// </summary>
    [Fact]
    public void ConvertDictionaryIsUsed() {
        var model = new PlainModel();
        model.ConvertDictionary.Add(NameConverter.Create("state", nameof(PlainModel.Status)));
        model.LoadFromJsonDictionary(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("""{ "state": { "value": "完了" } }""")!);

        Assert.Equal("完了", model.Status);
    }
}
