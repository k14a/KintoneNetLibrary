using System.Text.Json;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Infrastructure.Converters;
using KintoneNetLibrary.Utils;
using Xunit;

namespace KintoneNetLibrary.Tests.Helpers;

/// <summary>
/// JsonOptionsUtil のテストクラス。
/// </summary>
public class JsonOptionsUtilTests {
    /// <summary>
    /// 元の設定を変えずに、インデントの有無だけを変えて複製することを検証します。
    /// </summary>
    [Fact]
    public void CloneChangesOnlyIndentation() {
        var clone = JsonOptionsUtil.Clone(DefaultJsonOptions.Default, writeIndented: true);

        Assert.True(clone.WriteIndented);
        Assert.False(DefaultJsonOptions.Default.WriteIndented);
        Assert.Equal(DefaultJsonOptions.Default.PropertyNamingPolicy, clone.PropertyNamingPolicy);
        Assert.Equal(DefaultJsonOptions.Default.PropertyNameCaseInsensitive, clone.PropertyNameCaseInsensitive);
        Assert.Equal(DefaultJsonOptions.Default.DefaultIgnoreCondition, clone.DefaultIgnoreCondition);
    }

    /// <summary>
    /// コンバーターも複製することを検証します。
    /// </summary>
    [Fact]
    public void CloneKeepsConverters() {
        var source = new JsonSerializerOptions();
        source.Converters.Add(new TimeOnlyJsonConverter());

        var clone = JsonOptionsUtil.Clone(source);

        Assert.IsType<TimeOnlyJsonConverter>(Assert.Single(clone.Converters));
    }
}
