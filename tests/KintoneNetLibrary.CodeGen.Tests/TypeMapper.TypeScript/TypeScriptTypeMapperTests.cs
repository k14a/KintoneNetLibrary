using KintoneNetLibrary.CodeGen.Application.Emitters;
using KintoneNetLibrary.CodeGen.Domain.Enums;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.CodeGen.Infrastructure.Factories;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;

namespace KintoneNetLibrary.CodeGen.Tests.TypeMapper.TypeScript;

/// <summary>
/// TypeScriptTypeMapper の単体テストクラス
/// </summary>
public class TypeScriptTypeMapperTests {
    /// <summary>
    /// フィールドタイプが TypeScript 型に変換されること
    /// </summary>
    [Theory]
    [InlineData(KintoneFieldType.SingleLineText, "string")]
    [InlineData(KintoneFieldType.Calc, "string")]
    [InlineData(KintoneFieldType.RadioButton, "string")]
    [InlineData(KintoneFieldType.LinkUrl, "string")]
    [InlineData(KintoneFieldType.Number, "string | null")]
    [InlineData(KintoneFieldType.Date, "string | null")]
    [InlineData(KintoneFieldType.Time, "string | null")]
    [InlineData(KintoneFieldType.DateTime, "string | null")]
    [InlineData(KintoneFieldType.DropDown, "string | null")]
    [InlineData(KintoneFieldType.CheckBox, "string[]")]
    [InlineData(KintoneFieldType.MultiSelect, "string[]")]
    [InlineData(KintoneFieldType.File, "KintoneFile[]")]
    [InlineData(KintoneFieldType.UserSelect, "KintoneUser[]")]
    [InlineData(KintoneFieldType.OrganizationSelect, "KintoneOrganization[]")]
    [InlineData(KintoneFieldType.GroupSelect, "KintoneGroup[]")]
    [InlineData(KintoneFieldType.SubTable, "Record<string, unknown>[]")]
    public void Map_ReturnsTypeScriptType(KintoneFieldType fieldType, string expected) {
        var mapper = new TypeMapperFactory().Create(GenerateLanguages.TypeScript);

        Assert.IsType<TypeScriptTypeMapper>(mapper);
        Assert.Equal(expected, mapper.Map(new KintoneFieldMetadata { FieldType = fieldType }));
        Assert.Equal(expected, mapper.MapType(new KintoneFieldSchema { FieldType = fieldType }, false));
    }

    /// <summary>
    /// サブテーブルが、行の型の配列に変換されること
    /// </summary>
    [Fact]
    public void MapType_SubTable_ReturnsArrayOfRowType() {
        var field = new KintoneFieldSchema { FieldType = KintoneFieldType.SubTable };

        Assert.Equal("App10Items[]", new TypeScriptTypeMapper().MapType(field, false, "App10Items"));
    }
}
