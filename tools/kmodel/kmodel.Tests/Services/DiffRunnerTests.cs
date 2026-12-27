using System.Text.Json;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.Domain.Entities;
using KintoneNetLibrary.Domain.Enums;
using kmodel.Options;
using kmodel.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace kmodel.Tests.Services;

/// <summary>
/// DiffRunner のテスト
/// </summary>
public class DiffRunnerTests {
    /// <summary>
    /// raw コマンドで保存した、レイアウトを含むメタデータと比較できる
    /// </summary>
    [Fact]
    public async Task RunAsync_WithSavedMetadataIncludingLayout_WritesDiff() {
        var dir = Directory.CreateTempSubdirectory("kmodel-diff-");
        try {
            var saved = new KintoneAppMetadata {
                AppId = 1,
                Revision = 2,
                Fields = [new KintoneFieldMetadata { FieldCode = "Title", FieldLabel = "題名", FieldType = KintoneFieldType.SingleLineText }],
                Layout = new KintoneLayoutMetadata {
                    Layout = [new KintoneLayoutRow { Type = "ROW", Fields = [new KintoneLayoutField { Type = "SINGLE_LINE_TEXT", Code = "Title" }] }]
                }
            };
            var previousFile = Path.Combine(dir.FullName, "App1-2.metadata.json");
            await File.WriteAllTextAsync(previousFile, JsonSerializer.Serialize(saved));

            var provider = new StubSchemaProvider();
            var runner = new DiffRunner(provider, new FileWriter(NullLogger<FileWriter>.Instance), NullLogger<DiffRunner>.Instance);

            await runner.RunAsync(
                new DiffOptions { AppId = 1, OutputDirectory = dir.FullName, CompareWithFile = previousFile },
                "example.cybozu.com");

            Assert.Equal(2, provider.Previous!.Revision);
            Assert.Equal("Title", Assert.Single(provider.Previous.Fields).FieldCode);
            Assert.True(File.Exists(Path.Combine(dir.FullName, "App1.diff.txt")));
        } finally {
            dir.Delete(recursive: true);
        }
    }

    private sealed class StubSchemaProvider : ISchemaProvider {
        public KintoneAppMetadata? Previous { get; private set; }

        public Task<KintoneAppSchema> GetSchemaAsync(string domain, string apiToken, int appId) => throw new NotSupportedException();

        public Task<KintoneAppMetadata> GetMetadataAsync(string domain, string apiToken, int appId) => throw new NotSupportedException();

        public Task<IReadOnlyList<KintoneMetadataDiff>> CompareAsync(KintoneAppMetadata backupSchema, string domain, string apiToken, int appId) {
            this.Previous = backupSchema;
            return Task.FromResult<IReadOnlyList<KintoneMetadataDiff>>([
                new KintoneMetadataDiff { DiffType = KintoneMetadataDiffTypes.Removed, Before = backupSchema.Fields[0] }
            ]);
        }
    }
}
