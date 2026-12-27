using System.Text.Json.Nodes;

namespace KintoneNetLibrary.IntegrationTests.Helpers;

/// <summary>
/// テスト用アプリに必要なフィールドが揃っているかを確認するクラス。
/// </summary>
/// <remarks>
/// kintone は存在しないフィールドを無視してレコードを登録するため、確認せずに実行すると、空のレコードがアプリに残ります。
/// </remarks>
internal static class TestAppGuard {
    private static readonly Lazy<string?> _error = new(() => Task.Run(FindErrorAsync).GetAwaiter().GetResult());

    /// <summary>
    /// フィールドが足りない場合に、テストを失敗させます（確認は最初の 1 回だけ行います）
    /// </summary>
    /// <exception cref="InvalidOperationException">フィールドが足りない場合、または確認できない場合にスローされます</exception>
    internal static void EnsureReady() {
        if (_error.Value is { } error) { throw new InvalidOperationException(error); }
    }

    private static async Task<string?> FindErrorAsync() {
        var settings = TestEnv.Settings;
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://{settings.Domain}/k/v1/app/form/fields.json?app={settings.AppId}");
        request.Headers.Add("X-Cybozu-API-Token", settings.ApiToken);

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) {
            return $"テスト用アプリのフィールドを取得できません（{(int)response.StatusCode}）: {body}";
        }

        var definition = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "TestApp", "fields.json"));
        var expected = GetFieldCodes(JsonNode.Parse(definition)!["properties"]!.AsObject());
        var actual = GetFieldCodes(JsonNode.Parse(body)!["properties"]!.AsObject());
        var missing = expected.Except(actual).ToList();

        return missing.Count == 0
            ? null
            : $"テスト用アプリに必要なフィールドがありません: {string.Join("、", missing)}。"
                + "README.md の「テスト用アプリの準備」のとおりに SetupTestApp.cs を実行してください。";
    }

    /// <summary>
    /// フィールドコードの一覧を取得します（テーブルの列は「テーブル.列」の形式）
    /// </summary>
    /// <param name="properties">フィールドの定義</param>
    /// <returns>フィールドコードの一覧</returns>
    private static IEnumerable<string> GetFieldCodes(JsonObject properties) {
        foreach (var (code, field) in properties) {
            yield return code;

            if (field!["fields"] is not JsonObject columns) { continue; }
            foreach (var (columnCode, _) in columns) {
                yield return $"{code}.{columnCode}";
            }
        }
    }
}
