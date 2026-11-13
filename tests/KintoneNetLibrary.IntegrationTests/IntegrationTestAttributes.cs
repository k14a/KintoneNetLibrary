using Xunit;

namespace KintoneNetLibrary.IntegrationTests;

/// <summary>
/// 実環境（Kintone）への接続が必要なテストに付与する属性。
/// 接続設定（<see cref="TestEnv.IsConfigured"/>）がない場合はテストをスキップします。
/// </summary>
public sealed class IntegrationFactAttribute : FactAttribute {
    /// <summary>
    /// 接続設定がない場合にスキップ理由を設定します。
    /// </summary>
    public IntegrationFactAttribute() {
        if (!TestEnv.IsConfigured) {
            this.Skip = TestEnv.SkipReason;
        }
    }
}

/// <summary>
/// 実環境（Kintone）への接続が必要なパラメーター化テストに付与する属性。
/// 接続設定（<see cref="TestEnv.IsConfigured"/>）がない場合はテストをスキップします。
/// </summary>
public sealed class IntegrationTheoryAttribute : TheoryAttribute {
    /// <summary>
    /// 接続設定がない場合にスキップ理由を設定します。
    /// </summary>
    public IntegrationTheoryAttribute() {
        if (!TestEnv.IsConfigured) {
            this.Skip = TestEnv.SkipReason;
        }
    }
}
