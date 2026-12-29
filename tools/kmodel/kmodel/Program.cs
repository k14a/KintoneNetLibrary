using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using KintoneNetLibrary.Application.Interfaces;
using KintoneNetLibrary.Infrastructure.Api;
using KintoneNetLibrary.CodeGen.Application.Interfaces;
using KintoneNetLibrary.CodeGen.Application.Emitters;
using KintoneNetLibrary.CodeGen.Infrastructure.Services;
using KintoneNetLibrary.CodeGen.Infrastructure.Factories;
using kmodel.Config;
using kmodel.Services;
using kmodel.Interfaces;
using kmodel.Commands;
using KintoneNetLibrary.Domain.Interfaces;
using KintoneNetLibrary.Infrastructure.Services;

/// <summary>
/// kmodel のエントリーポイント。コマンドライン引数を処理し、適切な Runner を呼び出す。
/// </summary>
internal class Program {
    /// <summary>
    /// 引数なしで起動された場合は config.json を読み込んで RunAsync() を実行。
    /// </summary>
    /// <param name="args"></param>
    /// <returns></returns>
    static async Task<int> Main(string[] args) {
        using var host = CreateHostBuilder(args).Build();
        var logger = host.Services.GetRequiredService<ILogger<Program>>();
        logger.LogDebug("kmodel starting...");

        var runner = host.Services.GetRequiredService<KModelApplication>();

        // ============================================================
        // 引数なし → config.json を使って現行の RunAsync() を実行
        // ============================================================
        if (args.Length == 0) {
            logger.LogDebug("kmodel starting with config.json...");
            await runner.RunAsync();
            logger.LogDebug("kmodel finished.");
            return 0;
        }

        // ============================================================
        // 引数あり → System.CommandLine でパースしてコマンド実行
        // ============================================================
        var rootCommand = RootCommandBuilder.Build(host);
        return await rootCommand.Parse(args).InvokeAsync();
    }

    /// <summary>
    /// ホストビルダーの作成。依存関係の登録やロギングの設定を行う。
    /// </summary>
    /// <param name="args"></param>
    /// <returns></returns>
    static IHostBuilder CreateHostBuilder(string[] args) =>
        Host.CreateDefaultBuilder(args)
            .ConfigureLogging(logging => {
                logging.ClearProviders();
                logging.AddSimpleConsole(options => {
                    options.SingleLine = true;
                    options.TimestampFormat = "HH:mm:ss ";
                });
                logging.SetMinimumLevel(LogLevel.Information);
            })
            .ConfigureServices(services => {
                // 設定読み込み
                services.AddSingleton<ConfigLoader>();

                // アプリケーションのメイン処理
                services.AddSingleton<KModelApplication>();

                // CodeGenRunner や FileWriter などもここに追加していく
                services.AddSingleton<GenerateRunner>();
                services.AddSingleton<RawRunner>();
                services.AddSingleton<DiffRunner>();
                services.AddSingleton<IFileWriter, FileWriter>();
                services.AddSingleton<IEmitterOptionsConverter, EmitterOptionsConverter>();

                // KintoneNetLibrary.CodeGen 関連サービス
                services.AddTransient<ISchemaProvider, SchemaProvider>();
                services.AddTransient<IKintoneFieldParser, KintoneFieldParser>();
                services.AddTransient<IKintoneLayoutParser, KintoneLayoutParser>();
                services.AddTransient<IMetadataLoader, MetadataLoader>();
                services.AddTransient<ILocalSchemaProviderFactory, LocalSchemaProviderFactory>();
                services.AddTransient<IXmlCommentBuilder, CSharpXmlCommentBuilder>();
                services.AddTransient<ISubTableEmitter, CSharpSubTableEmitter>();
                services.AddTransient<IHelperClassEmitter, CSharpHelperClassEmitter>();
                // Codeエミッターファクトリ
                services.AddTransient<ICodeEmitter, CSharpCodeEmitter>();
                services.AddTransient<ICodeEmitter, PythonCodeEmitter>();
                services.AddTransient<ICodeEmitter, TypeScriptCodeEmitter>();
                services.AddTransient<ICodeEmitter, GoCodeEmitter>();
                services.AddSingleton<ICodeEmitterFactory, CodeEmitterFactory>();

                // NameConverterファクトリ
                services.AddTransient<IMetadataConverter, MetadataConverter>();
                services.AddTransient<INameConverter, CSharpNameConverter>();
                services.AddTransient<INameConverter, PythonNameConverter>();
                services.AddTransient<INameConverter, TypeScriptNameConverter>();
                services.AddTransient<INameConverter, GoNameConverter>();
                services.AddTransient<INameConverterFactory, NameConverterFactory>();
                services.AddTransient<INameTableApplicable, CSharpNameConverter>();
                services.AddTransient<INameTableApplicable, PythonNameConverter>();
                services.AddTransient<INameTableApplicable, TypeScriptNameConverter>();
                services.AddTransient<INameTableApplicable, GoNameConverter>();
                services.AddTransient<INameTableGenerator, NameTableGenerator>();
                services.AddTransient<CSharpNameConverter>();
                services.AddTransient<PythonNameConverter>();
                services.AddTransient<TypeScriptNameConverter>();
                services.AddTransient<GoNameConverter>();

                // TypeMapperファクトリ
                services.AddTransient<ITypeMapper, CSharpTypeMapper>();
                services.AddTransient<ITypeMapper, PythonTypeMapper>();
                services.AddTransient<ITypeMapper, TypeScriptTypeMapper>();
                services.AddTransient<ITypeMapper, GoTypeMapper>();
                services.AddSingleton<ITypeMapperFactory, TypeMapperFactory>();

                // KintoneNetLibrary 関連サービス
                services.AddHttpClient();
                services.AddTransient<IKintoneAppMetadataApi, KintoneAppMetadataApi>();
            });
}
