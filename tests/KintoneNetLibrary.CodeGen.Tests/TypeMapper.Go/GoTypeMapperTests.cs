using KintoneNetLibrary.CodeGen.Application.Emitters;
using KintoneNetLibrary.CodeGen.Domain.Enums;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.CodeGen.Infrastructure.Factories;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;

namespace KintoneNetLibrary.CodeGen.Tests.TypeMapper.Go;

/// <summary>
/// GoTypeMapper の単体テストクラス
/// </summary>
public class GoTypeMapperTests {
    /// <summary>
    /// フィールドタイプが Go 型に変換されること
    /// </summary>
    [Theory]
    [InlineData(KintoneFieldType.SingleLineText, "string")]
    [InlineData(KintoneFieldType.Calc, "string")]
    [InlineData(KintoneFieldType.RadioButton, "string")]
    [InlineData(KintoneFieldType.LinkUrl, "string")]
    [InlineData(KintoneFieldType.Number, "*json.Number")]
    [InlineData(KintoneFieldType.Date, "*string")]
    [InlineData(KintoneFieldType.Time, "*string")]
    [InlineData(KintoneFieldType.DateTime, "*time.Time")]
    [InlineData(KintoneFieldType.DropDown, "*string")]
    [InlineData(KintoneFieldType.CheckBox, "[]string")]
    [InlineData(KintoneFieldType.MultiSelect, "[]string")]
    [InlineData(KintoneFieldType.File, "[]KintoneFile")]
    [InlineData(KintoneFieldType.UserSelect, "[]KintoneUser")]
    [InlineData(KintoneFieldType.OrganizationSelect, "[]KintoneOrganization")]
    [InlineData(KintoneFieldType.GroupSelect, "[]KintoneGroup")]
    [InlineData(KintoneFieldType.SubTable, "[]map[string]any")]
    public void Map_ReturnsGoType(KintoneFieldType fieldType, string expected) {
        var mapper = new TypeMapperFactory().Create(GenerateLanguages.Go);

        Assert.IsType<GoTypeMapper>(mapper);
        Assert.Equal(expected, mapper.Map(new KintoneFieldMetadata { FieldType = fieldType }));
        Assert.Equal(expected, mapper.MapType(new KintoneFieldSchema { FieldType = fieldType }, false));
    }

    /// <summary>
    /// サブテーブルが、行の型のスライスに変換されること
    /// </summary>
    [Fact]
    public void MapType_SubTable_ReturnsSliceOfRowType() {
        var field = new KintoneFieldSchema { FieldType = KintoneFieldType.SubTable };

        Assert.Equal("[]App10Items", new GoTypeMapper().MapType(field, false, "App10Items"));
    }
}
