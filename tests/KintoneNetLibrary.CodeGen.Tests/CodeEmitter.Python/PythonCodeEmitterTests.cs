using System.Globalization;
using KintoneNetLibrary.CodeGen.Application.Emitters;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Domain.Enums;
using KintoneNetLibrary.CodeGen.Domain.Models;
using KintoneNetLibrary.CodeGen.Domain.Options;
using KintoneNetLibrary.CodeGen.Domain.Schemas;
using KintoneNetLibrary.Domain.Enums;
using KintoneNetLibrary.Domain.Interfaces;
using Microsoft.Extensions.Logging;
using Snapshooter.Xunit;

namespace KintoneNetLibrary.CodeGen.Tests.CodeEmitter.Python;

/// <summary>
/// PythonCodeEmitter の単体テストクラス。
/// </summary>
public class PythonCodeEmitterTests {
    // --- Fake 実装群 ---
    /// <summary>
    /// INameConverterFactory のテスト用のフェイク実装。
    /// </summary>
    private class FakeNameConverterFactory : INameConverterFactory {
        /// <summary>
        /// 指定された言語に対して、PythonNameConverter のインスタンスを返す。
        /// </summary>
        /// <param name="lang">生成する言語</param>
        /// <returns>作成された名前変換インスタンス</returns>
        public INameConverter Create(GenerateLanguages lang, NameTable? nameTable) => new PythonNameConverter();
    }

    /// <summary>
    /// ITypeMapperFactory のテスト用のフェイク実装。
    /// </summary>
    private class FakeTypeMapperFactory : ITypeMapperFactory {
        /// <summary>
        /// 指定された言語に対して、PythonTypeMapper のインスタンスを返す。
        /// </summary>
        /// <param name="lang">生成する言語</param>
        /// <returns>作成された型マッパーインスタンス</returns>
        public ITypeMapper Create(GenerateLanguages lang) => new PythonTypeMapper();
    }

    /// <summary>
    /// ILogger<PythonCodeEmitter> のテスト用のフェイク実装。ログはすべて無視される。
    /// </summary>
    private class FakeLogger : ILogger<PythonCodeEmitter> {
        /// <summary>
        /// ロガーのスコープを開始するが、実際には何もしない。すべてのログは無視される。
        /// </summary>
        /// <typeparam name="TState">スコープの状態の型</typeparam>
        /// <param name="state">スコープの状態</param>
        /// <returns>スコープの破棄用オブジェクト</returns>
        IDisposable? ILogger.BeginScope<TState>(TState state) => NullScope.Instance;

        /// <summary>
        /// 指定されたログレベルが有効かどうかを常に false を返すことで、すべてのログを無視する。
        /// </summary>
        /// <param name="logLevel">ログレベル</param>
        /// <returns>常に false を返す</returns>
        public bool IsEnabled(LogLevel logLevel) => false;

        /// <summary>
        /// ログを記録するが、実際には何もしない。すべてのログは無視される。
        /// </summary>
        /// <typeparam name="TState">ログの状態の型</typeparam>
        /// <param name="logLevel">ログレベル</param>
        /// <param name="eventId">イベントId</param>
        /// <param name="state">ログの状態</param>
        /// <param name="exception">例外情報</param>
        /// <param name="formatter">ログメッセージのフォーマッタ</param>
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) { }

        /// <summary>
        /// IDisposable の実装で、スコープの開始と終了を管理するためのクラス。実際には何も行わない。
        /// </summary>
        private class NullScope : IDisposable {
            /// <summary>
            /// NullScope のシングルトンインスタンス。すべてのスコープはこのインスタンスを返すことで、実際には何も行わない。
            /// </summary>
            public static readonly NullScope Instance = new();

