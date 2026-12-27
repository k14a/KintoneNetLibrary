using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using KintoneNetLibrary.Application.UseCases;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using Xunit;

namespace KintoneNetLibrary.Tests.Helpers.Queries;

/// <summary>
/// In / NotIn と、同じ条件を Where で書いた場合の、値とフィールドの種類ごとのクエリのテストクラスです。
/// </summary>
public class KintoneQueryInValueTests {
    /// <summary>
    /// 日本時間 2024-01-02 03:04（UTC では前日の 18:04）
    /// </summary>
    private static readonly DateTime JstTime = new(2024, 1, 2, 3, 4, 0, DateTimeKind.Unspecified);

    private static KintoneQuery<InTestModel> NewQuery() => new() {
        TimeZone = TimeZoneInfo.CreateCustomTimeZone("UTC+9", TimeSpan.FromHours(9), "UTC+9", "UTC+9")
    };

    private static string Where(Expression<Func<InTestModel, bool>> predicate) => NewQuery().Where(predicate).Build();

    /// <summary>
    /// 日時のフィールドは in に対応していないため、UTC に変換した値を = と or で比較することを確認します。
    /// </summary>
    [Fact]
    public void DateTimeFieldUsesEqualityInUtc() {
        var values = new[] { JstTime, new DateTime(2024, 1, 3, 0, 0, 0, DateTimeKind.Utc) };
        const string expected = "DateTime = \"2024-01-01T18:04:00Z\" or DateTime = \"2024-01-03T00:00:00Z\"";

        Assert.Equal(expected, NewQuery().In(x => x.DateTime, values).Build());
        Assert.Equal(expected, Where(x => values.Contains(x.DateTime)));
    }

    /// <summary>
    /// 日時のフィールドの NotIn は、!= と and で比較することを確認します。
    /// </summary>
    [Fact]
    public void DateTimeFieldNotInUsesInequality() {
        var values = new[] { JstTime, JstTime.AddDays(1) };
        const string expected = "DateTime != \"2024-01-01T18:04:00Z\" and DateTime != \"2024-01-02T18:04:00Z\"";

        Assert.Equal(expected, NewQuery().NotIn(x => x.DateTime, values).Build());
        Assert.Equal(expected, Where(x => !values.Contains(x.DateTime)));
    }

    /// <summary>
    /// = と or で出力した条件を他の条件と組み合わせる場合に、括弧で囲むことを確認します。
    /// </summary>
    [Fact]
    public void DateTimeConditionIsParenthesizedWhenCombined() {
        var values = new[] { JstTime, JstTime.AddDays(1) };
        const string expected = "Text = \"a\" and (DateTime = \"2024-01-01T18:04:00Z\" or DateTime = \"2024-01-02T18:04:00Z\")";

        Assert.Equal(expected, Where(x => x.Text == "a" && values.Contains(x.DateTime)));
        Assert.Equal(expected, NewQuery().Where(x => x.Text == "a").In(x => x.DateTime, values).Build());
    }

    /// <summary>
    /// 日付と時刻のフィールドは、フィールドに合わせた形式で比較することを確認します。
    /// </summary>
    [Fact]
    public void DateAndTimeFieldsUseTheirOwnFormat() {
        var dates = new[] { new KintoneDateTime(JstTime) };
        var dateOnlys = new[] { new KintoneDateOnly(new DateOnly(2024, 1, 2)) };
        var times = new[] { new KintoneTimeOnly(new TimeOnly(9, 5)) };

        Assert.Equal("Date = \"2024-01-02\"", NewQuery().In(x => x.Date, dates).Build());
        Assert.Equal("Date = \"2024-01-02\"", Where(x => dates.Contains(x.Date)));
        Assert.Equal("DateOnly = \"2024-01-02\"", NewQuery().In(x => x.DateOnly, dateOnlys).Build());
        Assert.Equal("Time = \"09:05\"", NewQuery().In(x => x.Time, times).Build());
        Assert.Equal("Time = \"09:05\"", Where(x => times.Contains(x.Time)));
    }

