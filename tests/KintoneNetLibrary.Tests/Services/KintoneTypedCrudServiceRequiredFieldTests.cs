using KintoneNetLibrary.Application.UseCases.Services;
using KintoneNetLibrary.Domain.Access;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using KintoneNetLibrary.Domain.Interfaces;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Services;

/// <summary>
/// 登録・更新の前の、必須項目の検証（<see cref="KintoneExecutionOptions.ValidateRequiredFields"/>）のテストクラス。
/// </summary>
public class KintoneTypedCrudServiceRequiredFieldTests {
    /// <summary>
    /// 必須のフィールドを持つサブテーブルの行
    /// </summary>
    private class DetailRow : KintoneSubTableBase {
        [KintoneItem("item", KintoneFieldType.SingleLineText, IsRequired = true)]
        public string? Item { get; set; }
    }

    /// <summary>
    /// 必須のフィールドを持つモデル。初期状態では、すべての必須項目が設定されている
    /// </summary>
    private class RequiredModel : KintoneModelBase<RequiredModel> {
        public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("example.cybozu.com", "dummy");
        public override int AppId { get; init; } = 1;

        [KintoneItem("key", KintoneFieldType.SingleLineText, IsKey = true)]
        public string? Key { get; set; }

        [KintoneItem("text", KintoneFieldType.SingleLineText, IsRequired = true)]
        public string? Text { get; set; } = "a";

        [KintoneItem("number", KintoneFieldType.Number, IsRequired = true)]
        public decimal? Number { get; set; } = 0;

        [KintoneItem("date", KintoneFieldType.DateTime, IsRequired = true)]
        public KintoneDateTime? Date { get; set; } = new(new DateTime(2027, 1, 1));

        [KintoneItem("tags", KintoneFieldType.CheckBox, IsRequired = true)]
        public List<string>? Tags { get; set; } = ["a"];

        [KintoneItem("readonly", KintoneFieldType.SingleLineText, IsRequired = true, IsUpload = false)]
        public string? ReadOnly { get; set; }

        [KintoneItem("optional", KintoneFieldType.SingleLineText)]
        public string? Optional { get; set; }

        [KintoneItem("details", KintoneFieldType.SubTable)]
        public List<DetailRow> Details { get; set; } = [];

        public string? TextSetByHook { get; init; }

        public override Task OnBeforeCreateAsync() {
            this.Text = this.TextSetByHook ?? this.Text;
            return Task.CompletedTask;
        }
    }

    private const string Created = "{\"ids\": [\"1\"], \"revisions\": [\"1\"]}";
    private const string Updated = "{\"records\": [{\"id\": \"1\", \"revision\": \"2\"}]}";

    private readonly Mock<IKintoneRepository> _repository = new();

    /// <summary>
    /// 書き込みが成功するように準備する
    /// </summary>
    public KintoneTypedCrudServiceRequiredFieldTests() {
        this._repository.Setup(r => r.CreateRecordsAsync(It.IsAny<IList<RequiredModel>>())).ReturnsAsync(Created);
        this._repository.Setup(r => r.UpdateRecordsAsync(It.IsAny<IList<RequiredModel>>())).ReturnsAsync(Updated);
    }

    private KintoneTypedCrudService<RequiredModel> CreateService(bool validate = true) =>
        new(this._repository.Object, Options.Create(new KintoneExecutionOptions { ValidateRequiredFields = validate }));

    private void VerifyNothingSent() {
        this._repository.Verify(r => r.CreateRecordsAsync(It.IsAny<IList<RequiredModel>>()), Times.Never);
        this._repository.Verify(r => r.UpdateRecordsAsync(It.IsAny<IList<RequiredModel>>()), Times.Never);
    }

    /// <summary>
    /// 指定したフィールドを、null または空の値にしたモデルを作成する
    /// </summary>
    private static RequiredModel CreateModel(string field, bool isNull, string? id) {
        var model = new RequiredModel { RecordId = id };
        switch (field) {
            case "text": model.Text = isNull ? null : " "; break;
            case "number": model.Number = null; break;
            // 値のない KintoneDateTime は null として送信される
            case "date": model.Date = isNull ? null : new KintoneDateTime(); break;
            case "tags": model.Tags = isNull ? null : []; break;
        }
        return model;
    }

    /// <summary>
    /// 既定では検証せず、必須項目が空でも送信することを確認します。
    /// </summary>
    [Fact]
    public async Task DefaultDoesNotValidate() {
        Assert.False(new KintoneExecutionOptions().ValidateRequiredFields);

        var result = await this.CreateService(validate: false).CreateAsync([new RequiredModel { Text = null }]);

        Assert.Single(result.Succeeded);
    }

