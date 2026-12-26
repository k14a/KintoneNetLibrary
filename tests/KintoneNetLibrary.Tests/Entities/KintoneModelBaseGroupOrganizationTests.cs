using System.Text.Json;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using Xunit;

namespace KintoneNetLibrary.Tests.Entities;

/// <summary>
/// グループ選択・組織選択を専用の型（KintoneGroup / KintoneOrganization）のリストで扱えることを確認するテスト
/// </summary>
public class KintoneModelBaseGroupOrganizationTests {
    /// <summary>
    /// List で定義した行
    /// </summary>
    public class ListRow : KintoneSubTableBase {
        [KintoneItem(FieldCode = "groups", FieldType = KintoneFieldType.GroupSelect)]
        public List<KintoneGroup> Groups { get; set; } = [];
        [KintoneItem(FieldCode = "orgs", FieldType = KintoneFieldType.OrganizationSelect)]
        public List<KintoneOrganization> Orgs { get; set; } = [];
        [KintoneItem(FieldCode = "checks", FieldType = KintoneFieldType.CheckBox)]
        public List<string> Checks { get; set; } = [];
    }

    /// <summary>
    /// グループ選択・組織選択を持つモデル
    /// </summary>
    public class SelectModel : KintoneModelBase<SelectModel> {
        public override int AppId { get; init; } = 1;
        public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("example.cybozu.com", "dummyApiToken");
        [KintoneItem(FieldCode = "users", FieldType = KintoneFieldType.UserSelect)]
        public IList<KintoneUser> Users { get; set; } = [];
        [KintoneItem(FieldCode = "groups", FieldType = KintoneFieldType.GroupSelect)]
        public List<KintoneGroup> Groups { get; set; } = [];
        [KintoneItem(FieldCode = "orgs", FieldType = KintoneFieldType.OrganizationSelect)]
        public IList<KintoneOrganization> Orgs { get; set; } = [];
        [KintoneItem(FieldCode = "groupsAsUsers", FieldType = KintoneFieldType.GroupSelect)]
        public IList<KintoneUser> GroupsAsUsers { get; set; } = [];
        [KintoneItem(FieldCode = "rows", FieldType = KintoneFieldType.SubTable)]
        public List<ListRow> Rows { get; set; } = [];
    }

    /// <summary>
    /// 専用の型でも、これまでどおり KintoneUser のリストでも読み込めること
    /// </summary>
    [Fact]
    public void LoadFromJsonDictionary_LoadsGroupsAndOrganizations() {
        const string json = """
            {
              "users": {"value":[{"code":"u1","name":"ユーザー"}]},
              "groups": {"value":[{"code":"g1","name":"グループ"}]},
              "orgs": {"value":[{"code":"o1","name":"組織"}]},
              "groupsAsUsers": {"value":[{"code":"g2","name":"グループ2"}]}
            }
            """;
        var model = new SelectModel();

        model.LoadFromJsonDictionary(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!);

        Assert.Equal("u1", Assert.Single(model.Users).Code);
        Assert.Equal("g1", Assert.Single(model.Groups).Code);
        Assert.Equal("組織", Assert.Single(model.Orgs).Name);
        Assert.Equal("g2", Assert.Single(model.GroupsAsUsers).Code);
    }

    /// <summary>
    /// 専用の型のリストと、行に定義した List 型が構造検証に通ること
    /// </summary>
    [Fact]
    public void ValidateStructuredFields_AcceptsTypedLists() {
        KintoneModelValidator.ValidateStructuredFields(new SelectModel());
    }
}