    /// <summary>
    /// Where の比較で、日時の値を日付・時刻のフィールドに合わせた形式で出力することを確認します。
    /// </summary>
    [Fact]
    public void ComparisonUsesFieldFormat() {
        Assert.Equal("Day = \"2024-01-02\"", Where(x => x.Day == JstTime));
        Assert.Equal("Day = \"2024-01-02\"", Where(x => JstTime == x.Day));
        Assert.Equal("Day != \"2024-01-02\"", Where(x => !(x.Day == JstTime)));
        Assert.Equal("Day >= \"2024-01-02\" and Day < \"2024-02-01\"",
            Where(x => x.Day >= JstTime && x.Day < new DateTime(2024, 2, 1)));
        Assert.Equal("Clock = \"03:04\"", Where(x => x.Clock == JstTime));

        // 前の比較のフィールドの種類が、次の比較に影響しない
        Assert.Equal("Day = \"2024-01-02\" and DateTime = \"2024-01-01T18:04:00Z\"",
            Where(x => x.Day == JstTime && x.DateTime == JstTime));
    }

    /// <summary>
    /// フィールドの種類を指定していない場合は、日時の形式で出力することを確認します。
    /// </summary>
    [Fact]
    public void ComparisonWithoutFieldTypeUsesDateTimeFormat() {
        Assert.Equal("NoType = \"2024-01-01T18:04:00Z\"", Where(x => x.NoType == JstTime));
    }

    /// <summary>
    /// ユーザー選択のフィールドは、ユーザーのコードで比較することを確認します。
    /// </summary>
    [Fact]
    public void UserFieldUsesCode() {
        var users = new List<KintoneUser> { new() { Code = "user1" }, new() { Code = "user2" } };
        const string expected = "Users in (\"user1\", \"user2\")";

        Assert.Equal(expected, NewQuery().In(x => x.Users, users).Build());
        Assert.Equal(expected, Where(x => x.Users.Any(u => users.Contains(u))));
        Assert.Equal("Users in (\"user1\")", Where(x => x.Users.Contains(users[0])));
    }

    /// <summary>
    /// 複数の値を持つフィールドで、選択肢を指定できることを確認します。
    /// </summary>
    [Fact]
    public void MultiSelectFieldAcceptsChoices() {
        var list = new List<string> { "a", "b" };

        Assert.Equal("Choices in (\"a\", \"b\")", NewQuery().In(x => x.Choices, list).Build());
        Assert.Equal("Choices in (\"a\", \"b\")", NewQuery().In(x => x.Choices, "a", "b").Build());
        Assert.Equal("Choices not in (\"a\", \"b\")", NewQuery().NotIn(x => x.Choices, list).Build());
        Assert.Equal("Choices not in (\"a\")", NewQuery().NotIn(x => x.Choices, "a").Build());
        Assert.Equal("Choices in (\"a\")", Where(x => x.Choices.Contains("a")));
        Assert.Equal("Choices not in (\"a\")", Where(x => !x.Choices.Contains("a")));
    }

    /// <summary>
    /// リストの中の null は、空の値として出力することを確認します。
    /// </summary>
    [Fact]
    public void NullInListMeansEmpty() {
        var values = new List<string?> { "a", null };

        Assert.Equal("Text in (\"a\", \"\")", NewQuery().In(x => x.Text, values).Build());
        Assert.Equal("Text in (\"a\", \"\")", Where(x => values.Contains(x.Text)));
    }

