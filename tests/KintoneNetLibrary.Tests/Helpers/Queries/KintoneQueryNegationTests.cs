using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Tests.Models;
using Xunit;

namespace KintoneNetLibrary.Tests.Helpers.Queries;

/// <summary>
/// ラムダ式の否定（!）のテストクラス（#29）。
/// </summary>
public class KintoneQueryNegationTests {
    private static KintoneQuery<BookModel> Query() => new();

    /// <summary>
    /// 比較の否定が、逆の演算子で出力されることをテストします。
    /// </summary>
    [Fact]
    public void NegatedComparisonIsInverted() {
        Assert.Equal("Title != \"a\"", Query().Where(x => !(x.Title == "a")).Build());
        Assert.Equal("Title = \"a\"", Query().Where(x => !(x.Title != "a")).Build());
        Assert.Equal("Price <= 1", Query().Where(x => !(x.Price > 1)).Build());
        Assert.Equal("Price < 1", Query().Where(x => !(x.Price >= 1)).Build());
        Assert.Equal("Price >= 1", Query().Where(x => !(x.Price < 1)).Build());
        Assert.Equal("Price > 1", Query().Where(x => !(x.Price <= 1)).Build());
        Assert.Equal("Price >= 1", Query().Where(x => !(1 > x.Price)).Build());
        Assert.Equal("Title = \"a\"", Query().Where(x => !!(x.Title == "a")).Build());
    }

    /// <summary>
    /// Contains の否定が not in で出力されることをテストします。
    /// </summary>
    [Fact]
    public void NegatedContainsIsNotIn() {
        var values = new List<string> { "a", "b" };
        string[] array = ["a", "b"];

        Assert.Equal("Title not in (\"a\", \"b\")", Query().Where(x => !values.Contains(x.Title)).Build());
        Assert.Equal("Title in (\"a\", \"b\")", Query().Where(x => array.Contains(x.Title)).Build());
        Assert.Equal("Title not in (\"a\", \"b\")", Query().Where(x => !array.Contains(x.Title)).Build());
        Assert.Equal("MultiSelector not in (\"a\", \"b\")",
            Query().Where(x => !x.MultiSelector.Any(s => values.Contains(s))).Build());
    }

    /// <summary>
    /// 論理演算の否定が、条件の意味を保って展開されることをテストします。
    /// </summary>
    [Fact]
    public void NegatedLogicalOperationIsExpanded() {
        Assert.Equal("Title != \"a\" or Price != 1",
            Query().Where(x => !(x.Title == "a" && x.Price == 1)).Build());
        Assert.Equal("Title != \"a\" and Price != 1",
            Query().Where(x => !(x.Title == "a" || x.Price == 1)).Build());
        Assert.Equal("(Title != \"a\" or Price != 1) and Price > 0",
            Query().Where(x => !(x.Title == "a" && x.Price == 1) && x.Price > 0).Build());
        Assert.Equal("Title = \"a\" and Price != 1",
            Query().Where(x => x.Title == "a" && !(x.Price == 1)).Build());
    }

    /// <summary>
    /// 比較値に付けた単項演算子が、値に反映されることをテストします。
    /// </summary>
    [Fact]
    public void UnaryOperatorOnValueIsEvaluated() {
        var price = 5;
        Assert.Equal("Price > -5", Query().Where(x => x.Price > -price).Build());
    }

    /// <summary>
    /// 変換できない否定は、否定を無視せず例外になることをテストします。
    /// </summary>
    [Fact]
    public void UnsupportedNegationThrows() {
        var values = new List<string> { "a", "b" };

        Assert.Throws<NotSupportedException>(() => Query().Where(x => x.MultiSelector.Any(s => !values.Contains(s))));
        Assert.Throws<NotSupportedException>(() => Query().Where(x => !x.Title.StartsWith("a")));
        Assert.Throws<NotSupportedException>(() => Query().Where(x => !x.Title.Contains("a")));
        Assert.Throws<NotSupportedException>(() => Query().Where(x => !"abc".Contains(x.Title)));
        Assert.Throws<NotSupportedException>(() => Query().Where(x => !x.IgnoreRevision));
        Assert.Throws<NotSupportedException>(() => Query().Where(x => x.Price == -x.Price));
    }

    /// <summary>
    /// 比較値の評価に失敗した場合に、原因の例外を InnerException で確認できることをテストします。
    /// </summary>
    [Fact]
    public void FailedEvaluationKeepsCause() {
        int? empty = null;

        var ex = Assert.Throws<NotSupportedException>(() => Query().Where(x => x.Price == -empty!.Value));

        Assert.IsType<InvalidOperationException>(ex.InnerException);
    }
}
