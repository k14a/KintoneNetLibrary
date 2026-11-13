using System.Text.Json;

namespace KintoneNetLibrary.IntegrationTests;

/// <summary>
/// テスト環境の設定を管理するクラス。テストで使用するKintoneのドメイン、APIトークン、アプリIdなどの設定を環境変数または TestConfig.json から読み込みます。
/// </summary>
/// <remarks>
/// 環境変数 <see cref="DomainVariable"/> / <see cref="ApiTokenVariable"/> / <see cref="AppIdVariable"/> のいずれかが設定されている場合は環境変数を使用し、
/// いずれも設定されていない場合はテスト実行ディレクトリの TestConfig.json を使用します。
/// どちらも存在しない場合、統合テストはスキップされます（<see cref="IsConfigured"/>）。
/// </remarks>
internal static class TestEnv {
    /// <summary>Kintoneのドメインの環境変数名</summary>
    internal const string DomainVariable = "KINTONENETLIBRARY_TEST_DOMAIN";

    /// <summary>APIトークンの環境変数名</summary>
    internal const string ApiTokenVariable = "KINTONENETLIBRARY_TEST_API_TOKEN";

    /// <summary>アプリIdの環境変数名</summary>
    internal const string AppIdVariable = "KINTONENETLIBRARY_TEST_APP_ID";

    /// <summary>設定ファイル名</summary>
    internal const string ConfigFileName = "TestConfig.json";

    /// <summary>
    /// 統合テストをスキップする際の理由。
    /// </summary>
    internal const string SkipReason =
        $"統合テスト用の接続設定がないためスキップしました。環境変数 {DomainVariable} / {ApiTokenVariable} / {AppIdVariable} または {ConfigFileName} を設定してください。";

    private static readonly Lazy<Config> _settings = new(Load);

    /// <summary>
    /// 統合テスト用の接続設定が与えられているかどうか。
    /// </summary>
    /// <remarks>
    /// 設定の有無のみを判定し、内容の妥当性は検証しません。設定内容が不正な場合はスキップせず、<see cref="Settings"/> の読み込み時に例外となります。
    /// </remarks>
    internal static bool IsConfigured => HasEnvironmentVariables() || File.Exists(ConfigFilePath);

    /// <summary>
    /// 統合テスト用の接続設定。
    /// </summary>
    /// <exception cref="InvalidOperationException">設定が存在しない、または内容が不正な場合にスローされます</exception>
    internal static Config Settings => _settings.Value;

    private static string ConfigFilePath => Path.Combine(AppContext.BaseDirectory, ConfigFileName);

    internal sealed class Config {
        public required string Domain { get; init; }
        public required string ApiToken { get; init; }
        public required int AppId { get; init; }
    }

    private static bool HasEnvironmentVariables() {
        return new[] { DomainVariable, ApiTokenVariable, AppIdVariable }
            .Any(name => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)));
    }

    /// <summary>
    /// 環境変数または TestConfig.json から設定を読み込むメソッド。
    /// </summary>
    /// <returns>読み込まれた設定オブジェクト</returns>
    /// <exception cref="InvalidOperationException">設定の読み込みに失敗した場合にスローされます</exception>
    private static Config Load() {
        if (HasEnvironmentVariables()) {
            return LoadFromEnvironment();
        }

        if (File.Exists(ConfigFilePath)) {
            return LoadFromFile();
        }

        throw new InvalidOperationException(SkipReason);
    }

    /// <summary>
    /// 環境変数から設定を読み込みます。
    /// </summary>
    /// <returns>読み込まれた設定オブジェクト</returns>
    /// <exception cref="InvalidOperationException">環境変数が不足している、または値が不正な場合にスローされます</exception>
    private static Config LoadFromEnvironment() {
        var domain = Environment.GetEnvironmentVariable(DomainVariable);
        var apiToken = Environment.GetEnvironmentVariable(ApiTokenVariable);
        var appId = Environment.GetEnvironmentVariable(AppIdVariable);

        var missing = new[] { (DomainVariable, domain), (ApiTokenVariable, apiToken), (AppIdVariable, appId) }
            .Where(v => string.IsNullOrEmpty(v.Item2))
            .Select(v => v.Item1)
            .ToList();
        if (missing.Count > 0) {
            throw new InvalidOperationException($"統合テスト用の環境変数が不足しています: {string.Join(", ", missing)}");
        }

        if (!int.TryParse(appId, out var parsedAppId)) {
            throw new InvalidOperationException($"環境変数 {AppIdVariable} が整数ではありません: {appId}");
        }

        return new Config { Domain = domain!, ApiToken = apiToken!, AppId = parsedAppId };
    }

    /// <summary>
    /// TestConfig.json から設定を読み込みます。
    /// </summary>
    /// <returns>読み込まれた設定オブジェクト</returns>
    /// <exception cref="InvalidOperationException">内容が不正な場合にスローされます</exception>
    private static Config LoadFromFile() {
        var json = File.ReadAllText(ConfigFilePath);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        try {
            return JsonSerializer.Deserialize<Config>(json, options)
                   ?? throw new InvalidOperationException($"{ConfigFileName} 読み込み失敗");
        }
        catch (JsonException ex) {
            throw new InvalidOperationException($"{ConfigFileName} の内容が不正です: {ex.Message}", ex);
        }
    }
}
