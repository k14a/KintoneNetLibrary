#:property PublishAot=false
#:property ImplicitUsings=enable
#:property Nullable=enable

// 統合テスト用のアプリに、fields.json のフィールドを追加して運用環境に反映するツール。
// 使い方はリポジトリの tests/KintoneNetLibrary.IntegrationTests/README.md を参照してください。

using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

const int MaxDeployChecks = 60;

try {
    await RunAsync();
    return 0;
} catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException) {
    Console.Error.WriteLine($"エラー: {ex.Message}");
    return 1;
}

static async Task RunAsync() {
    var domain = GetRequiredVariable("KINTONENETLIBRARY_TEST_DOMAIN");
    var apiToken = GetRequiredVariable("KINTONENETLIBRARY_TEST_API_TOKEN");
    var appId = GetRequiredVariable("KINTONENETLIBRARY_TEST_APP_ID");

    if (!int.TryParse(appId, out var app)) {
        throw new InvalidOperationException("KINTONENETLIBRARY_TEST_APP_ID が整数ではありません。");
    }

    using var client = new HttpClient { BaseAddress = new Uri($"https://{domain}/k/v1/") };
    client.DefaultRequestHeaders.Add("X-Cybozu-API-Token", apiToken);

    var definitionPath = Path.Combine(GetScriptDirectory(), "fields.json");
    var expected = JsonNode.Parse(await File.ReadAllTextAsync(definitionPath))!["properties"]!.AsObject();

    // 前回の実行が反映の前に止まった場合も続けられるよう、反映前の設定と比べる
    var preview = await SendAsync(client, HttpMethod.Get, $"preview/app/form/fields.json?app={app}");
    var missing = FindMissingFields(expected, preview["properties"]!.AsObject());

    if (missing.Count > 0) {
        var name = (await SendAsync(client, HttpMethod.Get, $"app.json?id={app}"))["name"];
        await EnsureNoRecordsAsync(client, app);

        Console.WriteLine($"対象のアプリ: {name}（アプリ ID: {app}）");
        Console.Write($"このアプリに {missing.Count} 個のフィールドを追加します。テスト専用のアプリで間違いなければ yes と入力してください: ");
        if (Console.ReadLine()?.Trim() != "yes") {
            throw new InvalidOperationException("中止しました。アプリは変更していません。");
        }

        await SendAsync(client, HttpMethod.Post, "preview/app/form/fields.json",
            new JsonObject { ["app"] = app, ["properties"] = missing });
        Console.WriteLine("フィールドを追加しました。");
    }

    var live = await SendAsync(client, HttpMethod.Get, $"app/form/fields.json?app={app}");
    if (FindMissingFields(expected, live["properties"]!.AsObject()).Count == 0) {
        Console.WriteLine("必要なフィールドはすべて揃っています。");
        return;
    }

    await DeployAsync(client, app);
    Console.WriteLine("アプリを更新しました。テストを実行できます。");
}

// 足りないフィールドを返す。同じフィールドコードで種類が違う場合は、上書きせずに中止する
static JsonObject FindMissingFields(JsonObject expected, JsonObject actual) {
    var missing = new JsonObject();
    foreach (var (code, field) in expected) {
        if (actual[code] is not { } current) {
            missing[code] = field!.DeepClone();
            continue;
        }

        EnsureSameType(code, field!, current);

        if (field!["fields"] is JsonObject columns) {
            foreach (var (columnCode, column) in columns) {
                var currentColumn = current["fields"]?[columnCode]
                    ?? throw new InvalidOperationException($"テーブル {code} に列 {columnCode} がありません。空のアプリを作り直してください。");
                EnsureSameType($"{code}.{columnCode}", column!, currentColumn);
            }
        }
    }
    return missing;
}

static void EnsureSameType(string code, JsonNode expected, JsonNode actual) {
    if (expected["type"]!.ToString() != actual["type"]!.ToString()) {
        throw new InvalidOperationException(
            $"フィールド {code} の種類が違います（必要: {expected["type"]}、現在: {actual["type"]}）。空のアプリを作り直してください。");
    }
}

// 使用中のアプリを誤って指定した場合に備えて、レコードがあるアプリは変更しない
static async Task EnsureNoRecordsAsync(HttpClient client, int app) {
    var query = Uri.EscapeDataString("limit 1");
    var records = await SendAsync(client, HttpMethod.Get, $"records.json?app={app}&query={query}");
    if (records["records"]!.AsArray().Count > 0) {
        throw new InvalidOperationException("アプリにレコードがあるため中止しました。新しく作成した、空のテスト専用アプリを指定してください。");
    }
}

static async Task DeployAsync(HttpClient client, int app) {
    await SendAsync(client, HttpMethod.Post, "preview/app/deploy.json",
        new JsonObject { ["apps"] = new JsonArray(new JsonObject { ["app"] = app }) });
    Console.WriteLine("アプリを更新しています...");

    for (var i = 0; i < MaxDeployChecks; i++) {
        await Task.Delay(TimeSpan.FromSeconds(1));
        var status = (await SendAsync(client, HttpMethod.Get, $"preview/app/deploy.json?apps[0]={app}"))["apps"]![0]!["status"]!.ToString();
        if (status == "SUCCESS") {
            return;
        }
        if (status != "PROCESSING") {
            throw new InvalidOperationException($"アプリの更新に失敗しました（状態: {status}）。");
        }
    }

    throw new InvalidOperationException("アプリの更新が終わりません。kintone の画面で状態を確認し、もう一度実行してください。");
}

static async Task<JsonNode> SendAsync(HttpClient client, HttpMethod method, string path, JsonNode? body = null) {
    using var request = new HttpRequestMessage(method, path);
    if (body is not null) {
        request.Content = JsonContent.Create(body);
    }

    using var response = await client.SendAsync(request);
    var text = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode) {
        throw new InvalidOperationException($"{method} {path} が失敗しました（{(int)response.StatusCode}）: {text}");
    }
    return JsonNode.Parse(text)!;
}

static string GetRequiredVariable(string name) {
    var value = Environment.GetEnvironmentVariable(name);
    return string.IsNullOrWhiteSpace(value)
        ? throw new InvalidOperationException($"環境変数 {name} が設定されていません。")
        : value;
}

static string GetScriptDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