    /// <summary>
    /// 小数の区切りが「,」のカルチャでも、数値を正しく出力することを確認します。
    /// </summary>
    [Fact]
    public void NumbersAreCultureInvariant() {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try {
            Assert.Equal("Number in (1.5, 2)", NewQuery().In(x => x.Number, 1.5m, 2m).Build());
        } finally {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>
    /// 空のリストの Contains は、不正なクエリを出力せずに例外になることを確認します。
    /// </summary>
    [Fact]
    public void ContainsWithEmptyListThrows() {
        var values = new List<string?>();

        var ex = Assert.Throws<ArgumentException>(() => Where(x => values.Contains(x.Text)));
        Assert.Contains("値のリストが空です", ex.Message);
    }

    /// <summary>
    /// null のリストの Contains は、例外になることを確認します。
    /// </summary>
    [Fact]
    public void ContainsWithNullListThrows() {
        List<string?>? values = null;

        var ex = Assert.Throws<NotSupportedException>(() => Where(x => values!.Contains(x.Text)));
        Assert.Contains("比較値のリストを取得できません", ex.Message);
    }

    /// <summary>
    /// 条件に使用できない型は、例外になることを確認します。
    /// </summary>
    [Fact]
    public void UnsupportedTypeThrows() {
        Assert.Throws<NotSupportedException>(() => NewQuery().In(x => x.Unsupported, new object()));
    }

    /// <summary>
    /// 比較値に使ったメソッド呼び出しと、変数のメンバーは、評価した値を出力することを確認します。
    /// </summary>
    [Fact]
    public void ValueExpressionsAreEvaluated() {
        var user = new { Info = new { Code = "user1" } };

        Assert.Equal("Number = 5", Where(x => x.Number == decimal.Parse("5", CultureInfo.InvariantCulture)));
        Assert.Equal("Text = \"2024\"", Where(x => x.Text == JstTime.ToString("yyyy", CultureInfo.InvariantCulture)));
        Assert.Equal("Text = \"user1\"", Where(x => x.Text == user.Info.Code));
    }

    /// <summary>
    /// フィールドに対する未対応のメソッド呼び出しは、不正なクエリを出力せずに例外になることを確認します。
    /// </summary>
    [Fact]
    public void UnsupportedMethodOnFieldThrows() {
        Assert.Throws<NotSupportedException>(() => Where(x => x.Text!.StartsWith("a")));
    }

    /// <summary>
    /// Between は日時を UTC に変換し、日付のフィールドでは日付だけを出力することを確認します。
    /// </summary>
    [Fact]
    public void BetweenUsesFieldTypeAndUtc() {
        var to = JstTime.AddDays(1);

        Assert.Equal(
            "DateTime >= \"2024-01-01T18:04:00Z\" and DateTime <= \"2024-01-02T18:04:00Z\"",
            NewQuery().Between("DateTime", JstTime, to).Build());
        Assert.Equal(
            "Date >= \"2024-01-02\" and Date <= \"2024-01-03\"",
            NewQuery().Between("Date", JstTime, to).Build());
    }

    /// <summary>
    /// フィールドの種類ごとの条件を確認するためのモデルです。
    /// </summary>
    private sealed class InTestModel : KintoneModelBase<InTestModel> {
        public override int AppId { get; init; } = 1;
        public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("example.cybozu.com", "token");

        [KintoneItem("Text", KintoneFieldType.SingleLineText)]
        public string? Text { get; set; }

        [KintoneItem("Number", KintoneFieldType.Number)]
        public decimal Number { get; set; }

        [KintoneItem("DateTime", KintoneFieldType.DateTime)]
        public DateTime DateTime { get; set; }

        [KintoneItem("Day", KintoneFieldType.Date)]
        public DateTime? Day { get; set; }

        [KintoneItem("Clock", KintoneFieldType.Time)]
        public DateTime? Clock { get; set; }

        [KintoneItem("NoType")]
        public DateTime? NoType { get; set; }

        [KintoneItem("Date", KintoneFieldType.Date)]
        public KintoneDateTime Date { get; set; } = new();

        [KintoneItem("DateOnly", KintoneFieldType.Date)]
        public KintoneDateOnly DateOnly { get; set; } = new();

        [KintoneItem("Time", KintoneFieldType.Time)]
        public KintoneTimeOnly Time { get; set; } = new();

        [KintoneItem("Users", KintoneFieldType.UserSelect)]
        public List<KintoneUser> Users { get; set; } = [];

        [KintoneItem("Choices", KintoneFieldType.MultiSelect)]
        public List<string> Choices { get; set; } = [];

        [KintoneItem("Unsupported", KintoneFieldType.SingleLineText)]
        public object Unsupported { get; set; } = new();
    }
}