    /// <summary>
    /// すべての必須項目が設定されていれば送信することを確認します。数値の 0 と、送信しないフィールドはエラーになりません。
    /// </summary>
    [Fact]
    public async Task ValidRecordIsSent() {
        var model = new RequiredModel { Details = [new DetailRow { Item = "x" }] };

        var result = await this.CreateService().CreateAsync([model]);

        Assert.Single(result.Succeeded);
    }

    /// <summary>
    /// 登録では、null も空の値もエラーになり、送信しないことを確認します。
    /// </summary>
    [Theory]
    [InlineData("text", true)]
    [InlineData("text", false)]
    [InlineData("number", true)]
    [InlineData("date", true)]
    [InlineData("date", false)]
    [InlineData("tags", true)]
    [InlineData("tags", false)]
    public async Task CreateRejectsNullAndEmpty(string field, bool isNull) {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => this.CreateService().CreateAsync([CreateModel(field, isNull, null)]));

        Assert.Contains($"1 件目（登録）: '{field}'", ex.Message);
        this.VerifyNothingSent();
    }

    /// <summary>
    /// 更新では、null（値のない日時を含む）は「変更しない」として送信し、空の値はエラーになることを確認します。
    /// </summary>
    [Theory]
    [InlineData("text", true, false)]
    [InlineData("text", false, true)]
    [InlineData("number", true, false)]
    [InlineData("date", true, false)]
    [InlineData("date", false, false)]
    [InlineData("tags", true, false)]
    [InlineData("tags", false, true)]
    public async Task UpdateAllowsOnlyNull(string field, bool isNull, bool isError) {
        var model = CreateModel(field, isNull, "1");

        if (isError) {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => this.CreateService().UpdateAsync([model]));
            Assert.Contains($"1 件目（更新）: '{field}'", ex.Message);
            this.VerifyNothingSent();
        } else {
            Assert.Single((await this.CreateService().UpdateAsync([model])).Succeeded);
        }
    }

    /// <summary>
    /// 更新では、テーブルの既存の行の null は許可し、新しい行（行 Id なし）の null はエラーになることを確認します。
    /// </summary>
    [Fact]
    public async Task UpdateChecksSubTableRows() {
        var model = new RequiredModel {
            RecordId = "1",
            Details = [new DetailRow { Id = "10" }, new DetailRow { Id = "11", Item = "" }, new DetailRow()]
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => this.CreateService().UpdateAsync([model]));

        Assert.EndsWith("1 件目（更新）: 'details' の 2 行目の 'item'、'details' の 3 行目の 'item'", ex.Message);
    }

    /// <summary>
    /// 登録では、読み込み元の行 Id が残っている行も新しい行になるため、null がエラーになることを確認します。
    /// </summary>
    [Fact]
    public async Task CreateRejectsNullInSubTableRowWithId() {
        var model = new RequiredModel { Details = [new DetailRow { Id = "10" }] };

        await Assert.ThrowsAsync<InvalidOperationException>(() => this.CreateService().CreateAsync([model]));
    }

    /// <summary>
    /// 保存では、登録と更新のそれぞれの判定を使い、1 件も送信せずに、渡した順の番号ですべてのエラーをまとめることを確認します。
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveReportsAllErrorsWithoutSending(bool withRetry) {
        List<RequiredModel> records = [
            new() { RecordId = "1", Text = "" },
            new(),
            new() { RecordId = "2", Text = null },
            new() { Text = null, Tags = [] },
        ];
        var service = this.CreateService();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => withRetry ? service.SaveWithRetryAsync(records) : service.SaveAsync(records));

        var lines = ex.Message.Split(Environment.NewLine);
        Assert.Equal(["1 件目（更新）: 'text'", "4 件目（登録）: 'text'、'tags'"], lines[1..]);
        Assert.Contains("2 件あるため", lines[0]);
        this.VerifyNothingSent();
    }

    /// <summary>
    /// 送信前のフックで補った値が、検証に反映されることを確認します。
    /// </summary>
    [Fact]
    public async Task ValidatesAfterBeforeHook() {
        var result = await this.CreateService().CreateAsync([new RequiredModel { Text = null, TextSetByHook = "補正済み" }]);

        Assert.Single(result.Succeeded);
    }

    /// <summary>
    /// エラーのレコードが多い場合は、メッセージに載せる件数を制限することを確認します。
    /// </summary>
    [Fact]
    public async Task LimitsErrorLines() {
        var records = Enumerable.Range(0, 60).Select(_ => new RequiredModel { Text = null }).ToList();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => this.CreateService().CreateAsync(records));

        Assert.Contains("60 件あるため", ex.Message);
        Assert.EndsWith("ほか 10 件", ex.Message);
    }
}