            /// <summary>
            /// IDisposable の実装で、スコープの終了を管理するが、実際には何も行わない。
            /// </summary>
            public void Dispose() { }
        }
    }

    /// <summary>
    /// IDateTimeProvider のテスト用のフェイク実装。常に固定された日時を返す。
    /// </summary>
    private class FakeClock : IDateTimeProvider {
        /// <summary>
        /// 現在の日時を返すプロパティ。テストの安定性のため、常に 2024-01-01 の日時を返す。
        /// </summary>
        public DateTime Now => new(2024, 1, 1);

        /// <summary>
        /// UTC の現在の日時を返すプロパティ。テストの安定性のため、常に 2024-01-01 の日時を返す。
        /// </summary>
        public DateTime UtcNow => new(2024, 1, 1);
    }

    /// <summary>
    /// PythonCodeEmitter の Emit メソッドが、指定された KintoneAppSchema に対して正しい Python コードを生成するかどうかをテストする。
    /// </summary>
    [Fact]
    public void Emit_PythonModel_MatchesSnapshot() {
        // Arrange
        var emitter = new PythonCodeEmitter(
            new FakeTypeMapperFactory(),
            new FakeClock(),
            new FakeLogger()
        );

        var schema = new KintoneAppSchema {
            AppId = 10,
            AppName = "受注管理",
            Revision = 3,
            Fields = [
                new() { FieldCode = "customer_name", Label = "顧客名", FieldType = KintoneFieldType.SingleLineText },
                new() { FieldCode = "order_date", Label = "日付", FieldType = KintoneFieldType.Date },
                new() { FieldCode = "amount", Label = "金額", FieldType = KintoneFieldType.Number },
                new() { FieldCode = "status", Label = "ステータス", FieldType = KintoneFieldType.DropDown, Options = ["新規", "処理中", "完了"] }
            ],
            SubTables = [
                new KintoneSubTableSchema {
                    FieldCode = "items",
                    Label = "明細",
                    Fields = [
                        new() { FieldCode = "item_name", Label = "商品名", FieldType = KintoneFieldType.SingleLineText },
                        new() { FieldCode = "qty", Label = "数量", FieldType = KintoneFieldType.Number },
                        new() { FieldCode = "unit_price", Label = "単価", FieldType = KintoneFieldType.Number }
                    ]
                }
            ]
        };

        var options = new PythonEmitterOptions {
            ModuleName = "order_model",
            UseTypeHint = true,
            HeaderComment = "Generated for testing"
        };

        // Act
        var result = emitter.Emit(schema, options, new PythonNameConverter());

        // Assert
        Snapshot.Match(result.MainModelCode);
    }

    /// <summary>
    /// 数値と日付のフィールドがサブテーブルだけにある場合も、必要な import を出力することをテストする。
    /// </summary>
    [Fact]
    public void Emit_PythonModel_ImportsTypesUsedOnlyInSubTable() {
        var emitter = new PythonCodeEmitter(new FakeTypeMapperFactory(), new FakeClock(), new FakeLogger());
        var schema = new KintoneAppSchema {
            AppId = 10,
            AppName = "受注管理",
            Revision = 3,
            Fields = [],
            SubTables = [
                new KintoneSubTableSchema {
                    FieldCode = "items",
                    Label = "明細",
                    Fields = [
                        new() { FieldCode = "qty", Label = "数量", FieldType = KintoneFieldType.Number },
                        new() { FieldCode = "due", Label = "納期", FieldType = KintoneFieldType.Date }
                    ]
                }
            ]
        };

        var code = emitter.Emit(schema, new PythonEmitterOptions { ModuleName = "order_model", UseTypeHint = true }, new PythonNameConverter()).MainModelCode;

        Assert.Contains("from decimal import Decimal", code);
        Assert.Contains("import datetime", code);
        Assert.Contains("qty: Decimal | None", code);
    }

    /// <summary>
    /// 変換できないフィールド名が、型を残したまま構文エラーになる形で出力されることをテストする。
    /// </summary>
    [Fact]
    public void Emit_PythonModel_InvalidFieldNameEmitsPlaceholder() {
        var emitter = new PythonCodeEmitter(new FakeTypeMapperFactory(), new FakeClock(), new FakeLogger());
        var schema = new KintoneAppSchema {
            AppId = 10,
            AppName = "受注管理",
            Fields = [
                new() { FieldCode = "顧客番号", Label = "顧客番号", FieldType = KintoneFieldType.SingleLineText },
                new() { FieldCode = "単価(税込)", Label = "単価", FieldType = KintoneFieldType.Number }
            ],
            SubTables = []
        };

        var code = emitter.Emit(schema, new PythonEmitterOptions(), new PythonNameConverter()).MainModelCode;

        Assert.Contains("    [TODO_顧客番号]: str", code);
        Assert.Contains("    [TODO_単価税込]: Decimal | None", code);
        Assert.DoesNotContain("INVALID_FIELD_NAME", code);
    }

    /// <summary>
    /// クラス名の指定と、サブテーブルのフィールドがメインクラスに反映されることをテストする。行のクラスは、参照できるよう先に出力する。
    /// </summary>
    [Fact]
    public void Emit_PythonModel_MainClassContainsSubTables() {
        var schema = new KintoneAppSchema {
            AppId = 10,
            Fields = [new() { FieldCode = "name", Label = "名前", FieldType = KintoneFieldType.SingleLineText }],
            SubTables = [
                new() { FieldCode = "items", Label = "明細" },
                new() { FieldCode = "受注明細", Label = "受注明細" },
                new() { FieldCode = "出荷明細", Label = "出荷明細" },
                new() { FieldCode = "ITEMS", Label = "明細2" }
            ]
        };

        var code = EmitCode(schema, new PythonEmitterOptions { MainClassName = "Order" });

        Assert.Contains("class Order:", code);
        Assert.Contains("    items: list[SubTableItems]", code);
        Assert.Contains("    [TODO_受注明細]: list[SubTable受注明細]", code);
        Assert.Contains("    [TODO_出荷明細]: list[SubTable出荷明細]", code);
        Assert.True(code.IndexOf("class SubTableItems:", StringComparison.Ordinal) < code.IndexOf("class Order:", StringComparison.Ordinal));
    }

    /// <summary>
    /// サブテーブルのクラス名とフィールド名が重なる場合に、エラーなしで上書きされないことをテストする。
    /// </summary>
    [Fact]
    public void Emit_PythonModel_DuplicateNamesAreNotOverwritten() {
        var schema = new KintoneAppSchema {
            AppId = 10,
            Fields = [
                new() { FieldCode = "unit_price", Label = "単価", FieldType = KintoneFieldType.Number },
                new() { FieldCode = "unit-price", Label = "単価2", FieldType = KintoneFieldType.Number }
            ],
            SubTables = [new() { FieldCode = "line_items", Label = "明細1" }, new() { FieldCode = "line-items", Label = "明細2" }]
        };

        var code = EmitCode(schema, new PythonEmitterOptions());

        Assert.Contains("class App10:", code);
        Assert.Contains("    unit_price: Decimal | None", code);
        Assert.Contains("    [TODO_unitprice]: Decimal | None", code);
        Assert.Contains("class SubTableLineItems:", code);
        Assert.Contains("class SubTableLineItems_2:", code);
        Assert.Contains("    [TODO_lineitems]: list[SubTableLineItems_2]", code);
    }

    /// <summary>
    /// 指定したスキーマの Python コードを生成する。
    /// </summary>
    private static string EmitCode(KintoneAppSchema schema, PythonEmitterOptions options)
        => new PythonCodeEmitter(new FakeTypeMapperFactory(), new FakeClock(), new FakeLogger()).Emit(schema, options, new PythonNameConverter()).MainModelCode;

    /// <summary>
    /// 選択肢の並び順が、実行環境のカルチャに左右されず文字コード順になることをテストする。
    /// </summary>
    /// <param name="cultureName">実行時のカルチャ名</param>
    [Theory]
    [InlineData("en-US")]
    [InlineData("ja-JP")]
    public void Emit_PythonModel_OrdersOptionsIndependentlyOfCulture(string cultureName) {
        // Arrange
        var emitter = new PythonCodeEmitter(
            new FakeTypeMapperFactory(),
            new FakeClock(),
            new FakeLogger()
        );

        var schema = new KintoneAppSchema {
            AppId = 10,
            AppName = "受注管理",
            Revision = 3,
            Fields = [
                new() { FieldCode = "status", Label = "ステータス", FieldType = KintoneFieldType.DropDown, Options = ["新規", "処理中", "完了"] }
            ],
            SubTables = []
        };

        var options = new PythonEmitterOptions { ModuleName = "order_model" };
        var originalCulture = CultureInfo.CurrentCulture;

        try {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);

            // Act
            var result = emitter.Emit(schema, options, new PythonNameConverter());

            // Assert
            Assert.Contains("# Options: [\"処理中\", \"完了\", \"新規\"]", result.MainModelCode);
        } finally {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }
}
