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
/// 作成・更新・保存でのフックの呼び出しを検証するテストクラス。
/// </summary>
public class KintoneTypedCrudServiceHookTests {
    /// <summary>
    /// 呼び出されたフックを記録するモデル
    /// </summary>
    private class HookModel : KintoneModelBase<HookModel> {
        public override KintoneAccessBase Access { get; init; } = new ApiTokenAccess("example.cybozu.com", "dummy");
        public override int AppId { get; init; } = 1;

        [KintoneItem(fieldCode: "Key", fieldType: KintoneFieldType.SingleLineText, isKey: true)]
        public string? Key { get; set; }

        [KintoneItem(fieldCode: "Text", fieldType: KintoneFieldType.SingleLineText)]
        public string? Text { get; set; }

        public List<string> Calls { get; init; } = [];
        public string? ThrowOn { get; init; }

        private Task Record(string name) {
            this.Calls.Add(name);
            return this.ThrowOn == name ? throw new InvalidOperationException(name) : Task.CompletedTask;
        }

        public override async Task OnBeforeCreateAsync() {
            this.Text = "補正済み";
            await this.Record("BeforeCreate");
        }
        public override Task OnAfterCreateAsync() => this.Record("AfterCreate");
        public override Task OnBeforeUpdateAsync() => this.Record("BeforeUpdate");
        public override Task OnAfterUpdateAsync() => this.Record("AfterUpdate");
        public override void ValidateBeforeSave() => _ = this.Record("Validate");
    }

    private const string Created = "{\"ids\": [\"1\"], \"revisions\": [\"1\"]}";
    private const string Updated = "{\"records\": [{\"id\": \"1\", \"revision\": \"2\"}]}";

    private readonly Mock<IKintoneRepository> _repository = new();

    private KintoneTypedCrudService<HookModel> CreateService() => new(this._repository.Object, Options.Create(new KintoneExecutionOptions()));

    private static KintoneException CreateError() => new(new KintoneError { Code = "ERR", Message = "error" });

    /// <summary>
    /// 作成では、送信の前に補正と検証、成功の後に作成後のフックが 1 回ずつ呼ばれることを確認します。
    /// </summary>
    [Fact]
    public async Task CreateAsyncCallsHooksOnce() {
        var model = new HookModel();
        string? sentText = null;
        this._repository.Setup(r => r.CreateRecordsAsync(It.IsAny<IList<HookModel>>()))
            .Callback<IEnumerable<HookModel>>(records => {
                sentText = records.Single().Text;
                model.Calls.Add("Send");
            })
            .ReturnsAsync(Created);

        await this.CreateService().CreateAsync([model]);

        Assert.Equal("補正済み", sentText);
        Assert.Equal(["BeforeCreate", "Validate", "Send", "AfterCreate"], model.Calls);
    }

    /// <summary>
    /// 更新では、更新のフックだけが 1 回ずつ呼ばれることを確認します。
    /// </summary>
    [Fact]
    public async Task UpdateAsyncCallsHooksOnce() {
        var model = new HookModel { RecordId = "1" };
        this._repository.Setup(r => r.UpdateRecordsAsync(It.IsAny<IList<HookModel>>())).ReturnsAsync(Updated);

        await this.CreateService().UpdateAsync([model]);

        Assert.Equal(["BeforeUpdate", "Validate", "AfterUpdate"], model.Calls);
    }

    /// <summary>
    /// 単件の再試行では、送信前のフックを再び呼ばないことを確認します。
    /// </summary>
    [Fact]
    public async Task SingleRetryDoesNotCallBeforeHooksAgain() {
        var created = new HookModel();
        var updated = new HookModel { RecordId = "1" };
        this._repository.SetupSequence(r => r.CreateRecordsAsync(It.IsAny<IList<HookModel>>())).ThrowsAsync(CreateError()).ReturnsAsync(Created);
        this._repository.SetupSequence(r => r.UpdateRecordsAsync(It.IsAny<IList<HookModel>>())).ThrowsAsync(CreateError()).ReturnsAsync(Updated);

        await this.CreateService().CreateAsync([created], enableSingleRetryOnError: true);
        await this.CreateService().UpdateAsync([updated], enableSingleRetryOnError: true);

        Assert.Equal(["BeforeCreate", "Validate", "AfterCreate"], created.Calls);
        Assert.Equal(["BeforeUpdate", "Validate", "AfterUpdate"], updated.Calls);
    }

