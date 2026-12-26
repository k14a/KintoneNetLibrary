using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Tests.Models;
using Xunit;

namespace KintoneNetLibrary.Tests.Helpers.Queries;

/// <summary>
/// OR を含む条件を AND と組み合わせた場合の括弧のテストクラス（#15）。
/// </summary>
public class KintoneQueryOrPrecedenceTests {
    private static KintoneQuery<BookModel> Query() => new();

    /// <summary>
    /// メソッドで条件をつなげた場合、OR を含む条件が括弧で囲まれることをテストします。
    /// </summary>
    [Fact]
    public void ChainedConditionsWrapOr() {
        Assert.Equal("(Price = 1 or Price = 2) and Title = \"a\"",
            Query().Where(x => x.Price == 1 || x.Price == 2).And(x => x.Title == "a").Build());
        Assert.Equal("Title = \"a\" and (Price < 1 or Price > 2)",
            Query().Where(x => x.Title == "a").NotBetween(x => x.Price, 1, 2).Build());
        Assert.Equal("($id=\"1\" or $id=\"2\") and Title = \"a\"",
            Query().WhereIdsEquals(["1", "2"]).And(x => x.Title == "a").Build());
        Assert.Equal("(Price = 1 or Price = 2) and Title = \"a\"",
            Query().SetQuery("Price = 1 or Price = 2").And(x => x.Title == "a").Build());
    }

    /// <summary>
    /// 1 つのラムダ式の中で OR と AND を組み合わせた場合、式の構造が保たれることをテストします。
    /// </summary>
    [Fact]
    public void SingleLambdaKeepsStructure() {
        Assert.Equal("(Price = 1 or Price = 2) and Title = \"a\"",
            Query().Where(x => (x.Price == 1 || x.Price == 2) && x.Title == "a").Build());
        Assert.Equal("Title = \"a\" and (Price = 1 or Price = 2)",
            Query().Where(x => x.Title == "a" && (x.Price == 1 || x.Price == 2)).Build());
        Assert.Equal("Price = 1 or Price = 2 and Title = \"a\"",
            Query().Where(x => x.Price == 1 || x.Price == 2 && x.Title == "a").Build());
    }

    /// <summary>
    /// 括弧が不要な条件は、従来と同じ出力になることをテストします。
    /// </summary>
    [Fact]
    public void ConditionsWithoutOrAreUnchanged() {
        Assert.Equal("Price = 1 or Price = 2", Query().Where(x => x.Price == 1 || x.Price == 2).Build());
        Assert.Equal("Title = \"a or \\\" or b\" and Price = 1",
            Query().Where(x => x.Title == "a or \" or b").And(x => x.Price == 1).Build());
    }
}
