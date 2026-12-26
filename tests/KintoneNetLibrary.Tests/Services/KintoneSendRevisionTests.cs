using System.Text.Json;
using KintoneNetLibrary.Application.UseCases.Services;
using KintoneNetLibrary.Domain.Common;
using KintoneNetLibrary.Domain.Interfaces;
using KintoneNetLibrary.Infrastructure.Helpers;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace KintoneNetLibrary.Tests.Services;

/// <summary>
/// 更新時のリビジョン送信を検証するテストクラス。
/// </summary>
public class KintoneSendRevisionTests {
    /// <summary>
    /// 指定したモデルを更新する JSON から、リビジョンを取得します。
    /// </summary>
    /// <param name="model">更新対象のモデル</param>
    /// <returns>リビジョン。含まれない場合はnull</returns>
    private static int? GetSentRevision(KeyedSampleModel model) {
        using var document = JsonDocument.Parse(KintoneRequestBuilder.BuildUpdateJson<KeyedSampleModel>([model]));
        return document.RootElement.GetProperty("records")[0].TryGetProperty("revision", out var revision) ? revision.GetInt32() : null;
    }

    /// <summary>
    /// SendRevision を指定し、リビジョンが読み込まれている場合だけ送信することを確認します。
    /// </summary>
    [Theory]
    [InlineData(false, false, 5, null)]
    [InlineData(true, false, 5, 5)]
    [InlineData(true, true, 5, null)]
    [InlineData(true, false, -1, null)]
    public void RevisionIsSentOnlyWhenSpecified(bool sendRevision, bool ignoreRevision, int revision, int? expected) {
        var model = new KeyedSampleModel { RecordId = "1", Revision = revision, SendRevision = sendRevision, IgnoreRevision = ignoreRevision };

        Assert.Equal(expected, GetSentRevision(model));
    }

    /// <summary>
    /// 更新キーで保存する場合に、読み込み時のリビジョンを最新の値で上書きしないことを確認します。
    /// </summary>
    [Theory]
    [InlineData(true, "7", 5, 5)] // 読み込んだレコードは、読み込み時のリビジョンを使う
    [InlineData(true, null, -1, 8)] // 読み込んでいないモデルは、既存レコードのリビジョンを使う
    [InlineData(true, "99", 5, 8)] // 別のレコードのリビジョンは使わない
    [InlineData(false, "7", 5, 8)] // 指定がない場合は従来どおり
    public async Task SaveAsyncKeepsLoadedRevision(bool sendRevision, string? recordId, int revision, int expected) {
        var model = new KeyedSampleModel { UpdateKey = "K1", RecordId = recordId, Revision = revision, SendRevision = sendRevision };
        var actual = 0;
        var repository = new Mock<IKintoneRepository>();
        repository.Setup(r => r.FindByQueryAsync(It.IsAny<KeyedSampleModel>(), It.IsAny<string>(), It.IsAny<IList<string>?>()))
            .ReturnsAsync("""
                {"records":[{
                  "$id": {"type":"__ID__","value":"7"},
                  "$revision": {"type":"__REVISION__","value":"8"},
                  "UpdateKey": {"type":"SINGLE_LINE_TEXT","value":"K1"}
                }]}
                """);
        repository.Setup(r => r.UpdateRecordsAsync(It.IsAny<IList<KeyedSampleModel>>()))
            .Callback<IList<KeyedSampleModel>>(records => {
                Assert.Equal("7", records.Single().RecordId);
                actual = records.Single().Revision;
            })
            .ReturnsAsync("{\"records\":[{\"id\":\"7\",\"revision\":\"9\"}]}");
        var service = new KintoneTypedCrudService<KeyedSampleModel>(repository.Object, Options.Create(new KintoneExecutionOptions()));

        await service.SaveAsync([model]);

        Assert.Equal(expected, actual);
        Assert.Equal(9, model.Revision);
    }
}