    /// <summary>
    /// 書き込みに失敗したレコードでは、後のフックを呼ばないことを確認します。
    /// </summary>
    [Fact]
    public async Task AfterHookIsNotCalledOnFailure() {
        var model = new HookModel();
        this._repository.Setup(r => r.CreateRecordsAsync(It.IsAny<IList<HookModel>>())).ThrowsAsync(CreateError());

        var result = await this.CreateService().CreateAsync([model]);

        Assert.Single(result.Failed);
        Assert.Equal(["BeforeCreate", "Validate"], model.Calls);
    }

    /// <summary>
    /// 送信前のフックや検証が例外を出した場合は、1 件も送信せずに例外を送出することを確認します。
    /// </summary>
    [Theory]
    [InlineData("BeforeUpdate")]
    [InlineData("Validate")]
    public async Task SaveAsyncSendsNothingWhenBeforeHookThrows(string throwOn) {
        var created = new HookModel();
        var updated = new HookModel { RecordId = "1", ThrowOn = throwOn };

        await Assert.ThrowsAsync<InvalidOperationException>(() => this.CreateService().SaveAsync([created, updated]));

        this._repository.Verify(r => r.CreateRecordsAsync(It.IsAny<IList<HookModel>>()), Times.Never);
        this._repository.Verify(r => r.UpdateRecordsAsync(It.IsAny<IList<HookModel>>()), Times.Never);
    }

    /// <summary>
    /// 書き込み後のフックが例外を出しても、保存対象の書き込みはすべて行われることを確認します。
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveWritesAllRecordsEvenIfAfterHookThrows(bool withRetry) {
        var created = new HookModel { ThrowOn = "AfterCreate" };
        var updated = new HookModel { RecordId = "1" };
        this._repository.Setup(r => r.CreateRecordsAsync(It.IsAny<IList<HookModel>>())).ReturnsAsync(Created);
        this._repository.Setup(r => r.UpdateRecordsAsync(It.IsAny<IList<HookModel>>())).ReturnsAsync(Updated);
        var service = this.CreateService();

        await Assert.ThrowsAsync<InvalidOperationException>(() => withRetry ? service.SaveWithRetryAsync([created, updated]) : service.SaveAsync([created, updated]));

        this._repository.Verify(r => r.UpdateRecordsAsync(It.IsAny<IList<HookModel>>()), Times.Once);
    }

    /// <summary>
    /// 作成に失敗して更新で再試行した場合は、更新のフックも呼ばれることを確認します。
    /// </summary>
    [Fact]
    public async Task CreateToUpdateRetryCallsUpdateHooks() {
        var model = new HookModel { Key = "K1" };
        this._repository.Setup(r => r.FindByQueryAsync(It.IsAny<HookModel>(), It.IsAny<string>(), It.IsAny<IList<string>?>())).ReturnsAsync("{\"records\":[]}");
        this._repository.Setup(r => r.CreateRecordsAsync(It.IsAny<IList<HookModel>>())).ThrowsAsync(CreateError());
        this._repository.Setup(r => r.UpdateRecordsAsync(It.IsAny<IList<HookModel>>())).ReturnsAsync(Updated);

        var result = await this.CreateService().SaveWithRetryAsync([model]);

        Assert.Single(result.Succeeded);
        Assert.Equal(["BeforeCreate", "Validate", "BeforeUpdate", "Validate", "AfterUpdate"], model.Calls);
    }
}
